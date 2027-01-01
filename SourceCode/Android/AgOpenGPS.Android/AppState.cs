using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using Android.Bluetooth;
using Android.Content;
using AgOpenGPS.Mobile.Core;
using AgOpenGPS.Mobile.Core.Guidance;

namespace AgOpenGPS.Droid
{
    /// <summary>
    /// State shared by all screens and kept while the app process lives: settings, the Bluetooth
    /// connection, the guidance engine, the saved fields and lines. While connected,
    /// <see cref="GnssService"/> keeps the process running in the background.
    /// </summary>
    public static class AppState
    {
        public const int RawLogLines = 40;

        private static readonly object Lock = new object();
        private static Context _context;

        public static AppSettings Settings { get; private set; }
        public static AbLineStore Lines { get; private set; }
        public static FieldStore Fields { get; private set; }
        /// <summary>Saved implements; the one in use is copied into the settings (<see cref="UseImplement"/>).</summary>
        public static ImplementStore Implements { get; private set; }
        /// <summary>Field markers: stones, wet spots, poles...</summary>
        public static MarkerStore Markers { get; private set; }
        private static readonly MarkerWatch _markerWatch = new MarkerWatch();
        public static GuidanceEngine Guidance { get; } = new GuidanceEngine();
        public static LinkSupervisor Link { get; private set; }
        public static ConcurrentQueue<string> RawLog { get; } = new ConcurrentQueue<string>();

        public static bool IsConnected => Link != null && Link.IsRunning;

        public static AlertPlayer Sounds { get; } = new AlertPlayer();
        public static JobLog Jobs { get; private set; }
        private static AlertMonitor _alerts = new AlertMonitor(new AlertSettings());
        private static Android.OS.Handler _alertLoop;
        private static bool _alertsRunning;

        /// <summary>The last alert and when, for the driving screen.</summary>
        public static string LastAlert { get; private set; }
        public static DateTime LastAlertUtc { get; private set; }

        /// <summary>Applies changed alert settings.</summary>
        public static void ReloadAlerts() => _alerts = new AlertMonitor(Settings.BuildAlertSettings());

        /// <summary>Checks the alerts 4 times a second while connected, also with the screen off (the service keeps the process alive).</summary>
        private static void StartAlerts()
        {
            ReloadAlerts();
            _alertsRunning = true;
            _alertLoop ??= new Android.OS.Handler(Android.OS.Looper.MainLooper);
            _alertLoop.RemoveCallbacksAndMessages(null);
            _alertLoop.PostDelayed(CheckAlerts, 250);
        }

        private static void StopAlerts()
        {
            Jobs?.EndJob(); // disconnecting ends the job
            _alertsRunning = false;
            _alertLoop?.RemoveCallbacksAndMessages(null);
        }

        private static void CheckAlerts()
        {
            if (!_alertsRunning) return;
            try
            {
                LinkSnapshot link = Link?.GetSnapshot();
                GuidanceSnapshot g = Guidance.GetSnapshot();
                SessionStats st = link?.Session;
                bool receiving = link != null && link.State == LinkState.Connected && st?.Latest != null
                    && st.SecondsSinceFix >= 0 && st.SecondsSinceFix < 2;
                AgLibrary.Ntrip.NtripStatus n = link?.Ntrip;
                var inputs = new AlertInputs
                {
                    Now = DateTime.UtcNow,
                    Receiving = receiving,
                    FixQuality = receiving ? st.Latest.FixQuality : -1,
                    InsideField = g.InsideField,
                    DistanceToBoundary = g.DistanceToBoundary,
                    NtripActive = n != null,
                    SecondsSinceCorrection = n != null && n.Frames > 0 && n.SecondsSinceLastFrame >= 0 ? n.SecondsSinceLastFrame : double.NaN,
                    CrossTrackMeters = g.Result?.CrossTrackMeters ?? double.NaN,
                    SpeedKmh = receiving ? st.Latest.SpeedKmh : double.NaN,
                    DistanceToHeadland = g.DistanceToHeadland, // NaN without a headland (no width and no line set by hand)
                };

                // The job log follows Work (also the automatic headland pauses).
                Jobs.Sample(DateTime.UtcNow, g.Working && receiving, g.ActiveField,
                    receiving && g.Fix != null ? g.Fix.Latitude : double.NaN, receiving && g.Fix != null ? g.Fix.Longitude : double.NaN,
                    g.WorkedSquareMeters, Settings.ToolWidthMeters, Implements?.Active?.Name, Implements?.Active?.WorkType);
                foreach (AlertKind kind in _alerts.Update(inputs))
                {
                    Sounds.Play(kind);
                    LastAlert = AlertPlayer.Message(kind);
                    LastAlertUtc = DateTime.UtcNow;
                }

                // Field markers ahead (stone, wet spot...): one sound, and what it is and how far.
                if (receiving && g.Fix != null && Settings.Alerts.Contains(AlertKind.MarkerAhead))
                {
                    var near = _markerWatch.Update(Markers.For(g.ActiveField?.Id), g.Fix.Latitude, g.Fix.Longitude, g.VehicleHeading, g.Fix.SpeedKmh);
                    if (near.Count > 0)
                    {
                        FieldMarker m = near[0].Marker;
                        Sounds.Play(AlertKind.MarkerAhead);
                        LastAlert = Tr.F("{0} ahead, {1:0} m", Tr.T(FieldMarker.KindName(m.Kind)), near[0].Meters)
                            + (string.IsNullOrEmpty(m.Note) ? "" : ": " + m.Note);
                        LastAlertUtc = DateTime.UtcNow;
                    }
                }
            }
            catch (Exception)
            {
                // An alert check must never stop the guidance; try again on the next tick.
            }
            finally
            {
                if (_alertsRunning) _alertLoop.PostDelayed(CheckAlerts, 250);
            }
        }

        /// <summary>The virtual tractor while connected to the simulator, else null.</summary>
        public static GnssSimulator Simulator { get; private set; }

        /// <summary>Satellite map tiles (memory + disk cache).</summary>
        public static MapTileProvider Map { get; private set; }

        public static void Init(Context context)
        {
            lock (Lock)
            {
                if (_context != null) return;
                _context = context.ApplicationContext;
                Settings = new AppSettings(_context);
                string dir = _context.FilesDir.AbsolutePath;
                Map = new MapTileProvider(Path.Combine(dir, "maptiles"));
                LoadStores(dir);
                ApplySettings();
                OpenSavedField();
            }
        }

        /// <summary>
        /// Loads fields, lines, jobs, implements and markers. A file that cannot be read is moved
        /// aside (kept, renamed) and noted in the crash log, so one bad file does not stop the app.
        /// </summary>
        private static void LoadStores(string dir)
        {
            Lines = SafeLoad(Path.Combine(dir, Backup.LinesFile), p => new AbLineStore(p));
            Fields = SafeLoad(Path.Combine(dir, Backup.FieldsFile), p => new FieldStore(p));
            Jobs = SafeLoad(Path.Combine(dir, Backup.JobsFile), p => new JobLog(p));
            Implements = SafeLoad(Path.Combine(dir, Backup.ImplementsFile), p => new ImplementStore(p));
            Markers = SafeLoad(Path.Combine(dir, Backup.MarkersFile), p => new MarkerStore(p));
            try { MigrateImplement(); }
            catch (Exception ex) { CrashLog.Record(ex, "Could not set up the implements"); }
        }

        private static T SafeLoad<T>(string path, Func<string, T> load)
        {
            try { return load(path); }
            catch (Exception ex)
            {
                CrashLog.Record(ex, "Could not read " + Path.GetFileName(path) + ": moved aside, started without it");
                try { File.Move(path, path + ".unreadable-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture), true); }
                catch (Exception) { /* leave it */ }
                return load(path);
            }
        }

        /// <summary>Opens the field and line that were open last; if that fails, starts with no field open.</summary>
        private static void OpenSavedField()
        {
            try
            {
                Guidance.SetActiveField(Fields.Active);
                Guidance.SetCoverage(LoadCoverage(Fields.Active));
                AbLine line = Lines.Active;
                Guidance.SetActiveLine(line != null && line.FieldId == Fields.Active?.Id ? line : null);
            }
            catch (Exception ex)
            {
                CrashLog.Record(ex, "Could not open the last field: started with no field open");
                try { Fields.SetActive(null); } catch (Exception) { }
                Guidance.SetActiveField(null);
                Guidance.SetCoverage(null);
                Guidance.SetActiveLine(null);
            }
        }

        public static BluetoothAdapter Adapter =>
            ((BluetoothManager)_context.GetSystemService(Context.BluetoothService))?.Adapter;

        /// <summary>Puts the stored settings into effect (after Settings or a restored backup).</summary>
        public static void ApplySettings()
        {
            Guidance.PassWidth = Settings.WorkingWidthMeters;
            Guidance.ToolWidth = Settings.ToolWidthMeters;
            Guidance.CoverageEnabled = Settings.RecordCoverage;
            Guidance.Vehicle = Settings.BuildVehicleGeometry();
            Guidance.HeadlandWidth = Settings.HeadlandWidthMeters;
            Guidance.TramTrackWidth = Settings.TramTrackMeters;
            Guidance.AutoHeadland = Settings.AutoHeadland;
            Palette.SetDay(Settings.AutoColours ? SunSaysDay() ?? Palette.Day : Settings.DayColours);
            Tr.SetLanguage(Settings.Language);
            lock (SteerLock)
            {
                Steer.Settings = Settings.BuildSteerSettings();
                if (!Settings.SteerEnabled) Steer.Disengage();
            }
            _steerConfigDirty = true;
            if (Simulator != null) Simulator.Wheelbase = Settings.WheelbaseMeters;
            Guidance.UTurnRadius = Settings.UTurnRadiusMeters;
            Guidance.UTurnSkip = Settings.UTurnPass - 1;
            if (_context != null) ApplyPlanter();
            if (Map != null) Map.UrlTemplate = string.IsNullOrWhiteSpace(Settings.MapUrl) ? MapTiles.DefaultUrl : Settings.MapUrl;
            ReloadAlerts();
        }

        /// <summary>Reads the settings again from storage (after a restored backup) and applies them.</summary>
        public static void ReloadSettings()
        {
            Settings = new AppSettings(_context);
            ApplySettings();
        }

        /// <summary>Adds imported fields with their boundaries and lines; opens the first. Returns (hectares, lines, first field).</summary>
        public static (double Hectares, int Lines, Field First) ImportFields(System.Collections.Generic.List<ImportedField> imported)
        {
            Field first = null;
            double hectares = 0;
            int lineCount = 0;
            foreach (ImportedField f in imported)
            {
                Field field = Fields.Create(f.Name);
                if (f.Boundary.Count >= 3) Fields.SetBoundary(field.Id, f.Boundary);
                if (f.Boundary.Count >= 3 && f.Holes.Count > 0) Fields.SetHoles(field.Id, f.Holes);
                if (f.Boundary.Count >= 3 && f.Headland.Count >= 3) Fields.SetHeadland(field.Id, f.Headland);
                foreach (AbLine line in f.Lines)
                {
                    line.FieldId = field.Id;
                    Lines.Add(line, makeActive: false);
                    lineCount++;
                }
                first ??= field;
                if (f.Boundary.Count >= 3) hectares += new Field { Boundary = f.Boundary, Holes = f.Holes }.AreaHectares;
            }
            if (first != null)
            {
                foreach (Field f in Fields.Fields)
                    if (f.Id == first.Id) { OpenField(f); break; }
            }
            return (hectares, lineCount, first);
        }

        // ---------------------------------------------------------------- implements

        /// <summary>The first start with saved implements: the implement settings so far become the first one.</summary>
        private static void MigrateImplement()
        {
            if (Implements.Implements.Count > 0) return;
            Implements.Save(new Implement
            {
                Name = Implements.NextName(),
                Width = Settings.ToolWidthMeters,
                Overlap = AppSettings.ParseMeters(Settings.ToolOverlap, 0),
                Behind = AppSettings.ParseSigned(Settings.ToolBehind, 0),
                Right = AppSettings.ParseSigned(Settings.ToolRight, 0),
            });
        }

        /// <summary>
        /// Puts an implement on the tractor: its width, overlap, offsets (and headland width, if it has
        /// one) become the settings in use, and it is remembered as the active one.
        /// </summary>
        public static void UseImplement(Implement i)
        {
            if (i == null) return;
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            Implements.SetActive(i.Id);
            Settings.ToolWidth = i.Width.ToString("0.###", ci);
            Settings.ToolOverlap = i.Overlap.ToString("0.###", ci);
            Settings.ToolBehind = i.Behind.ToString("0.###", ci);
            Settings.ToolRight = i.Right.ToString("0.###", ci);
            if (i.HeadlandWidth.HasValue) Settings.HeadlandWidth = i.HeadlandWidth.Value.ToString("0.###", ci);
            Settings.Save();
            ApplySettings();
        }

        // ---------------------------------------------------------------- planter monitor

        /// <summary>The planter rows' lights (SeedControl over Bluetooth LE).</summary>
        public static PlanterMonitor Planter { get; } = CreatePlanterMonitor();

        /// <summary>"Work follows the planter" (Settings → Planter monitor).</summary>
        public static PlanterAutoWork AutoWork { get; } = new PlanterAutoWork();

        private static PlanterMonitor CreatePlanterMonitor()
        {
            var m = new PlanterMonitor();
            m.StatusReceived += OnPlanterStatus;
            return m;
        }

        /// <summary>
        /// Each planter message (Bluetooth thread): the rows' colours for painting the worked area
        /// row by row, and Work switched with the planter when that is on.
        /// </summary>
        private static void OnPlanterStatus(PlanterStatus s)
        {
            try
            {
                var rows = new byte[s.Rows.Count];
                for (int i = 0; i < rows.Length; i++)
                {
                    RowState st = s.Rows[i].State;
                    rows[i] = !s.Working ? CoverageMap.QualityNone : st == RowState.Ok ? CoverageMap.QualityOk
                        : st == RowState.Warn ? CoverageMap.QualityWarn : st == RowState.Alarm ? CoverageMap.QualityAlarm : CoverageMap.QualityNone;
                }
                Guidance.SetRowQuality(rows, s.ReceivedUtc);

                AppSettings settings = Settings;
                if (settings == null) return;
                bool? work = AutoWork.Update(settings.WorkFollowsPlanter && settings.PlanterEnabled, true, s.Working, Guidance.Working);
                if (work.HasValue) SetWorking(work.Value);
            }
            catch (Exception ex) { CrashLog.Record(ex, "Planter message"); }
        }

        /// <summary>The driver tapped the Work button: switch, and pause "Work follows the planter" until the planter is raised and lowered again.</summary>
        public static void ToggleWorkByHand()
        {
            bool on = !Guidance.Working;
            if (Settings.WorkFollowsPlanter && Settings.PlanterEnabled) AutoWork.ManualSwitch();
            SetWorking(on);
        }
        private static PlanterLink _planterLink;

        /// <summary>"Connected", "Connecting", "No connection" or "" when the planter monitor is off.</summary>
        public static string PlanterState => _planterLink?.State ?? "";
        public static PlanterInfo PlanterInfo => _planterLink?.Info;
        /// <summary>The planter's own settings (newer SeedControl firmware), once read; else null.</summary>
        public static PlanterSettings PlanterSettings => _planterLink?.Settings;
        public static bool PlanterSettingsSupported => _planterLink?.SettingsSupported == true && Planter.Connected;
        public static void RefreshPlanterSettings() => _planterLink?.RefreshSettings();

        /// <summary>
        /// Sends setting changes to the planter, in as few commands as fit; stops at the first that
        /// fails. Returns null when all went well, else the planter's reason (English).
        /// </summary>
        public static async System.Threading.Tasks.Task<string> SendPlanterSettings(IEnumerable<KeyValuePair<string, double>> changes)
        {
            PlanterLink link = _planterLink;
            if (link == null || !link.SettingsSupported) return "not supported";
            foreach (string cmd in PlanterSettings.Commands(changes))
            {
                string reply = await link.SendCommandAsync(cmd).ConfigureAwait(false);
                if (!PlanterSettings.ReplyOk(reply, out string why)) return why.Length > 0 ? why : "no reply";
            }
            return null;
        }

        /// <summary>Starts or stops the planter link as the settings say (on, and a planter chosen).</summary>
        public static void ApplyPlanter()
        {
            string address = Settings.PlanterEnabled && BluetoothAdapter.CheckBluetoothAddress(Settings.PlanterAddress) ? Settings.PlanterAddress : null;
            if (_planterLink != null && _planterLink.Address == address) return;
            _planterLink?.Stop();
            _planterLink = null;
            Planter.SetConnected(false);
            if (address == null) return;
            _planterLink = new PlanterLink(_context, Adapter, address, Planter, OnRowAlarms);
            _planterLink.Start();
        }

        /// <summary>
        /// The figures for the planting statistics: row spacing from Settings (else the planter's own,
        /// else 70 cm) and the target. Cheap; called by the screens before they show the statistics.
        /// </summary>
        public static PlanterSummary PlanterSummary()
        {
            PlanterStats st = Planter.Stats;
            double cm = ParseNumber(Settings.PlanterRowSpacingCm);
            PlanterSettings ps = PlanterSettings;
            double fromPlanter = ps != null && ps.Get("rowsp") > 0 ? ps.Get("rowsp") : PlanterInfo?.RowSpacingMeters ?? double.NaN;
            st.RowSpacingMeters = cm > 0 ? cm / 100.0 : !double.IsNaN(fromPlanter) && fromPlanter > 0 ? fromPlanter : 0.70;
            // Target: typed in Settings, else from the planter's own seed and row spacing.
            double target = ParseNumber(Settings.PlanterTarget);
            double planterTarget = ps?.TargetSeedsPerHa ?? double.NaN;
            st.TargetSeedsPerHa = target > 0 ? target : !double.IsNaN(planterTarget) ? planterTarget : 0;
            if (!_tripLoaded && _context != null)
            {
                _tripLoaded = true;
                st.TripHectares = _context.GetSharedPreferences("agopengps", Android.Content.FileCreationMode.Private).GetFloat("planter.trip", 0);
            }
            return st.Summary();
        }

        private static bool _tripLoaded;

        /// <summary>Keeps the planting trip across restarts (called when a screen goes to the background).</summary>
        public static void SavePlanterTrip()
        {
            if (_context == null || !_tripLoaded) return;
            _context.GetSharedPreferences("agopengps", Android.Content.FileCreationMode.Private).Edit()
                .PutFloat("planter.trip", (float)Planter.Stats.TripHectares).Apply();
        }

        private static double ParseNumber(string text) =>
            double.TryParse((text ?? "").Trim().Replace(',', '.').Replace(" ", ""), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double v) ? v : double.NaN;

        /// <summary>Rows that just turned red: a sound (unless muted) and which rows, for the screen.</summary>
        private static void OnRowAlarms(System.Collections.Generic.List<int> rows)
        {
            if (!Settings.Alerts.Contains(AlertKind.RowAlarm)) return;
            Sounds.Play(AlertKind.RowAlarm);
            PlanterStatus s = Planter.Last;
            var parts = rows.Select(i =>
            {
                string reason = s != null && i < s.Rows.Count ? PlanterMonitor.ReasonLabel(s.Rows[i].Reason) : "";
                return reason.Length == 0 ? Tr.F("row {0}", i + 1) : Tr.F("row {0} ({1})", i + 1, Tr.T(reason));
            });
            LastAlert = Tr.F("Planter alarm: {0}", string.Join(", ", parts));
            LastAlertUtc = DateTime.UtcNow;
        }

        // ---------------------------------------------------------------- markers

        /// <summary>Marks a spot at the tractor's position in the open field. Null without a position.</summary>
        public static FieldMarker AddMarker(MarkerKind kind)
        {
            GnssFix fix = Guidance.GetSnapshot().Fix;
            if (fix == null || !fix.HasPosition) return null;
            return Markers.Add(new FieldMarker { FieldId = Fields.Active?.Id, Latitude = fix.Latitude, Longitude = fix.Longitude, Kind = kind });
        }

        // ---------------------------------------------------------------- full backup

        private static string DataDir => _context.FilesDir.AbsolutePath;

        /// <summary>
        /// The data files for a full backup (fields, lines, jobs, tracks, worked areas), after saving
        /// what is still in memory. Keys are the relative paths of <see cref="Backup.IsDataFile"/>.
        /// </summary>
        public static Dictionary<string, byte[]> CollectData()
        {
            SaveCoverage(force: true);
            Jobs?.Save();
            var files = new Dictionary<string, byte[]>();
            string dir = DataDir;
            foreach (string name in new[] { Backup.FieldsFile, Backup.LinesFile, Backup.JobsFile, Backup.ImplementsFile, Backup.MarkersFile })
            {
                string path = Path.Combine(dir, name);
                if (File.Exists(path)) files[name] = File.ReadAllBytes(path);
            }
            foreach (string folder in new[] { Backup.TracksFolder, Backup.CoverageFolder })
            {
                string sub = Path.Combine(dir, folder);
                if (!Directory.Exists(sub)) continue;
                foreach (string path in Directory.GetFiles(sub))
                {
                    string rel = folder + "/" + Path.GetFileName(path);
                    if (Backup.IsDataFile(rel)) files[rel] = File.ReadAllBytes(path);
                }
            }
            return files;
        }

        /// <summary>
        /// Replaces all fields, lines, jobs, tracks and worked areas with the ones from a full backup
        /// and reloads them. A job running now is ended first.
        /// </summary>
        public static void ReplaceData(IDictionary<string, byte[]> files)
        {
            lock (Lock)
            {
                Jobs?.EndJob();
                Guidance.Working = false;
                Guidance.SetCoverage(null);
                string dir = DataDir;
                foreach (string name in new[] { Backup.FieldsFile, Backup.LinesFile, Backup.JobsFile, Backup.ImplementsFile, Backup.MarkersFile })
                    File.Delete(Path.Combine(dir, name));
                foreach (string folder in new[] { Backup.TracksFolder, Backup.CoverageFolder })
                {
                    string sub = Path.Combine(dir, folder);
                    if (Directory.Exists(sub)) foreach (string f in Directory.GetFiles(sub)) File.Delete(f);
                }
                foreach (KeyValuePair<string, byte[]> f in files)
                {
                    if (!Backup.IsDataFile(f.Key)) continue; // never write anywhere else
                    string path = Path.Combine(dir, f.Key.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllBytes(path, f.Value);
                }

                LoadStores(dir); // MigrateImplement covers an older backup without implements
                OpenSavedField();
                try { MoveSimulatorToField(); } catch (Exception ex) { CrashLog.Record(ex, "Could not move the simulator to the field"); }
            }
        }

        /// <summary>Bytes used by the app's data, by kind, for the Data page.</summary>
        public static (long Fields, long Jobs, long Tracks, long Coverage, long Map) StorageUse()
        {
            string dir = DataDir;
            long Size(string path) => File.Exists(path) ? new FileInfo(path).Length : 0;
            long Folder(string path) => Directory.Exists(path) ? Directory.GetFiles(path, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length) : 0;
            return (Size(Path.Combine(dir, Backup.FieldsFile)) + Size(Path.Combine(dir, Backup.LinesFile)),
                Size(Path.Combine(dir, Backup.JobsFile)),
                Folder(Path.Combine(dir, Backup.TracksFolder)),
                Folder(Path.Combine(dir, Backup.CoverageFolder)),
                Map?.DiskBytes() ?? 0);
        }

        // ---------------------------------------------------------------- fields and lines

        /// <summary>Opens a field (null closes it). A line of another field is put away.</summary>
        public static void OpenField(Field field)
        {
            SaveCoverage();
            Guidance.Working = false;
            Fields.SetActive(field?.Id);
            Field active = Fields.Active;
            Guidance.SetActiveField(active);
            Guidance.SetCoverage(LoadCoverage(active));
            AbLine line = Guidance.ActiveLine;
            if (line != null && line.FieldId != active?.Id) UseLine(null);
            MoveSimulatorToField();
        }

        /// <summary>In the simulator, puts the tractor in the middle of the open field. False if it cannot.</summary>
        public static bool MoveSimulatorToField()
        {
            GnssSimulator sim = Simulator;
            Field f = Fields.Active;
            if (sim == null || f == null || !f.TryGetCentre(out double lat, out double lon)) return false;
            sim.MoveTo(lat, lon);
            return true;
        }

        /// <summary>Re-reads the open field after its boundary or name changed.</summary>
        public static void RefreshField() => Guidance.SetActiveField(Fields.Active);

        public static void DeleteField(Field field)
        {
            bool wasOpen = Fields.Active?.Id == field.Id;
            if (wasOpen) Guidance.SetCoverage(null);
            try { File.Delete(CoveragePath(field)); } catch (IOException) { }
            Lines.DeleteForField(field.Id);
            Markers.DeleteForField(field.Id);
            Fields.Delete(field.Id);
            if (wasOpen) OpenField(null);
        }

        /// <summary>
        /// The simulator starts at the position in Settings, else in the open field, else at the
        /// last position, else near Zagreb.
        /// </summary>
        private static GnssSimulator CreateSimulator()
        {
            double lat = ParseDegrees(Settings.SimLatitude, 85);
            double lon = ParseDegrees(Settings.SimLongitude, 180);
            if (double.IsNaN(lon)) lat = double.NaN;
            if (double.IsNaN(lat))
            {
                Field f = Fields.Active;
                GnssFix last = Guidance.GetSnapshot().Fix;
                if (f != null && f.TryGetCentre(out double fLat, out double fLon))
                {
                    lat = fLat;
                    lon = fLon;
                }
                else if (last != null && last.HasPosition)
                {
                    lat = last.Latitude;
                    lon = last.Longitude;
                }
                else
                {
                    lat = 45.8150;
                    lon = 15.9819;
                }
            }

            var sim = new GnssSimulator(lat, lon) { Wheelbase = Settings.WheelbaseMeters };
            sim.SteerSource = () => Guidance.GetSnapshot().Steer;
            return sim;
        }

        private static double ParseDegrees(string text, double limit)
        {
            string t = (text ?? "").Trim().Replace(',', '.');
            return double.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v)
                && Math.Abs(v) <= limit ? v : double.NaN;
        }

        // ---------------------------------------------------------------- nudge

        /// <summary>Moves the active line by one nudge step to the right (+1) or left (-1) as seen while driving.</summary>
        public static void Nudge(int direction)
        {
            AbLine line = Guidance.ActiveLine;
            double n = Guidance.NudgeActiveLine(direction * Settings.NudgeStepMeters);
            if (line != null && !double.IsNaN(n)) Lines.SetNudge(line.Id, n);
        }

        public static void SnapLine()
        {
            AbLine line = Guidance.ActiveLine;
            double n = Guidance.SnapActiveLine();
            if (line != null && !double.IsNaN(n)) Lines.SetNudge(line.Id, n);
        }

        public static void ResetNudge()
        {
            AbLine line = Guidance.ActiveLine;
            Guidance.ResetNudge();
            if (line != null) Lines.SetNudge(line.Id, 0);
        }

        // ---------------------------------------------------------------- worked area

        private static DateTime _lastCoverageSave = DateTime.UtcNow;

        private static string CoveragePath(Field field)
            => Path.Combine(_context.FilesDir.AbsolutePath, "coverage", field.Id + ".bin");

        private static CoverageMap LoadCoverage(Field field)
        {
            if (field == null) return null;
            try { return CoverageMap.Load(CoveragePath(field)); }
            catch (Exception ex)
            {
                CrashLog.Record(ex, "Could not read the worked area of " + field.Name + ": shown empty");
                return null;
            }
        }

        public static void SetWorking(bool on)
        {
            Guidance.Working = on;
            if (!on) SaveCoverage();
        }

        /// <summary>Saves the open field's worked area if it changed (or always, with <paramref name="force"/>). Coverage without a field is not kept.</summary>
        public static void SaveCoverage(bool force = false)
        {
            Field field = Fields?.Active;
            CoverageMap map = Guidance.Coverage;
            _lastCoverageSave = DateTime.UtcNow;
            if (field == null || map == null || (!map.Dirty && !force)) return;
            try { map.Save(CoveragePath(field)); }
            catch (IOException) { /* storage full: try again next time */ }
        }

        /// <summary>Called regularly (screen and background service): saves the worked area every 30 s.</summary>
        public static void Tick()
        {
            if ((DateTime.UtcNow - _lastCoverageSave).TotalSeconds >= 30)
            {
                SaveCoverage();
                Jobs?.Save();
            }
            // Automatic colours: checked once a minute (the screen rebuilds when they change).
            if (Settings != null && Settings.AutoColours && (DateTime.UtcNow - _lastSunCheck).TotalSeconds >= 60)
            {
                _lastSunCheck = DateTime.UtcNow;
                bool? day = SunSaysDay();
                if (day.HasValue) Palette.SetDay(day.Value);
            }
            if (_context != null) AutoBackup.Tick(_context);
        }

        private static DateTime _lastSunCheck = DateTime.MinValue;

        /// <summary>Day (true) or night by the sun at the tractor, or at the open field; null when the place is not known.</summary>
        private static bool? SunSaysDay()
        {
            GnssFix fix = Guidance.GetSnapshot().Fix;
            double lat, lon;
            if (fix != null && fix.HasPosition) { lat = fix.Latitude; lon = fix.Longitude; }
            else if (Fields?.Active == null || !Fields.Active.TryGetCentre(out lat, out lon)) return null;
            return Sun.IsDay(lat, lon, DateTime.UtcNow);
        }

        /// <summary>Forgets the worked area of the open field.</summary>
        public static void ClearCoverage()
        {
            CoverageMap map = Guidance.Coverage;
            if (map == null) return;
            map.Clear();
            SaveCoverage();
        }

        public static void UseLine(AbLine line)
        {
            Lines.SetActive(line?.Id);
            if (line != null) Guidance.Contour = false; // a line replaces contour guidance
            Guidance.SetActiveLine(line == null ? null : Lines.Active);
        }

        // ---------------------------------------------------------------- AutoSteer

        /// <summary>Decides when steering may be on and the wheel angle; used only from the steer loop or under <see cref="SteerLock"/>.</summary>
        public static SteerController Steer { get; } = new SteerController();
        private static readonly object SteerLock = new object();
        private static volatile SteerFeedback _steerFeedback;
        private static volatile SteerCommand _lastSteerCommand;
        private static volatile bool _steerRunning, _steerConfigDirty = true;
        private static System.Threading.Thread _steerThread;
        private static int _steerConnects = -1;

        /// <summary>Latest message from the steer module, or null.</summary>
        public static SteerFeedback SteerFeedback => _steerFeedback;

        /// <summary>What was last sent to the module, or null.</summary>
        public static SteerCommand LastSteerCommand => _lastSteerCommand;

        public static bool SteerEngaged => Steer.Engaged;

        private static SteerInputs SteerInputsNow()
        {
            LinkSnapshot link = Link?.GetSnapshot();
            return SteerInputs.From(Guidance.GetSnapshot(), link != null && link.State == LinkState.Connected, _steerFeedback, DateTime.UtcNow);
        }

        /// <summary>The AutoSteer button: switches on (returns why it cannot, English, or null) or off.</summary>
        public static string ToggleSteer()
        {
            if (!Settings.SteerEnabled) return "Switch AutoSteer on in Settings first";
            lock (SteerLock)
            {
                if (Steer.Engaged)
                {
                    Steer.Disengage();
                    return null;
                }
                SteerOffReason r = Steer.TryEngage(SteerInputsNow());
                if (r == SteerOffReason.None)
                {
                    Sounds.PlaySteer(true);
                    return null;
                }
                return SteerController.Message(r);
            }
        }

        /// <summary>Sets the wheel angle sensor zero so the wheel angle now reads 0. False without module messages.</summary>
        public static bool ZeroWheelAngle()
        {
            SteerFeedback fb = _steerFeedback;
            if (fb == null || (DateTime.UtcNow - fb.ReceivedUtc).TotalSeconds > 2) return false;
            SteerSettings s = Settings.BuildSteerSettings();
            // The module reads (raw + offset) / counts per degree, so the offset moves by the angle in counts.
            double counts = fb.ActualAngle * Math.Max(1, s.CountsPerDegree);
            if (fb.ActualAngle < 0 && s.Ackermann > 0) counts /= s.Ackermann / 100.0;
            Settings.SteerWasOffset = ((int)Math.Round(s.WasOffset - counts)).ToString(System.Globalization.CultureInfo.InvariantCulture);
            Settings.Save();
            ApplySettings();
            return true;
        }

        /// <summary>The U-turn button: off, then turning right, then left, then off again.</summary>
        public static void CycleUTurn()
        {
            if (!Settings.UTurnOn)
            {
                Settings.UTurnOn = true;
                Guidance.UTurnRight = true;
            }
            else if (Guidance.UTurnRight) Guidance.UTurnRight = false;
            else Settings.UTurnOn = false;
            Settings.Save();
        }

        /// <summary>The pass button: turn into the next, 2nd or 3rd pass.</summary>
        public static void CycleUTurnPass()
        {
            Settings.UTurnPass = Settings.UTurnPass % 3 + 1;
            Settings.Save();
            Guidance.UTurnSkip = Settings.UTurnPass - 1;
        }

        private static void StartSteerLoop()
        {
            _steerRunning = true;
            _steerConnects = -1;
            _steerFeedback = null;
            var t = new System.Threading.Thread(SteerLoop) { IsBackground = true, Name = "AutoSteer" };
            _steerThread = t;
            t.Start();
        }

        private static void StopSteerLoop()
        {
            _steerRunning = false;
            lock (SteerLock) Steer.Disengage();
            Guidance.UTurnEnabled = false;
            _steerThread?.Join(500);
            _steerThread = null;
        }

        /// <summary>10 times a second while connected: the checks, and PGN 254 to the module (also with AutoSteer off, as AgOpenGPS does).</summary>
        private static void SteerLoop()
        {
            var period = TimeSpan.FromMilliseconds(100);
            DateTime next = DateTime.UtcNow;
            while (_steerRunning)
            {
                try
                {
                    LinkSupervisor link = Link;
                    if (link != null && Settings.SteerEnabled)
                    {
                        // Settings to the module on every new connection and after a change.
                        LinkSnapshot snap = link.GetSnapshot();
                        if (snap.State == LinkState.Connected && (snap.Connects != _steerConnects || _steerConfigDirty))
                        {
                            SteerSettings ss;
                            lock (SteerLock) ss = Steer.Settings.Clone();
                            if (link.SendFrame(SteerPgn.BuildSettings(ss)) && link.SendFrame(SteerPgn.BuildConfig(ss)))
                            {
                                _steerConnects = snap.Connects;
                                _steerConfigDirty = false;
                            }
                        }

                        SteerCommand cmd;
                        SteerOffReason off;
                        lock (SteerLock)
                        {
                            // Headland turns only while AutoSteer drives; switching off cancels a running turn.
                            bool turns = Settings.UTurnOn && Steer.Engaged;
                            if (Guidance.UTurnEnabled != turns) Guidance.UTurnEnabled = turns;
                            cmd = Steer.Update(SteerInputsNow());
                            off = Steer.TakeAutomaticOff();
                        }
                        _lastSteerCommand = cmd;
                        link.SendFrame(cmd.Frame);
                        if (off != SteerOffReason.None)
                        {
                            Sounds.PlaySteer(false);
                            LastAlert = SteerController.Message(off);
                            LastAlertUtc = DateTime.UtcNow;
                        }
                    }
                    else
                    {
                        _lastSteerCommand = null;
                        if (Guidance.UTurnEnabled) Guidance.UTurnEnabled = false;
                    }
                }
                catch (Exception)
                {
                    // Never let one bad cycle end the loop; the module's own watchdog stops the motor meanwhile.
                }

                next += period;
                TimeSpan wait = next - DateTime.UtcNow;
                if (wait > TimeSpan.Zero) System.Threading.Thread.Sleep(wait);
                else next = DateTime.UtcNow; // fell behind: do not try to catch up
            }
        }

        // ---------------------------------------------------------------- connection

        /// <summary>Starts the link to the saved device. Returns a message when it cannot.</summary>
        public static string Connect()
        {
            lock (Lock)
            {
                if (IsConnected) return null;
                AppSettings settings = Settings;
                while (RawLog.TryDequeue(out _)) { }

                LinkSupervisor link;
                if (settings.UseSimulator)
                {
                    GnssSimulator sim = CreateSimulator();
                    Simulator = sim;
                    link = new LinkSupervisor(ct => new SimulatorLink(sim), () => null);
                }
                else
                {
                    string address = Settings.DeviceAddress;
                    if (!BluetoothAdapter.CheckBluetoothAddress(address)) return "Pick the receiver in Settings first";
                    BluetoothAdapter adapter = Adapter;
                    Simulator = null;
                    link = new LinkSupervisor(ct => BluetoothLink.Connect(adapter, address, ct), settings.BuildNtripProfile);
                }
                link.FixUpdated += Guidance.OnFix;
                link.SteerFeedbackReceived += fb => _steerFeedback = fb;
                link.SentenceReceived += line =>
                {
                    if (!Settings.ShowRawLog) return;
                    RawLog.Enqueue(line);
                    while (RawLog.Count > RawLogLines) RawLog.TryDequeue(out _);
                };
                Link = link;
                link.Start();
                StartService();
                StartAlerts();
                StartSteerLoop();

                if (settings.UseSimulator) return "Simulator: set speed with + / -, steer with < >, or press Auto";
                return settings.NtripEnabled && settings.BuildNtripProfile() == null
                    ? "NTRIP settings incomplete - connecting without corrections"
                    : null;
            }
        }

        /// <summary>Stops the link. Blocks up to a few seconds: call it off the UI thread.</summary>
        public static void Disconnect()
        {
            LinkSupervisor link;
            lock (Lock)
            {
                link = Link;
                Link = null;
            }
            StopAlerts(); // pressing Disconnect is not "connection lost"
            StopSteerLoop();
            link?.Stop();
            Simulator = null;
            try { _context.StopService(new Intent(_context, typeof(GnssService))); }
            catch (Java.Lang.Exception) { }
        }

        /// <summary>Applies changed connection settings: reconnects if connected. Off the UI thread.</summary>
        public static void Reconnect()
        {
            if (!IsConnected) return;
            Disconnect();
            Connect();
        }

        private static void StartService()
        {
            try
            {
                _context.StartForegroundService(new Intent(_context, typeof(GnssService)));
            }
            catch (Java.Lang.Exception)
            {
                // Android refuses a foreground service started from the background (e.g. a
                // reconnect while the app is not visible). The link still runs while the app is open.
            }
        }
    }
}
