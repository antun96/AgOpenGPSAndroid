using System.Globalization;
using Android.Content;
using AgLibrary.Ntrip;

namespace AgOpenGPS.Droid
{
    /// <summary>Settings kept between runs (Android SharedPreferences).</summary>
    public sealed class AppSettings
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private readonly ISharedPreferences _prefs;

        public AppSettings(Context context)
        {
            _prefs = context.GetSharedPreferences("agopengps", FileCreationMode.Private);
            DeviceAddress = Str("bt.address", "");
            AutoConnect = Bool("bt.autoconnect", true);
            PlanterEnabled = Bool("planter.enabled", false);
            PlanterAddress = Str("planter.address", "");
            PlanterName = Str("planter.name", "");
            NtripEnabled = Bool("ntrip.enabled", false);
            NtripHost = Str("ntrip.host", "");
            NtripPort = Str("ntrip.port", "2101");
            NtripMount = Str("ntrip.mount", "");
            NtripUser = Str("ntrip.user", "");
            NtripPassword = Str("ntrip.password", "");
            NtripGgaSeconds = Str("ntrip.gga", "10");
            ToolWidth = Str("tool.width", "6.0");
            ToolOverlap = Str("tool.overlap", "0.0");
            ShowRawLog = Bool("ui.rawlog", false);
            Language = Str("ui.language", Tr.System);
            DayColours = Bool("ui.dayColours", false);
            AutoColours = Bool("ui.autoColours", false);
            VehiclePicture = Str("vehicle.picture", "Arrow");
            GuidanceBeeps = Bool("beeps.on", false);
            BeepQuietCm = Str("beeps.quiet", "10");
            AutoBackupEnabled = Bool("backup.auto", false);
            AutoBackupFolder = Str("backup.folder", "");
            AutoBackupError = Str("backup.error", "");
            AutoBackupLastUtc = long.TryParse(Str("backup.last", ""), out long ticks) ? new System.DateTime(ticks, System.DateTimeKind.Utc) : System.DateTime.MinValue;
            HeadlandWidth = Str("headland.width", "0");
            TramTrack = Str("tram.track", "1.8");
            AutoHeadland = Bool("headland.auto", true);
            foreach (AgOpenGPS.Mobile.Core.AlertKind k in (AgOpenGPS.Mobile.Core.AlertKind[])System.Enum.GetValues(typeof(AgOpenGPS.Mobile.Core.AlertKind)))
                if (Bool("alert." + k, k != AgOpenGPS.Mobile.Core.AlertKind.OffLine)) Alerts.Add(k);
            AlertEdgeMeters = Str("alert.edgeMeters", "5");
            AlertOffLineCm = Str("alert.offLineCm", "20");
            RecordCoverage = Bool("coverage.record", true);
            AntennaHeight = Str("vehicle.antennaHeight", "0");
            AntennaForward = Str("vehicle.antennaForward", "0");
            AntennaRight = Str("vehicle.antennaRight", "0");
            ToolBehind = Str("tool.behind", "0");
            ToolRight = Str("tool.right", "0");
            Wheelbase = Str("vehicle.wheelbase", "3.0");
            NudgeStepCm = Str("guidance.nudgeCm", "5");
            UseSimulator = Bool("sim.enabled", false);
            SimLatitude = Str("sim.lat", "");
            SimLongitude = Str("sim.lon", "");
            ShowMap = Bool("map.show", true);
            MapUrl = Str("map.url", AgOpenGPS.Mobile.Core.Guidance.MapTiles.DefaultUrl);
            MapMaxZoom = Str("map.maxZoom", AgOpenGPS.Mobile.Core.Guidance.MapTiles.MaxZoom.ToString(Inv));
            MapAttribution = Str("map.attribution", AgOpenGPS.Mobile.Core.Guidance.MapTiles.DefaultAttribution);
            ShowCoverage = Bool("coverage.show", true);
        }

        public string DeviceAddress;
        /// <summary>Planter monitor (SeedControl over Bluetooth LE): on, and the chosen planter.</summary>
        public bool PlanterEnabled;
        public string PlanterAddress, PlanterName;
        public bool AutoConnect;
        public bool NtripEnabled;
        public string NtripHost, NtripPort, NtripMount, NtripUser, NtripPassword, NtripGgaSeconds;
        /// <summary>Implement width and overlap in metres, as typed.</summary>
        public string ToolWidth, ToolOverlap;
        public bool ShowRawLog;
        /// <summary>"system", "en" or "hr" (see <see cref="Tr"/>).</summary>
        public string Language;
        /// <summary>Light colours for bright sun; dark (false) for night.</summary>
        public bool DayColours;
        /// <summary>Day or night colours by themselves, from sunrise and sunset at the tractor.</summary>
        public bool AutoColours;
        /// <summary>How the vehicle is drawn on the map: a <see cref="Droid.VehiclePicture"/> name.</summary>
        public string VehiclePicture;
        /// <summary>Steering beeps (high = steer right, low = steer left), quiet within BeepQuietCm of the line.</summary>
        public bool GuidanceBeeps;
        public string BeepQuietCm;
        public double BeepQuietMeters => ParseMeters(BeepQuietCm, 10) / 100.0;
        /// <summary>Automatic backups into a folder picked once (a document tree URI).</summary>
        public bool AutoBackupEnabled;
        public string AutoBackupFolder, AutoBackupError;
        public System.DateTime AutoBackupLastUtc;

        /// <summary>Saves only the automatic backup's own state (from the background, after a backup).</summary>
        public void SaveAutoBackupState()
        {
            _prefs.Edit()
                .PutString("backup.last", AutoBackupLastUtc == System.DateTime.MinValue ? "" : AutoBackupLastUtc.Ticks.ToString(Inv))
                .PutString("backup.error", AutoBackupError ?? "")
                .Commit();
        }

        /// <summary>Settings that belong to this tablet and are not carried in backups.</summary>
        private static bool TabletOnly(string key) => key == "bt.address" || key.StartsWith("backup.", System.StringComparison.Ordinal);
        /// <summary>Headland width in metres as typed; 0 = no headland.</summary>
        public string HeadlandWidth;
        /// <summary>Wheel spacing of the sprayer (tramline tracks), metres, as typed.</summary>
        public string TramTrack;
        public double TramTrackMeters => ParseMeters(TramTrack, 1.8);
        /// <summary>Work off in the headland, on again in the main part.</summary>
        public bool AutoHeadland;
        public double HeadlandWidthMeters => ParseMeters(HeadlandWidth, 0);

        /// <summary>All settings as stored, for a backup. The paired Bluetooth device is left out: it belongs to this tablet.</summary>
        /// <summary>Keys read as switches (on/off), so a backup's "True"/"False" text goes back in as a switch.</summary>
        private static readonly System.Collections.Generic.HashSet<string> BoolKeys = new System.Collections.Generic.HashSet<string>();

        /// <summary>
        /// A switch. Also reads one stored as the text "True"/"False" (older backups did that) instead
        /// of crashing, and stores it back as a switch.
        /// </summary>
        private bool Bool(string key, bool fallback)
        {
            lock (BoolKeys) BoolKeys.Add(key);
            try { return _prefs.GetBoolean(key, fallback); }
            catch (Java.Lang.ClassCastException)
            {
                bool value = bool.TryParse(Raw(key), out bool b) ? b : fallback;
                _prefs.Edit().PutBoolean(key, value).Commit();
                return value;
            }
        }

        /// <summary>A text setting; one stored as another type is read as its text.</summary>
        private string Str(string key, string fallback)
        {
            try { return _prefs.GetString(key, fallback); }
            catch (Java.Lang.ClassCastException) { return Raw(key) ?? fallback; }
        }

        private string Raw(string key)
            => _prefs.All != null && _prefs.All.TryGetValue(key, out object v) && v != null ? System.Convert.ToString(v, Inv) : null;

        public System.Collections.Generic.IDictionary<string, object> ExportAll()
        {
            var d = new System.Collections.Generic.Dictionary<string, object>();
            foreach (var kv in _prefs.All)
            {
                if (TabletOnly(kv.Key)) continue;
                // Switches come out of Android as .NET bool (or Java Boolean): keep them switches, not text.
                if (kv.Value is bool b) d[kv.Key] = b;
                else if (kv.Value is Java.Lang.Boolean jb) d[kv.Key] = jb.BooleanValue();
                else if (kv.Value != null) d[kv.Key] = System.Convert.ToString(kv.Value, Inv);
            }
            return d;
        }

        /// <summary>Writes settings from a backup (strings and switches); the app reloads them afterwards.</summary>
        public void ImportAll(System.Collections.Generic.IDictionary<string, object> values)
        {
            ISharedPreferencesEditor e = _prefs.Edit();
            foreach (var kv in values)
            {
                if (TabletOnly(kv.Key)) continue;
                bool isSwitch;
                lock (BoolKeys) isSwitch = BoolKeys.Contains(kv.Key);
                if (kv.Value is bool b) e.PutBoolean(kv.Key, b);
                else if (kv.Value is string s && isSwitch && bool.TryParse(s, out bool sb)) e.PutBoolean(kv.Key, sb); // older backups
                else if (kv.Value is string s2) e.PutString(kv.Key, s2);
            }
            e.Commit();
        }

        /// <summary>Alerts that sound (all but "off the line" by default).</summary>
        public readonly System.Collections.Generic.HashSet<AgOpenGPS.Mobile.Core.AlertKind> Alerts =
            new System.Collections.Generic.HashSet<AgOpenGPS.Mobile.Core.AlertKind>();
        public string AlertEdgeMeters, AlertOffLineCm;

        public AgOpenGPS.Mobile.Core.AlertSettings BuildAlertSettings()
        {
            var a = new AgOpenGPS.Mobile.Core.AlertSettings
            {
                EdgeWarningMeters = System.Math.Max(0.5, ParseMeters(AlertEdgeMeters, 5)),
                OffLineMeters = System.Math.Max(0.02, ParseMeters(AlertOffLineCm, 20) / 100.0),
            };
            a.Enabled.Clear();
            foreach (var k in Alerts) a.Enabled.Add(k);
            return a;
        }
        /// <summary>Vehicle and implement offsets in metres, as typed (see VehicleGeometry).</summary>
        public string AntennaHeight, AntennaForward, AntennaRight, ToolBehind, ToolRight, Wheelbase;
        public string NudgeStepCm;
        public bool UseSimulator;
        /// <summary>Simulator start position; empty = the open field, or the last position.</summary>
        public string SimLatitude, SimLongitude;
        public bool ShowMap;
        public string MapUrl, MapAttribution, MapMaxZoom;

        /// <summary>Most detailed map zoom to request, 10 to 22.</summary>
        public int MapMaxZoomLevel
        {
            get
            {
                int.TryParse(MapMaxZoom, NumberStyles.Integer, Inv, out int z);
                return z < 10 ? AgOpenGPS.Mobile.Core.Guidance.MapTiles.MaxZoom : System.Math.Min(AgOpenGPS.Mobile.Core.Guidance.MapTiles.AbsoluteMaxZoom, z);
            }
        }

        /// <summary>Record the worked area (Work button and statistics).</summary>
        public bool RecordCoverage;
        /// <summary>Draw the worked area on the map.</summary>
        public bool ShowCoverage;

        /// <summary>Distance between passes: implement width minus overlap, like AgOpenGPS.</summary>
        public double WorkingWidthMeters
        {
            get
            {
                double width = ParseMeters(ToolWidth, 6.0);
                double overlap = ParseMeters(ToolOverlap, 0.0);
                return System.Math.Max(0.1, width - overlap);
            }
        }

        /// <summary>Full implement width: the width of the strip painted as worked.</summary>
        public double ToolWidthMeters => System.Math.Max(0.1, ParseMeters(ToolWidth, 6.0));

        public AgOpenGPS.Mobile.Core.Guidance.VehicleGeometry BuildVehicleGeometry()
        {
            return new AgOpenGPS.Mobile.Core.Guidance.VehicleGeometry
            {
                AntennaHeight = ParseSigned(AntennaHeight, 0),
                AntennaForward = ParseSigned(AntennaForward, 0),
                AntennaRight = ParseSigned(AntennaRight, 0),
                ToolBehind = ParseSigned(ToolBehind, 0),
                ToolRight = ParseSigned(ToolRight, 0),
            };
        }

        public double WheelbaseMeters => System.Math.Max(0.5, ParseMeters(Wheelbase, 3.0));

        /// <summary>Nudge step in metres (typed in cm).</summary>
        public double NudgeStepMeters => System.Math.Max(0.005, ParseMeters(NudgeStepCm, 5) / 100.0);

        /// <summary>A number that may be negative (offsets to the left or behind), with . or , as decimal mark.</summary>
        public static double ParseSigned(string text, double fallback)
        {
            string t = (text ?? "").Trim().Replace(',', '.');
            return double.TryParse(t, NumberStyles.Float, Inv, out double v) && v > -100 && v < 100 ? v : fallback;
        }

        public static double ParseMeters(string text, double fallback)
        {
            // Accept a decimal comma too: many tablets have a European keyboard.
            string t = (text ?? "").Trim().Replace(',', '.');
            return double.TryParse(t, NumberStyles.Float, Inv, out double v) && v >= 0 && v < 100 ? v : fallback;
        }

        public void Save()
        {
            var alertEdit = _prefs.Edit();
            foreach (AgOpenGPS.Mobile.Core.AlertKind k in (AgOpenGPS.Mobile.Core.AlertKind[])System.Enum.GetValues(typeof(AgOpenGPS.Mobile.Core.AlertKind)))
                alertEdit.PutBoolean("alert." + k, Alerts.Contains(k));
            alertEdit.Apply();

            _prefs.Edit()
                .PutString("bt.address", DeviceAddress)
                .PutBoolean("bt.autoconnect", AutoConnect)
                .PutBoolean("planter.enabled", PlanterEnabled)
                .PutString("planter.address", PlanterAddress)
                .PutString("planter.name", PlanterName)
                .PutBoolean("ntrip.enabled", NtripEnabled)
                .PutString("ntrip.host", NtripHost)
                .PutString("ntrip.port", NtripPort)
                .PutString("ntrip.mount", NtripMount)
                .PutString("ntrip.user", NtripUser)
                .PutString("ntrip.password", NtripPassword)
                .PutString("ntrip.gga", NtripGgaSeconds)
                .PutString("tool.width", ToolWidth)
                .PutString("tool.overlap", ToolOverlap)
                .PutBoolean("ui.rawlog", ShowRawLog)
                .PutString("ui.language", Language)
                .PutBoolean("ui.dayColours", DayColours)
                .PutBoolean("ui.autoColours", AutoColours)
                .PutString("vehicle.picture", VehiclePicture ?? "Arrow")
                .PutBoolean("beeps.on", GuidanceBeeps)
                .PutString("beeps.quiet", BeepQuietCm ?? "10")
                .PutBoolean("backup.auto", AutoBackupEnabled)
                .PutString("backup.folder", AutoBackupFolder ?? "")
                .PutString("headland.width", HeadlandWidth)
                .PutString("tram.track", TramTrack)
                .PutBoolean("headland.auto", AutoHeadland)
                .PutString("alert.edgeMeters", AlertEdgeMeters)
                .PutString("alert.offLineCm", AlertOffLineCm)
                .PutBoolean("coverage.record", RecordCoverage)
                .PutBoolean("coverage.show", ShowCoverage)
                .PutString("vehicle.antennaHeight", AntennaHeight)
                .PutString("vehicle.antennaForward", AntennaForward)
                .PutString("vehicle.antennaRight", AntennaRight)
                .PutString("tool.behind", ToolBehind)
                .PutString("tool.right", ToolRight)
                .PutString("vehicle.wheelbase", Wheelbase)
                .PutString("guidance.nudgeCm", NudgeStepCm)
                .PutBoolean("sim.enabled", UseSimulator)
                .PutString("sim.lat", SimLatitude)
                .PutString("sim.lon", SimLongitude)
                .PutBoolean("map.show", ShowMap)
                .PutString("map.url", MapUrl)
                .PutString("map.attribution", MapAttribution)
                .PutString("map.maxZoom", MapMaxZoom)
                .Apply();
        }

        /// <summary>Everything that needs a reconnect when changed.</summary>
        public string ConnectionKey =>
            string.Join("|", DeviceAddress, UseSimulator, NtripEnabled, NtripHost, NtripPort, NtripMount, NtripUser, NtripPassword, NtripGgaSeconds);

        /// <summary>The caster to use, or null when NTRIP is off or the settings are incomplete
        /// (the Pi may be doing NTRIP itself).</summary>
        public NtripProfile BuildNtripProfile()
        {
            if (!NtripEnabled || string.IsNullOrWhiteSpace(NtripHost) || string.IsNullOrWhiteSpace(NtripMount)) return null;
            if (!int.TryParse(NtripPort, NumberStyles.Integer, Inv, out int port) || port <= 0 || port > 65535) return null;
            int.TryParse(NtripGgaSeconds, NumberStyles.Integer, Inv, out int gga);
            return new NtripProfile(NtripHost, port, NtripMount, NtripUser, NtripPassword, NtripVersion.Auto, gga);
        }
    }
}
