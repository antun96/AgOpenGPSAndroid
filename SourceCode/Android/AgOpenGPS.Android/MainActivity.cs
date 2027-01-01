using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Views;
using Android.Widget;
using AgLibrary.Ntrip;
using AgOpenGPS.Mobile.Core;
using AgOpenGPS.Mobile.Core.Guidance;

namespace AgOpenGPS.Droid
{
    /// <summary>
    /// Driving screen: fix status, the guidance view with passes and field boundary, distance off
    /// the line, edge warning, and buttons for fields, boundary recording, A / B and lines.
    /// </summary>
    [Activity(Label = "@string/app_name", LaunchMode = LaunchMode.SingleTask,
        Theme = "@android:style/Theme.Material.Light.NoActionBar",
        ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout
            | ConfigChanges.SmallestScreenSize | ConfigChanges.KeyboardHidden | ConfigChanges.Keyboard)]
    public class MainActivity : Activity
    {
        private const int PermissionRequest = 1;
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        private Handler _ui;
        private int _builtLanguage, _builtPalette;
        private DateTime _shownAlertUtc;
        private string _askedJobId; // the job whose work type was asked for (once per job)
        private bool _refreshing;
        private bool _autoConnectTried;
        private LineKind _kind = LineKind.Straight;

        private TextView _workLabel;
        private TextView _fixBadge, _fixInfo, _xte, _lineInfo, _edge, _accuracy, _recordInfo, _stats;
        private LightbarView _lightbar;
        private LinearLayout _simPanel, _cornerRow, _editRow;
        private LegendView _legend;
        private readonly GuidanceBeeper _beeper = new GuidanceBeeper();
        private Button _legendButton;
        private static bool _legendOpen; // kept across screen rebuilds (language or colour change)
        private Button _editBoundary, _editSave, _editUndo;
        private BoundaryEditor _editor;
        private string _editFieldId;
        // What the editor or a driven recording is for: the field boundary, a new obstacle, or obstacle n.
        private const int TargetBoundary = -1, TargetNewHole = -2, TargetHeadland = -3;
        private int _editTarget = TargetBoundary, _recordTarget = TargetBoundary;
        private Button _obstacles, _headlandButton;
        // Right panel in three tabs: driving (default), field set-up, line set-up.
        private enum PanelTab { Drive, Field, Lines, Planter }
        private static PanelTab _panelTab = PanelTab.Drive;
        private readonly Dictionary<PanelTab, (LinearLayout Page, Button Button)> _panelTabs = new Dictionary<PanelTab, (LinearLayout, Button)>();
        private bool _wasRecordingBoundary, _wasRecordingLine;
        private TextView _driveInfo;
        private Button _implementButton;
        private HorizontalScrollView _simScroll;
        private RowLightsView _rowLights;
        private PlanterStatsPanel _planterStats;
        private bool _builtPortrait;

        /// <summary>Taller than wide: the portrait layout.</summary>
        private bool IsPortrait => Resources.Configuration.Orientation == global::Android.Content.Res.Orientation.Portrait;

        /// <summary>Turning the tablet: build the screen again for the other layout (the state lives in AppState).</summary>
        public override void OnConfigurationChanged(global::Android.Content.Res.Configuration newConfig)
        {
            base.OnConfigurationChanged(newConfig);
            if (IsPortrait != _builtPortrait) Recreate();
        }
        private Button _planterDose, _planterSpot;
        private TextView _planterSetHint;
        private DateTime _planterSettingsRead;

        /// <summary>Quick switch of a planter on/off setting (dosing, spot dosing).</summary>
        private void TogglePlanter(string key)
        {
            PlanterSettings ps = AppState.PlanterSettings;
            if (!AppState.PlanterSettingsSupported || ps == null || !ps.Has(key)) { PlanterSettingsDialog.Show(this); return; }
            PlanterSettingsDialog.Toggle(this, key, ps.Get(key) == 0);
        }

        /// <summary>The quick switches show the planter's state; the dosing from its status message (live).</summary>
        private void RenderPlanterSettings(PlanterStatus last, bool fresh)
        {
            PlanterSettings ps = AppState.PlanterSettings;
            bool ok = AppState.PlanterSettingsSupported && ps != null;
            bool dose = fresh && last != null ? last.Dosing : ok && ps.Get("dose") != 0;
            bool spot = ok && ps.Get("spot") != 0;
            _planterDose.Visibility = ok && ps.Has("dose") ? ViewStates.Visible : ViewStates.Gone;
            _planterSpot.Visibility = ok && ps.Has("spot") ? ViewStates.Visible : ViewStates.Gone;
            string doseText = dose ? Tr.T("Micro-granules: ON") : Tr.T("Micro-granules: OFF");
            if (_planterDose.Text != doseText) _planterDose.Text = doseText;
            _planterDose.SetBackgroundColor(Color.ParseColor(dose ? "#2E7D32" : "#9E9E9E"));
            _planterDose.SetTextColor(Color.White);
            string spotText = spot ? Tr.T("Spot dosing: ON") : Tr.T("Spot dosing: OFF (continuous)");
            if (_planterSpot.Text != spotText) _planterSpot.Text = spotText;
            _planterSetHint.Text = ok ? "" : !AppState.Planter.Connected ? Tr.T("Connect the planter to change its settings.")
                : AppState.PlanterSettingsSupported ? Tr.T("Reading the planter's settings...")
                : Tr.T("This planter's firmware has no settings over Bluetooth: update SeedControl.");
        }
        private string _workKey;
        private ScrollView _panelScroll;
        private Button _followButton, _tiltButton;
        private CompassView _compass;
        private TextView _simSpeed;
        private Button _steer, _uturn, _uturnPass;
        private LinearLayout _uturnRow;
        private TextView _steerInfo;
        private Button _simAuto;
        private Button _connect, _work, _field, _boundary, _cancelBoundary, _straight, _curve, _pivot, _path, _contour, _a, _b, _cancel;
        private GuidanceView _view;

        protected override void OnCreate(Bundle savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            Window.AddFlags(WindowManagerFlags.KeepScreenOn);
            AppState.Init(this);
            _ui = new Handler(Looper.MainLooper);
            SetContentView(Ui.KeepClearOfSystemBars(BuildLayout()));
            _builtLanguage = Tr.Version;
            _builtPalette = Palette.Version;

            if (!HasBluetoothPermission()) RequestPermissionsNeeded();
            else
            {
                RequestPermissionsNeeded(); // notifications, if not granted yet
                TryAutoConnect();
            }
        }

        protected override void OnResume()
        {
            base.OnResume();
            if (_builtLanguage != Tr.Version || _builtPalette != Palette.Version)
            {
                Recreate(); // the language was changed in Settings: rebuild with the new texts
                return;
            }
            _refreshing = true;
            _ui.Post(Refresh);
        }

        protected override void OnPause()
        {
            _refreshing = false;
            AppState.SavePlanterTrip();
            base.OnPause();
        }

        protected override void OnDestroy()
        {
            _beeper.Dispose();
            base.OnDestroy();
        }

        // The connection is not stopped when this screen closes: it keeps running in the
        // background (GnssService) until Disconnect, here or in the notification.

        public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
        {
            base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
            if (requestCode != PermissionRequest) return;
            if (HasBluetoothPermission()) TryAutoConnect();
            else Toast.MakeText(this, Tr.T("Bluetooth permission is needed to talk to the receiver"), ToastLength.Long).Show();
        }

        private bool HasBluetoothPermission()
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(31)) return true; // granted at install before Android 12
            return CheckSelfPermission(Manifest.Permission.BluetoothConnect) == Permission.Granted;
        }

        private void RequestPermissionsNeeded()
        {
            var wanted = new List<string>();
            if (OperatingSystem.IsAndroidVersionAtLeast(31) && CheckSelfPermission(Manifest.Permission.BluetoothConnect) != Permission.Granted)
                wanted.Add(Manifest.Permission.BluetoothConnect);
            if (OperatingSystem.IsAndroidVersionAtLeast(33) && CheckSelfPermission(Manifest.Permission.PostNotifications) != Permission.Granted)
                wanted.Add(Manifest.Permission.PostNotifications);
            if (wanted.Count > 0) RequestPermissions(wanted.ToArray(), PermissionRequest);
        }

        private void TryAutoConnect()
        {
            if (_autoConnectTried) return;
            _autoConnectTried = true;
            AppSettings s = AppState.Settings;
            if (s.AutoConnect && (s.UseSimulator || !string.IsNullOrEmpty(s.DeviceAddress))) Connect();
        }

        /// <summary>Shows a message, translated (also messages from the core library).</summary>
        private void Toast_(string text, bool longer = false)
            => Toast.MakeText(this, Tr.T(text), longer ? ToastLength.Long : ToastLength.Short).Show();

        // ---------------------------------------------------------------- connection

        private void Connect()
        {
            if (!HasBluetoothPermission())
            {
                RequestPermissionsNeeded();
                return;
            }
            string message = AppState.Connect();
            if (message != null) Toast_(message, true);
            if (!AppState.IsConnected && message != null && message.StartsWith("Pick", StringComparison.Ordinal))
                StartActivity(new Intent(this, typeof(SettingsActivity)));
        }

        private void OnConnectClicked()
        {
            if (!AppState.IsConnected)
            {
                Connect();
                return;
            }
            _connect.Enabled = false;
            Task.Run(AppState.Disconnect).ContinueWith(_ => RunOnUiThread(() => _connect.Enabled = true));
        }

        // ---------------------------------------------------------------- fields

        private void ShowFields()
        {
            IReadOnlyList<Field> fields = AppState.Fields.Fields;
            Field open = AppState.Fields.Active;
            GnssFix fix = AppState.Guidance.GetSnapshot().Fix;
            bool hasPos = fix != null && fix.HasPosition;

            // Metres from the tractor to the field's edge (0 inside it); NaN without a position or boundary.
            double Away(Field f)
            {
                if (!hasPos || !f.HasBoundary) return double.NaN;
                LocalPlane plane = f.CreatePlane();
                List<GeoPoint> poly = f.BoundaryLocal(plane);
                GeoPoint here = plane.ToLocal(fix.Latitude, fix.Longitude);
                return Geometry.Contains(poly, here) ? 0 : Geometry.DistanceToEdge(poly, here);
            }
            var rows = fields.Select(f => (Field: f, Away: Away(f)))
                .OrderByDescending(x => open != null && x.Field.Id == open.Id)
                .ThenBy(x => double.IsNaN(x.Away) ? double.MaxValue : x.Away)
                .ToList();

            string subtitle = Tr.F("{0} fields", fields.Count) + (hasPos && fields.Count > 1 ? " · " + Tr.T("nearest first") : "");
            var sheet = new Sheet(this, Tr.T("Fields"), subtitle).Wide();
            if (fields.Count > 6) sheet.Search(Tr.T("Search"));
            if (fields.Count == 0) sheet.Empty(Tr.T("No fields yet: press New field, or import a file."));
            foreach (var (f, away) in rows)
            {
                bool isOpen = open != null && f.Id == open.Id;
                var parts = new List<string>
                {
                    f.HasBoundary ? f.AreaHectares.ToString("0.00", Inv) + " ha" : Tr.T("no boundary"),
                    Tr.F("{0} lines", AppState.Lines.LinesFor(f.Id).Count),
                };
                if (!string.IsNullOrEmpty(f.Crop)) parts.Add(f.Crop);
                string right = double.IsNaN(away) ? null : away < 1 ? Tr.T("here")
                    : away < 1000 ? away.ToString("0", Inv) + " m" : (away / 1000).ToString("0.0", Inv) + " km";
                LocalPlane fieldPlane = f.CreatePlane();
                var icon = new ShapeIcon(this, fieldPlane != null ? f.BoundaryLocal(fieldPlane) : null, isOpen ? "#2E7D32" : "#1565C0", Tr.T("no boundary"), fieldPlane);
                sheet.Row(f.Name, string.Join(" · ", parts), () => AppState.OpenField(f), icon, right,
                    isOpen ? Tr.T("OPEN") : null, isOpen, FieldMenu(f));
            }
            sheet.Button(Tr.T("+ New field"), () => NewField(null), Sheet.Kind.Primary, left: true)
                .Button(Tr.T("Import..."), PickImportFile, left: true);
            if (fields.Count > 0) sheet.Button(Tr.T("Export all..."), () => ExportFields(fields, Tr.T("Centriranje fields")), left: true);
            if (open != null) sheet.Button(Tr.T("Close field"), () => AppState.OpenField(null));
            sheet.Button(Tr.T("Done"), null, Sheet.Kind.Quiet).Show();
        }

        /// <summary>The ⋮ menu of a field in the list.</summary>
        private List<(string, Action, bool)> FieldMenu(Field field)
        {
            var menu = new List<(string, Action, bool)>
            {
                (Tr.T("Open"), () => AppState.OpenField(field), false),
                (Tr.T("Rename"), () => AskText(Tr.T("Rename field"), field.Name, name =>
                {
                    AppState.Fields.Rename(field.Id, name);
                    AppState.RefreshField();
                }), false),
            };
            if (field.HasBoundary)
                menu.Add((Tr.T("Edit boundary on the map"), () =>
                {
                    if (AppState.Fields.Active?.Id != field.Id) AppState.OpenField(field);
                    StartEditBoundary();
                }, false));
            menu.Add((Tr.T("Clear worked area"), () => Confirm(Tr.F("Clear the worked area of {0}?", field.Name),
                Tr.T("Use this to start the next job in this field."), Tr.T("Clear"), () =>
                {
                    if (AppState.Fields.Active?.Id != field.Id) AppState.OpenField(field);
                    AppState.ClearCoverage();
                }), false));
            menu.Add((Tr.T("Export to a file..."), () => ExportFields(new[] { field }, field.Name), false));
            menu.Add((Tr.T("Delete"), () => Confirm(Tr.F("Delete {0}?", field.Name),
                Tr.F("Its boundary and its {0} lines are deleted too.", AppState.Lines.LinesFor(field.Id).Count),
                Tr.T("Delete"), () => AppState.DeleteField(field)), true));
            return menu;
        }



        private const int ImportRequest = 2;

        /// <summary>Asks Android where to save (tablet, Downloads, USB stick, Drive...), then writes the GeoJSON.</summary>
        private void ExportFields(IReadOnlyList<Field> fields, string name)
        {
            if (fields.Count == 0)
            {
                Toast_(Tr.T("No fields to export"));
                return;
            }
            void GeoJson()
            {
                string json = FieldExport.ToGeoJson(fields, id => AppState.Lines.LinesFor(id));
                FileSaver.Save(this, FieldExport.FileName(name), "application/geo+json", new System.Text.UTF8Encoding(false).GetBytes(json),
                    Tr.T("Fields saved. Import the file on any tablet to restore them."));
            }
            void Iso()
            {
                byte[] zip = IsoXml.ToZip(fields, id => AppState.Lines.LinesFor(id));
                FileSaver.Save(this, FieldExport.FileName(name + " TASKDATA", ".zip"), "application/zip", zip,
                    Tr.T("ISOXML saved. Unzip it: the TASKDATA folder goes on the USB stick for the terminal."));
            }
            new Sheet(this, Tr.T("Export fields"), Tr.T("Choose the file type"))
                .Option(Tr.T("GeoJSON"), Tr.T("For another tablet with this app, QGIS, geojson.io and most map software"), GeoJson, icon: "🗺")
                .Option(Tr.T("ISOXML (TASKDATA)"), Tr.T("For ISOBUS terminals and farm management software"), Iso, icon: "🚜")
                .Button(Tr.T("Cancel"), null, Sheet.Kind.Quiet)
                .Show();
        }

        /// <summary>Opens Android's file picker for a field outline.</summary>
        private void PickImportFile()
        {
            var intent = new Intent(Intent.ActionOpenDocument);
            intent.AddCategory(Intent.CategoryOpenable);
            intent.SetType("*/*"); // .geojson and .kml often have no proper MIME type
            StartActivityForResult(intent, ImportRequest);
        }

        protected override void OnActivityResult(int requestCode, Result resultCode, Intent data)
        {
            base.OnActivityResult(requestCode, resultCode, data);
            if (FileSaver.HandleResult(this, requestCode, resultCode, data)) return;
            if (requestCode != ImportRequest || resultCode != Result.Ok || data?.Data == null) return;

            byte[] bytes;
            string fileName = Tr.T("Imported field");
            try
            {
                using (var stream = ContentResolver.OpenInputStream(data.Data))
                using (var ms = new System.IO.MemoryStream())
                {
                    stream.CopyTo(ms);
                    bytes = ms.ToArray();
                }
                string last = data.Data.LastPathSegment ?? "";
                int slash = last.LastIndexOfAny(new[] { '/', ':' });
                if (slash >= 0) last = last.Substring(slash + 1);
                int dot = last.LastIndexOf('.');
                if (dot > 0) last = last.Substring(0, dot);
                if (!string.IsNullOrWhiteSpace(last)) fileName = last;
            }
            catch (Exception ex)
            {
                Toast_(Tr.F("Could not read the file: {0}", ex.Message), true);
                return;
            }

            List<ImportedField> imported;
            try { imported = FieldImport.Parse(bytes, fileName); }
            catch (Exception ex) when (ex is FormatException || ex is System.IO.InvalidDataException)
            {
                Toast_(Tr.T(ex.Message), true);
                return;
            }

            Field first = null;
            (double hectares, int lineCount, Field firstField) = AppState.ImportFields(imported);
            first = firstField;
            _ui.PostDelayed(() => _view.ShowWholeField(), 300); // after the next refresh has the new field
            Toast_(Tr.F("Imported fields: {0} ({1:0.00} ha), lines: {2}. '{3}' is open.",
                imported.Count, hectares, lineCount, first.Name), true);
        }

        /// <summary>Asks for a name, creates and opens the field, then runs <paramref name="then"/>.</summary>
        private void NewField(Action then)
        {
            AskText(Tr.T("New field"), AppState.Fields.NextName(), name =>
            {
                Field f = AppState.Fields.Create(name);
                AppState.OpenField(f);
                if (then != null) then();
                else Toast_(Tr.F("Field '{0}' created. Record its boundary or an A-B line.", f.Name), true);
            });
        }

        // ---------------------------------------------------------------- jobs

        private void ShowJobs()
        {
            IReadOnlyList<Job> jobs = AppState.Jobs.Jobs;
            Job current = AppState.Jobs.Current;
            var sheet = new Sheet(this, Tr.T("Jobs"), jobs.Count > 0 ? Tr.F("{0} jobs", jobs.Count) : null).Wide();
            if (jobs.Count > 6) sheet.Search(Tr.T("Search"));
            if (jobs.Count == 0) sheet.Empty(Tr.T("No jobs yet: a job starts with Work: ON in a field"));
            foreach (Job j in jobs)
            {
                bool running = current != null && j.Id == current.Id;
                sheet.Row(JobDialogs.Title(j), JobDialogs.Details(j), () => JobDialogs.Edit(this, j), null,
                    j.Hectares.ToString("0.00", Inv) + " ha", running ? Tr.T("RUNNING") : null, running);
            }
            if (jobs.Count > 0) sheet.Button(Tr.T("Export..."), () => JobDialogs.Export(this, jobs), left: true);
            if (current != null) sheet.Button(Tr.T("End job"), () => AppState.Jobs.EndJob());
            sheet.Button(Tr.T("Done"), null, Sheet.Kind.Quiet).Show();
        }

        // ---------------------------------------------------------------- field markers

        private static readonly MarkerKind[] MarkerKinds = { MarkerKind.Stone, MarkerKind.WetSpot, MarkerKind.Pole, MarkerKind.Drain, MarkerKind.Other };

        /// <summary>Marks the spot where the tractor is: one tap for what it is.</summary>
        private void MarkSpot()
        {
            var sheet = new Sheet(this, Tr.T("Mark this spot as"), Tr.T("Where the tractor is now"));
            string[] icons = { "🪨", "💧", "⚡", "🕳", "📍" };
            for (int i = 0; i < MarkerKinds.Length; i++)
            {
                MarkerKind kind = MarkerKinds[i];
                string name = Tr.T(FieldMarker.KindName(kind));
                sheet.Option(name, null, () =>
                {
                    FieldMarker m = AppState.AddMarker(kind);
                    if (m == null) Toast_(Tr.T("No position yet"));
                    else Toast_(Tr.F("{0} marked. Tap it on the map to add a note or delete it.", name), true);
                }, icon: icons[i]);
            }
            sheet.Button(Tr.T("Cancel"), null, Sheet.Kind.Quiet).Show();
        }

        /// <summary>A marker tapped on the map: change what it is, its note, or delete it.</summary>
        private void EditMarker(FieldMarker m)
        {
            int pad = Dp(20);
            var box = new LinearLayout(this) { Orientation = Orientation.Vertical };
            box.SetPadding(Dp(8), 0, Dp(8), Dp(8));
            var kinds = new Spinner(this);
            var ad = new ArrayAdapter<string>(this, global::Android.Resource.Layout.SimpleSpinnerItem,
                MarkerKinds.Select(k => Tr.T(FieldMarker.KindName(k))).ToList());
            ad.SetDropDownViewResource(global::Android.Resource.Layout.SimpleSpinnerDropDownItem);
            kinds.Adapter = ad;
            kinds.SetSelection(Math.Max(0, Array.IndexOf(MarkerKinds, m.Kind)));
            box.AddView(kinds);
            var note = new EditText(this) { Text = m.Note, Hint = Tr.T("Note (e.g. big stone, keep 2 m away)") };
            note.InputType = global::Android.Text.InputTypes.ClassText | global::Android.Text.InputTypes.TextFlagCapSentences;
            box.AddView(note);
            box.AddView(Ui.Hint(this, Tr.F("Marked {0}", m.CreatedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", Inv))));
            new Sheet(this, Tr.T("Field marker")).Content(box)
                .Button(Tr.T("Delete"), () => AppState.Markers.Delete(m.Id), Sheet.Kind.Danger, left: true)
                .Button(Tr.T("Cancel"), null, Sheet.Kind.Quiet)
                .Button(Tr.T("Save"), () => AppState.Markers.Update(m.Id, MarkerKinds[Math.Max(0, kinds.SelectedItemPosition)], note.Text), Sheet.Kind.Primary)
                .Show();
        }

        /// <summary>Once, just after a job started: what is being done?</summary>
        private void AskWorkType()
        {
            Job job = AppState.Jobs.Current;
            if (job == null || job.Id == _askedJobId) return;
            _askedJobId = job.Id;
            if (!string.IsNullOrEmpty(job.WorkType) || (DateTime.UtcNow - job.StartUtc).TotalSeconds > 30) return;
            JobDialogs.ChooseWorkType(this, job);
        }

        // ---------------------------------------------------------------- boundary

        private void OnBoundaryClicked()
        {
            if (AppState.Guidance.IsRecordingBoundary)
            {
                FinishBoundary();
                return;
            }
            Field field = AppState.Fields.Active;
            if (field == null)
            {
                NewField(OnBoundaryClicked);
                return;
            }
            if (field.HasBoundary)
            {
                Confirm(Tr.F("Replace the boundary of {0}?", field.Name), null, Tr.T("Record new"), ChooseBoundaryMode);
                return;
            }
            ChooseBoundaryMode();
        }

        /// <summary>First: drive the whole edge, or mark only the corners.</summary>
        private void ChooseBoundaryMode()
        {
            _recordTarget = TargetBoundary;
            new Sheet(this, Tr.T("How to record the boundary?"))
                .Option(Tr.T("Drive along the edge"), Tr.T("Drive round the field with the implement up; the path becomes the boundary."),
                    () => ChooseBoundarySide(BoundaryMode.Drive), icon: "🚜")
                .Option(Tr.T("Corners (straight sides)"), Tr.T("Drive to each corner and press Corner; straight lines join them."),
                    () => ChooseBoundarySide(BoundaryMode.Corners), icon: "📐")
                .Option(Tr.T("Draw on the map (tap the corners)"), Tr.T("Tap the corners on the satellite map, without driving."),
                    StartDrawing, icon: "✏️")
                .Button(Tr.T("Cancel"), null, Sheet.Kind.Quiet)
                .Show();
        }

        // ---------------------------------------------------------------- boundary drawn or edited on the map

        /// <summary>A new boundary, tapped corner by corner on the map, starting where the tractor (or another field) is.</summary>
        private void StartDrawing()
        {
            Field field = AppState.Fields.Active;
            if (field == null) return;
            GuidanceSnapshot g = AppState.Guidance.GetSnapshot();
            double lat = double.NaN, lon = double.NaN;
            if (g.Fix != null && g.Fix.HasPosition)
            {
                lat = g.Fix.Latitude;
                lon = g.Fix.Longitude;
            }
            else
            {
                foreach (Field f in AppState.Fields.Fields)
                    if (f.TryGetCentre(out lat, out lon)) break;
            }
            if (double.IsNaN(lat))
            {
                // No position and no other field: start at the simulator's place; move the map to the field by hand.
                lat = 45.8150;
                lon = 15.9819;
                Toast_(Tr.T("No position yet: move the map to the field, then tap its corners"), true);
            }
            StartEditor(new BoundaryEditor(new LocalPlane(lat, lon), drawing: true), field, lat, lon, 400);
        }

        // ---------------------------------------------------------------- headland set by hand

        /// <summary>The open field's headland: the same width all round, a width per side, or the line edited on the map.</summary>
        private void ShowHeadland()
        {
            Field field = AppState.Fields.Active;
            if (field == null || !field.HasBoundary)
            {
                Toast_(Tr.T("Record the field boundary first"));
                return;
            }
            double width = AppState.Settings.HeadlandWidthMeters;
            string now = field.HasCustomHeadland ? Tr.T("Now: a headland line set for this field.")
                : width > 0 ? string.Format(Inv, Tr.T("Now: {0:0.0} m all round (Settings, or the implement)."), width)
                : Tr.T("Now: no headland (the width in Settings is 0).");
            var sheet = new Sheet(this, Tr.F("Headland of {0}", field.Name), now)
                .Option(Tr.T("Width per side"), Tr.T("A different width on each side, e.g. wide where you turn, narrow along the long sides."),
                    () => HeadlandPerSide(field), icon: "↔")
                .Option(Tr.T("Edit the headland line on the map"), Tr.T("Drag its corners where the headland should end."),
                    () => StartEditHeadland(field), icon: "✏️");
            if (field.HasCustomHeadland)
                sheet.Option(string.Format(Inv, Tr.T("Back to the same width all round ({0:0.0} m)"), width), null, () =>
                {
                    AppState.Fields.SetHeadland(field.Id, null);
                    AppState.RefreshField();
                }, icon: "↺");
            sheet.Button(Tr.T("Cancel"), null, Sheet.Kind.Quiet).Show();
        }

        /// <summary>A width for each side of the field (sides found from the boundary's corners).</summary>
        private void HeadlandPerSide(Field field)
        {
            LocalPlane plane = field.CreatePlane();
            List<GeoPoint> corners = HeadlandBuilder.Simplify(field.BoundaryLocal(plane));
            List<FieldSide> sides = HeadlandBuilder.Sides(corners);
            double width = AppState.Settings.HeadlandWidthMeters;
            double fallback = width > 0 ? width : 2 * Math.Max(1, AppState.Settings.WorkingWidthMeters);

            var box = new LinearLayout(this) { Orientation = Orientation.Vertical };
            box.SetPadding(Dp(8), 0, Dp(8), Dp(8));
            var inputs = new List<EditText>();
            foreach (FieldSide side in sides)
            {
                var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
                row.SetGravity(GravityFlags.CenterVertical);
                TextView label = Ui.Text(this, 17, false, "#212121");
                label.Text = Tr.F("{0}, {1:0} m", Tr.T(side.Compass + " side"), side.LengthMeters); // "North side" ... are whole entries in Tr
                row.AddView(label, Ui.Weight(1));
                var input = new EditText(this) { Text = fallback.ToString("0.#", Inv), Gravity = GravityFlags.Right };
                input.InputType = global::Android.Text.InputTypes.ClassNumber | global::Android.Text.InputTypes.NumberFlagDecimal;
                input.SetSingleLine(true);
                row.AddView(input, new LinearLayout.LayoutParams(Dp(110), ViewGroup.LayoutParams.WrapContent));
                TextView m = Ui.Text(this, 17, false, "#607D8B");
                m.Text = " m";
                row.AddView(m);
                box.AddView(row);
                inputs.Add(input);
            }
            box.AddView(Ui.Hint(this, Tr.T("0 = no headland on that side. Directions: the way the side faces, out of the field.")));

            new Sheet(this, Tr.F("Headland of {0}", field.Name), Tr.T("Width of the headland on each side")).Content(box)
                .Button(Tr.T("Cancel"), null, Sheet.Kind.Quiet)
                .Button(Tr.T("Save"), () =>
                {
                    double[] widths = inputs.Select(i => AppSettings.ParseMeters(i.Text, fallback)).ToArray();
                    List<GeoPoint> line = HeadlandBuilder.Build(corners, sides, widths);
                    if (BoundaryEditor.CrossesItself(line) || line.Any(p => !Geometry.Contains(field.BoundaryLocal(plane), p)))
                    {
                        Toast_(Tr.T("These widths do not fit the field: make them smaller"), true);
                        return;
                    }
                    AppState.Fields.SetHeadland(field.Id, line.Select(p =>
                    {
                        plane.ToWgs84(p, out double lat, out double lon);
                        return new TrackPoint(lat, lon);
                    }).ToList());
                    AppState.RefreshField();
                    Toast_(Tr.T("Headland saved"));
                }, Sheet.Kind.Primary)
                .Show();
        }

        /// <summary>After a new boundary: a headland line set by hand that no longer fits inside is dropped.</summary>
        private void DropHeadlandOutside(Field field)
        {
            Field f = AppState.Fields.Fields.FirstOrDefault(x => x.Id == field.Id);
            if (f == null || !f.HasCustomHeadland || !f.HasBoundary) return;
            LocalPlane plane = f.CreatePlane();
            List<GeoPoint> outer = f.BoundaryLocal(plane);
            if (f.Headland.All(p => Geometry.Contains(outer, plane.ToLocal(p.Latitude, p.Longitude)))) return;
            AppState.Fields.SetHeadland(f.Id, null);
            Toast_(Tr.T("The headland line set by hand did not fit the new boundary: back to the same width all round"), true);
        }

        /// <summary>The headland line (the one set before, or the one from the width) in the map editor.</summary>
        private void StartEditHeadland(Field field)
        {
            LocalPlane plane = field.CreatePlane();
            List<GeoPoint> line;
            if (field.HasCustomHeadland) line = field.Headland.Select(p => plane.ToLocal(p.Latitude, p.Longitude)).ToList();
            else
            {
                double width = AppState.Settings.HeadlandWidthMeters;
                if (width <= 0) width = 2 * Math.Max(1, AppState.Settings.WorkingWidthMeters);
                line = HeadlandBuilder.Simplify(FieldShape.Grow(HeadlandBuilder.Simplify(field.BoundaryLocal(plane)), -width));
            }
            List<TrackPoint> wgs = line.Select(p =>
            {
                plane.ToWgs84(p, out double lat, out double lon);
                return new TrackPoint(lat, lon);
            }).ToList();
            if (wgs.Count < 3) return;
            BoundaryEditor ed = BoundaryEditor.ForBoundary(wgs);
            field.TryGetCentre(out double cLat, out double cLon);
            double size = Math.Max(60, Math.Sqrt(Math.Max(1, field.AreaHectares * 10000)) * 1.6);
            StartEditor(ed, field, cLat, cLon, size, TargetHeadland);
        }

        // ---------------------------------------------------------------- obstacles (inner boundaries)

        /// <summary>The open field's obstacles: edit or delete each, add one by drawing or driving round it.</summary>
        private void ShowObstacles()
        {
            Field field = AppState.Fields.Active;
            if (field == null || !field.HasBoundary)
            {
                Toast_(Tr.T("Record the field boundary first"));
                return;
            }
            LocalPlane plane = field.CreatePlane();
            List<List<GeoPoint>> holes = field.HolesLocal(plane);
            var sheet = new Sheet(this, Tr.F("Obstacles in {0}", field.Name),
                Tr.T("Ponds, trees, poles: they are left out of the area and get their own headland")).Wide();
            if (holes.Count == 0) sheet.Empty(Tr.T("No obstacles yet."));
            for (int i = 0; i < holes.Count; i++)
            {
                int index = i;
                var icon = new ShapeIcon(this, holes[i], "#4527A0", "", plane);
                var menu = new List<(string, Action, bool)>
                {
                    (Tr.T("Edit on the map"), () => StartEditHole(index), false),
                    (Tr.T("Delete"), () => Confirm(Tr.F("Delete obstacle {0}?", index + 1), null, Tr.T("Delete"), () =>
                    {
                        List<List<TrackPoint>> list = (field.Holes ?? new List<List<TrackPoint>>()).ToList();
                        if (index < list.Count) list.RemoveAt(index);
                        AppState.Fields.SetHoles(field.Id, list);
                        AppState.RefreshField();
                    }), true),
                };
                sheet.Row(Tr.F("Obstacle {0}", i + 1), string.Format(Inv, "{0:0} m²", Geometry.Area(holes[i])), () => StartEditHole(index), icon, null, null, false, menu);
            }
            sheet.Button(Tr.T("+ Draw on the map"), StartDrawingHole, Sheet.Kind.Primary, left: true)
                .Button(Tr.T("+ Drive round it"), () =>
                {
                    _recordTarget = TargetNewHole;
                    new Sheet(this, Tr.T("How to record the obstacle?"))
                        .Option(Tr.T("Drive along the edge"), Tr.T("Drive round the obstacle; the path becomes its edge."),
                            () => ChooseBoundarySide(BoundaryMode.Drive), icon: "🚜")
                        .Option(Tr.T("Corners (straight sides)"), Tr.T("Drive to each corner and press Corner; straight lines join them."),
                            () => ChooseBoundarySide(BoundaryMode.Corners), icon: "📐")
                        .Button(Tr.T("Cancel"), null, Sheet.Kind.Quiet)
                        .Show();
                }, left: true)
                .Button(Tr.T("Done"), null, Sheet.Kind.Quiet)
                .Show();
        }

        private void StartDrawingHole()
        {
            Field field = AppState.Fields.Active;
            if (field == null || !field.HasBoundary || !field.TryGetCentre(out double lat, out double lon)) return;
            double size = Math.Max(60, Math.Sqrt(Math.Max(1, field.AreaHectares * 10000)) * 1.4);
            StartEditor(new BoundaryEditor(new LocalPlane(lat, lon), drawing: true), field, lat, lon, size, TargetNewHole);
            Toast_(Tr.T("Tap the corners of the obstacle on the map"), true);
        }

        private void StartEditHole(int index)
        {
            Field field = AppState.Fields.Active;
            if (field?.Holes == null || index >= field.Holes.Count || field.Holes[index].Count < 3) return;
            BoundaryEditor ed = BoundaryEditor.ForBoundary(field.Holes[index]);
            ed.Plane.ToWgs84(ed.Corners[0], out double lat, out double lon);
            double size = Math.Max(40, Math.Sqrt(Math.Max(1, ed.AreaSquareMeters)) * 3);
            StartEditor(ed, field, lat, lon, size, index);
        }

        /// <summary>Adds an obstacle to a field, or replaces obstacle <paramref name="index"/>; null, or why not.</summary>
        private string SaveHole(Field field, List<TrackPoint> hole, int index)
        {
            LocalPlane plane = field.CreatePlane();
            string problem = FieldShape.CheckHole(field.BoundaryLocal(plane), hole.Select(p => plane.ToLocal(p.Latitude, p.Longitude)).ToList());
            if (problem != null) return problem;
            List<List<TrackPoint>> list = (field.Holes ?? new List<List<TrackPoint>>()).ToList();
            if (index >= 0 && index < list.Count) list[index] = hole;
            else list.Add(hole);
            AppState.Fields.SetHoles(field.Id, list);
            AppState.RefreshField();
            return null;
        }

        private void StartEditBoundary()
        {
            Field field = AppState.Fields.Active;
            if (field == null || !field.HasBoundary) return;
            BoundaryEditor ed = BoundaryEditor.ForBoundary(field.Boundary);
            field.TryGetCentre(out double lat, out double lon);
            // Wide enough to see the whole field.
            double size = Math.Max(60, Math.Sqrt(Math.Max(1, ed.AreaSquareMeters)) * 1.8);
            StartEditor(ed, field, lat, lon, size);
        }

        private void StartEditor(BoundaryEditor ed, Field field, double lat, double lon, double meters, int target = TargetBoundary)
        {
            if (AppState.Guidance.IsRecordingBoundary) AppState.Guidance.CancelBoundary();
            _editor = ed;
            _editFieldId = field.Id;
            _editTarget = target;
            // A headland line or an obstacle stays inside the field: corners stick to its edge.
            if (target != TargetBoundary && field.HasBoundary)
                ed.Limit = field.Boundary.Select(p => ed.Plane.ToLocal(p.Latitude, p.Longitude)).ToList();
            _view.Editor = ed;
            _view.LookAt(lat, lon, meters);
            ShowPanel(PanelTab.Field);
            RenderEditor();
        }

        private void SaveEditor()
        {
            BoundaryEditor ed = _editor;
            if (ed == null) return;
            if (_editTarget == TargetHeadland)
            {
                Field hf = AppState.Fields.Fields.FirstOrDefault(f => f.Id == _editFieldId);
                List<TrackPoint> line = ed.Finish(out string herr, 10);
                if (line == null) { Toast_(Tr.T(herr), true); return; }
                if (hf == null) { StopEditor(); return; }
                LocalPlane hp = hf.CreatePlane();
                if (line.Any(p => !Geometry.Contains(hf.BoundaryLocal(hp), hp.ToLocal(p.Latitude, p.Longitude))))
                {
                    Toast_(Tr.T("The headland line must be inside the field boundary"), true);
                    return;
                }
                StopEditor();
                AppState.Fields.SetHeadland(hf.Id, line);
                AppState.RefreshField();
                Toast_(Tr.T("Headland saved"));
                return;
            }
            bool hole = _editTarget != TargetBoundary;
            List<TrackPoint> boundary = ed.Finish(out string error, hole ? 4 : 100);
            if (boundary == null)
            {
                Toast_(Tr.T(error), true);
                return;
            }
            Field field = AppState.Fields.Fields.FirstOrDefault(f => f.Id == _editFieldId);
            if (field == null)
            {
                StopEditor();
                Toast_(Tr.T("The field was deleted while editing"), true);
                return;
            }
            if (hole)
            {
                string problem = SaveHole(field, boundary, _editTarget);
                if (problem != null)
                {
                    Toast_(Tr.T(problem), true); // keep editing: move the corners inside the field
                    return;
                }
                StopEditor();
                Toast_(string.Format(Inv, Tr.T("Obstacle saved: {0:0} m². The field is now {1:0.00} ha."), ed.AreaSquareMeters, field.AreaHectares), true);
                return;
            }
            StopEditor();
            AppState.Fields.SetBoundary(field.Id, boundary);
            DropHeadlandOutside(field);
            AppState.RefreshField();
            Toast_(string.Format(Inv, Tr.T("Boundary of {0} saved: {1:0.00} ha"), field.Name, ed.AreaSquareMeters / 10000), true);
        }

        private void CancelEditor()
        {
            if (_editor == null) return;
            if (!_editor.Changed) StopEditor();
            else Confirm(Tr.T("Discard the changes to the boundary?"), null, Tr.T("Discard"), StopEditor);
        }

        private void StopEditor()
        {
            _editor = null;
            _editFieldId = null;
            _editTarget = TargetBoundary;
            _view.Editor = null;
            RenderEditor();
        }

        /// <summary>Buttons and the info line while a boundary is drawn or edited.</summary>
        private void RenderEditor()
        {
            BoundaryEditor ed = _editor;
            bool on = ed != null;
            _editRow.Visibility = on ? ViewStates.Visible : ViewStates.Gone;
            if (!on) return;
            bool hole = _editTarget != TargetBoundary;
            _editSave.Text = _editTarget == TargetHeadland ? Tr.T("Save headland") : hole ? Tr.T("Save obstacle") : ed.Drawing ? Tr.T("Finish boundary") : Tr.T("Save boundary");
            _editUndo.Enabled = ed.CanUndo;
            double ha = ed.AreaSquareMeters / 10000;
            string text = _editTarget == TargetHeadland
                ? Tr.T("Headland line: drag a corner to where the headland should end, tap + to add one, hold a corner to delete it.")
                : hole
                ? string.Format(Inv, Tr.T("Obstacle: {0} corners, {1:0} m². Tap the corners; drag one to move it, hold to delete."), ed.Count, ed.AreaSquareMeters)
                : ed.Drawing
                ? (ed.Count == 0 ? Tr.T("Tap the first corner of the field on the map.")
                    : string.Format(Inv, Tr.T("Drawing the boundary: {0} corners, {1:0.00} ha. Tap the next corner, or Finish."), ed.Count, ha))
                : string.Format(Inv, Tr.T("Editing: {0:0.00} ha. Drag a corner, tap + to add one, hold a corner to delete it."), ha);
            if (ed.CrossesItself()) text += "\n" + Tr.T("The edges cross: move a corner.");
            _recordInfo.Text = text;
        }

        private void ChooseBoundarySide(BoundaryMode mode)
        {
            double half = AppState.Settings.WorkingWidthMeters / 2;
            void Start(BoundarySide side)
            {
                if (!AppState.Guidance.StartBoundary(side, mode))
                {
                    Toast_(Tr.T("No position yet"));
                    return;
                }
                Toast_(mode == BoundaryMode.Corners
                    ? Tr.T("Drive to the first corner and press Corner. After the last corner press Finish.")
                    : _recordTarget == TargetNewHole ? Tr.T("Drive round the obstacle, then press Finish near where you started")
                    : Tr.T("Drive round the field with the implement up, then press Finish near where you started"), true);
            }
            new Sheet(this, Tr.T("What follows the field edge?"), Tr.T("The implement offsets from its settings are included."))
                .Option(Tr.T("Antenna path"), Tr.T("The middle of the implement drives on the edge."), () => Start(BoundarySide.Antenna))
                .Option(string.Format(Inv, Tr.T("Left end of implement ({0:0.0} m left)"), half), Tr.T("The left end of the implement drives on the edge."),
                    () => Start(BoundarySide.LeftOfImplement))
                .Option(string.Format(Inv, Tr.T("Right end of implement ({0:0.0} m right)"), half), Tr.T("The right end of the implement drives on the edge."),
                    () => Start(BoundarySide.RightOfImplement))
                .Button(Tr.T("Cancel"), null, Sheet.Kind.Quiet)
                .Show();
        }

        private void OnCornerClicked()
        {
            int n = AppState.Guidance.AddCorner();
            if (n < 0) Toast_(Tr.T("Not added: no position, or the same spot as the last corner"));
            else Toast_(Tr.F("Corner {0}", n));
        }

        private void FinishBoundary()
        {
            Field field = AppState.Fields.Active;
            List<TrackPoint> boundary = AppState.Guidance.FinishBoundary(AppState.Settings.WorkingWidthMeters / 2, out double area, out string error);
            if (boundary == null)
            {
                Toast_(Tr.T(error), true);
                return;
            }
            if (field == null)
            {
                Toast_(Tr.T("The field was closed while recording"), true);
                return;
            }
            if (_recordTarget == TargetNewHole)
            {
                _recordTarget = TargetBoundary;
                string problem = SaveHole(field, boundary, TargetNewHole);
                if (problem != null) Toast_(Tr.T(problem), true);
                else Toast_(string.Format(Inv, Tr.T("Obstacle saved: {0:0} m². The field is now {1:0.00} ha."), area,
                    AppState.Fields.Active?.AreaHectares ?? 0), true);
                return;
            }
            AppState.Fields.SetBoundary(field.Id, boundary);
            DropHeadlandOutside(field);
            AppState.RefreshField();
            Toast_(string.Format(Inv, Tr.T("Boundary of {0} saved: {1:0.00} ha"), field.Name, area / 10000), true);
        }

        // ---------------------------------------------------------------- lines

        private void OnAClicked()
        {
            if (!AppState.Guidance.SetA(_kind))
            {
                Toast_(Tr.T("No position yet"));
                return;
            }
            if (AppState.Guidance.Contour) SetContour(false); // a line replaces contour guidance
            Toast_(_kind == LineKind.Curve ? Tr.T("A set. Drive along the edge, then press B")
                : _kind == LineKind.Pivot ? Tr.T("A set. Drive along the pivot's wheel track for at least 30 m, then press B")
                : _kind == LineKind.Path ? Tr.T("A set. Drive the route, turns and all, then press B")
                : Tr.T("A set. Drive straight along the edge, then press B"), true);
        }

        private void OnBClicked()
        {
            string fieldId = AppState.Fields.Active?.Id;
            AbLine line = AppState.Guidance.SetB(AppState.Lines.NextName(fieldId), out string error);
            if (line == null)
            {
                Toast_(Tr.T(error), true);
                return;
            }
            line.FieldId = fieldId;
            AppState.Lines.Add(line, makeActive: true);
            AppState.UseLine(line);
            Toast_(string.Format(Inv, Tr.T("Saved {0} ({1:0} m). Rename it under Lines."), line.Name, line.LengthMeters), true);
        }

        private void SetKind(LineKind kind)
        {
            _kind = kind;
            _straight.Alpha = kind == LineKind.Straight ? 1f : 0.45f;
            _curve.Alpha = kind == LineKind.Curve ? 1f : 0.45f;
            _pivot.Alpha = kind == LineKind.Pivot ? 1f : 0.45f;
            _path.Alpha = kind == LineKind.Path ? 1f : 0.45f;
        }

        /// <summary>"curve", "pivot 150 m"... for line lists.</summary>
        public static string KindName(AbLine l)
        {
            switch (l.Kind)
            {
                case LineKind.Curve: return Tr.T("curve");
                case LineKind.Boundary: return Tr.T("along the boundary");
                case LineKind.Pivot: return Tr.F("pivot, radius {0:0} m", l.PivotRadius);
                case LineKind.Path: return Tr.T("recorded path");
                default: return Tr.T("straight");
            }
        }

        /// <summary>A line that runs round the open field just inside its boundary.</summary>
        private void MakeBoundaryLine()
        {
            Field field = AppState.Fields.Active;
            if (field == null || !field.HasBoundary)
            {
                Toast_(Tr.T("Open a field with a boundary first"));
                return;
            }
            double width = AppState.Settings.WorkingWidthMeters;
            void Use(AbLine line, string message)
            {
                if (line == null) return;
                if (AppState.Guidance.Contour) SetContour(false);
                AppState.Lines.Add(line, makeActive: true);
                AppState.UseLine(line);
                Toast_(message, true);
            }
            var sheet = new Sheet(this, Tr.T("Line along the boundary"), Tr.T("Half a pass inside the field edge, without driving it"));
            List<FieldSide> sides = FieldLines.Sides(field);
            if (sides.Count > 0) sheet.Heading(Tr.T("Along one side: passes run parallel to it"));
            for (int i = 0; i < sides.Count; i++)
            {
                int index = i;
                string sideName = Tr.F("{0}, {1:0} m", Tr.T(sides[i].Compass + " side"), sides[i].LengthMeters);
                sheet.Option(sideName, null, () =>
                {
                    AbLine line = FieldLines.AlongSide(field, index, width, AppState.Lines.NextName(field.Id));
                    if (line != null)
                        Use(line, string.Format(Inv, Tr.T("{0}: along the {1}, {2:0} m. The passes run parallel to that edge."),
                            line.Name, Tr.T(sides[index].Compass + " side").ToLowerInvariant(), line.LengthMeters));
                }, icon: "📏");
            }
            sheet.Heading(Tr.T("Round the whole field"))
                .Option(Tr.T("Round and round"), Tr.T("A loop just inside the edge; the passes go round inwards"), () =>
                {
                    AbLine line = FieldLines.AlongBoundary(field, width, AppState.Lines.NextName(field.Id));
                    if (line != null)
                        Use(line, string.Format(Inv, Tr.T("{0}: round the field, {1:0} m. Passes go inwards round by round."), line.Name, line.LengthMeters));
                }, icon: "⭕")
                .Button(Tr.T("Cancel"), null, Sheet.Kind.Quiet)
                .Show();
        }

        /// <summary>Contour guidance on or off. On, the line in use is put away: guidance follows the last pass driven.</summary>
        private void SetContour(bool on)
        {
            if (on && AppState.Guidance.ActiveLine != null) AppState.UseLine(null);
            AppState.Guidance.Contour = on;
            if (on) Toast_(Tr.T("Contour: drive the first pass with Work on. After you turn round, guidance follows it one width over."), true);
        }

        /// <summary>Tramlines of a line: every N passes (or from the sprayer width) and which pass has the first one.</summary>
        private void EditTramlines(AbLine line)
        {
            double pass = AppState.Settings.WorkingWidthMeters;
            var box = new LinearLayout(this) { Orientation = Orientation.Vertical };
            box.SetPadding(Dp(8), 0, Dp(8), Dp(8));
            var num = global::Android.Text.InputTypes.ClassNumber | global::Android.Text.InputTypes.NumberFlagDecimal;
            EditText sprayer = Ui.Field(this, box, Tr.T("Sprayer width (m)"), num);
            EditText every = Ui.Field(this, box, Tr.T("A tramline every ... passes"), global::Android.Text.InputTypes.ClassNumber);
            EditText first = Ui.Field(this, box, Tr.T("Pass of the first tramline (0 = the line itself)"), global::Android.Text.InputTypes.ClassNumber | global::Android.Text.InputTypes.NumberFlagSigned);
            TextView hint = Ui.Hint(this, "");
            box.AddView(hint);
            int startEvery = line.TramEvery > 0 ? line.TramEvery : 0;
            if (startEvery > 0)
            {
                every.Text = startEvery.ToString(Inv);
                sprayer.Text = (startEvery * pass).ToString("0.##", Inv);
                first.Text = line.TramFirst.ToString(Inv);
            }
            bool filling = false;
            sprayer.TextChanged += (s2, e2) =>
            {
                if (filling) return;
                int n = Tramlines.EveryFor(AppSettings.ParseMeters(sprayer.Text, 0), pass);
                filling = true;
                every.Text = n > 0 ? n.ToString(Inv) : "";
                if (n > 0) first.Text = Tramlines.FirstFromEdge(n).ToString(Inv);
                filling = false;
                hint.Text = n > 0 ? Tr.F("Passes are {0:0.##} m apart: a tramline every {1} passes.", pass, n)
                    : Tr.F("The sprayer width is not a whole number of passes ({0:0.##} m apart).", pass);
            };
            hint.Text = Tr.F("Passes are {0:0.##} m apart. With the line along the field edge, the first tramline is half a sprayer width in.", pass);

            var sheet = new Sheet(this, Tr.F("Tramlines of {0}", line.Name), Tr.T("For the sprayer: the drill leaves its wheel tracks every few passes")).Content(box);
            if (line.TramEvery > 0)
                sheet.Button(Tr.T("No tramlines"), () =>
                {
                    AppState.Lines.SetTramlines(line.Id, 0, 0);
                    RefreshLine(line);
                }, left: true);
            sheet.Button(Tr.T("Cancel"), null, Sheet.Kind.Quiet)
                .Button(Tr.T("Save"), () =>
                {
                    if (!int.TryParse((every.Text ?? "").Trim(), NumberStyles.Integer, Inv, out int n) || n < 2)
                    {
                        Toast_(Tr.T("A tramline needs at least every 2nd pass"), true);
                        return;
                    }
                    int.TryParse((first.Text ?? "").Trim(), NumberStyles.Integer, Inv, out int f);
                    AppState.Lines.SetTramlines(line.Id, n, f);
                    RefreshLine(line);
                    Toast_(Tr.F("Tramlines: every {0}th pass, the first at pass {1}", n, f));
                }, Sheet.Kind.Primary)
                .Show();
        }

        /// <summary>After a change to a saved line: the one in use is reloaded.</summary>
        private void RefreshLine(AbLine line)
        {
            if (AppState.Guidance.ActiveLine?.Id == line.Id) AppState.UseLine(AppState.Lines.Lines.FirstOrDefault(x => x.Id == line.Id));
        }

        private void ShowLines()
        {
            Field field = AppState.Fields.Active;
            IReadOnlyList<AbLine> lines = AppState.Lines.LinesFor(field?.Id);
            AbLine active = AppState.Guidance.ActiveLine;
            string title = field == null ? Tr.T("Lines without a field") : Tr.F("Lines in {0}", field.Name);
            if (lines.Count == 0)
            {
                Toast_(field == null ? Tr.T("No lines without a field yet: press A, drive, press B")
                    : Tr.F("No lines in {0} yet: press A, drive, press B", field.Name), true);
                return;
            }
            var sheet = new Sheet(this, title, Tr.T("Tap a line to drive on it")).Wide();
            if (lines.Count > 6) sheet.Search(Tr.T("Search"));
            foreach (AbLine l in lines)
            {
                bool inUse = active != null && l.Id == active.Id;
                string details = string.Format(Inv, "{0} · {1:0} m", KindName(l), l.LengthMeters)
                    + (l.Kind == LineKind.Straight ? string.Format(Inv, " · {0:0}°", l.HeadingDegrees) : "")
                    + (l.TramEvery > 0 ? " · " + Tr.F("tramlines every {0}", l.TramEvery) : "");
                var menu = new List<(string, Action, bool)>
                {
                    (Tr.T("Use this line"), () => AppState.UseLine(l), false),
                    (l.TramEvery > 0 ? Tr.F("Tramlines: every {0}th pass", l.TramEvery) : Tr.T("Tramlines..."), () => EditTramlines(l), false),
                    (Tr.T("Rename"), () => AskText(Tr.T("Rename line"), l.Name, name =>
                    {
                        AppState.Lines.Rename(l.Id, name);
                        if (AppState.Guidance.ActiveLine?.Id == l.Id) AppState.UseLine(AppState.Lines.Active);
                    }), false),
                    (Tr.T("Delete"), () => Confirm(Tr.F("Delete {0}?", l.Name), null, Tr.T("Delete"), () =>
                    {
                        bool wasActive = AppState.Guidance.ActiveLine?.Id == l.Id;
                        AppState.Lines.Delete(l.Id);
                        if (wasActive) AppState.UseLine(null);
                    }), true),
                };
                sheet.Row(l.Name, details, () => AppState.UseLine(l), null, null, inUse ? Tr.T("IN USE") : null, inUse, menu);
            }
            if (active != null) sheet.Button(Tr.T("No line"), () => AppState.UseLine(null), left: true);
            sheet.Button(Tr.T("Done"), null, Sheet.Kind.Quiet).Show();
        }



        // ---------------------------------------------------------------- dialogs

        private void AskText(string title, string initial, Action<string> ok) => Sheet.AskText(this, title, initial, ok);

        /// <summary>A yes/no question; Delete, Clear and Discard show in red.</summary>
        private void Confirm(string title, string message, string yes, Action action)
            => Sheet.Confirm(this, title, message, yes, action, yes == Tr.T("Delete") || yes == Tr.T("Clear") || yes == Tr.T("Discard"));

        // ---------------------------------------------------------------- refresh, 10 Hz

        private void Refresh()
        {
            if (!_refreshing) return;
            try { Render(); }
            finally { _ui.PostDelayed(Refresh, 100); }
        }

        /// <summary>"Worked 4.32 ha / Left 8.08 ha (35 %) / Overlap 0.12 ha"; without a boundary only worked and overlap.</summary>
        public static string FormatStats(GuidanceSnapshot g)
        {
            double worked = g.WorkedSquareMeters / 10000.0, overlap = g.OverlapSquareMeters / 10000.0;
            if (!double.IsNaN(g.FieldSquareMeters) && g.FieldSquareMeters > 0)
            {
                double field = g.FieldSquareMeters / 10000.0;
                double inside = double.IsNaN(g.WorkedInsideSquareMeters) ? 0 : g.WorkedInsideSquareMeters / 10000.0;
                double left = Math.Max(0, field - inside);
                return string.Format(Inv, Tr.T("Worked {0:0.00} ha\nLeft {1:0.00} ha  ({2:0} % done)\nOverlap {3:0.00} ha"),
                    inside, left, Math.Min(100, inside / field * 100), overlap);
            }
            return string.Format(Inv, Tr.T("Worked {0:0.00} ha\nOverlap {1:0.00} ha"), worked, overlap);
        }

        /// <summary>"◀ 12 cm" = right of the line, steer left; "12 cm ▶" = steer right.</summary>
        public static string FormatOffset(double meters)
        {
            double cm = meters * 100.0;
            double abs = Math.Abs(cm);
            if (abs < 2) return Tr.T("▲ on line");
            string amount = abs < 100 ? abs.ToString("0", Inv) + " cm" : (abs / 100).ToString("0.00", Inv) + " m";
            return cm > 0 ? "◀ " + amount : amount + " ▶";
        }

        private void Render()
        {
            AppState.Tick();
            if (_builtPalette != Palette.Version)
            {
                Recreate(); // automatic colours switched between day and night
                return;
            }
            if (AppState.LastAlertUtc != _shownAlertUtc && AppState.LastAlert != null)
            {
                // The sound plays from AppState (also in the background); here the matching text.
                _shownAlertUtc = AppState.LastAlertUtc;
                if ((DateTime.UtcNow - _shownAlertUtc).TotalSeconds < 5) Toast_(AppState.LastAlert);
            }
            AskWorkType();
            LinkSnapshot link = AppState.Link?.GetSnapshot();
            GuidanceSnapshot g = AppState.Guidance.GetSnapshot();
            AppSettings settings = AppState.Settings;
            AppState.Map.UrlTemplate = string.IsNullOrWhiteSpace(settings.MapUrl) ? MapTiles.DefaultUrl : settings.MapUrl;
            _view.Map = settings.ShowMap ? AppState.Map : null;
            _view.MapAttribution = settings.MapAttribution;
            _view.MapMaxZoom = settings.MapMaxZoomLevel;
            RenderSimulator();
            RenderPlanter();

            // Compass and tilt button follow the map.
            _compass.Show(_view.ShownRotation, _view.NorthUp);
            _tiltButton.Text = _view.Tilt < 1 ? "3D" : _view.Tilt < GuidanceView.TiltSteps[GuidanceView.TiltSteps.Length - 1] - 1 ? "3D+" : "2D";

            // Tr.T("Follow") stands out while the map was moved by hand.
            bool following = _view.Following;
            // Follow is only needed after the map was moved by hand: then it shows, in orange.
            _followButton.Visibility = following ? ViewStates.Gone : ViewStates.Visible;
            _followButton.SetBackgroundColor(Color.ParseColor("#FB8C00"));
            _followButton.SetTextColor(Color.White);

            bool coverageOn = AppState.Settings.RecordCoverage;
            _view.ShowCoverage = coverageOn && AppState.Settings.ShowCoverage;
            _view.Markers = AppState.Markers.For(g.ActiveField?.Id);
            _view.Picture = VehicleDrawer.Parse(AppState.Settings.VehiclePicture);
            _view.ToolWidth = AppState.Settings.ToolWidthMeters;
            _view.ToolBehind = AppSettings.ParseSigned(AppState.Settings.ToolBehind, 0);
            _view.ToolRight = AppSettings.ParseSigned(AppState.Settings.ToolRight, 0);
            _view.Show(g);
            RenderLegend(g);

            _implementButton.Text = ImplementDialogs.Short(AppState.Implements.Active) + "  ▾";
            _work.Visibility = coverageOn ? ViewStates.Visible : ViewStates.Gone;
            _stats.Visibility = coverageOn ? ViewStates.Visible : ViewStates.Gone;
            _workLabel.Visibility = ViewStates.Visible; // the implement button below it is always there
            string workText = g.Working ? Tr.T("Work: ON") : g.WorkPausedInHeadland ? Tr.T("Work: headland") : Tr.T("Work: OFF");
            string workSub = !(settings.WorkFollowsPlanter && settings.PlanterEnabled) ? ""
                : AppState.AutoWork.Paused ? Tr.T("by hand until the planter is raised")
                : AppState.Planter.Fresh(DateTime.UtcNow) ? Tr.T("AUTO · from the planter") : Tr.T("AUTO · no planter signal");
            string workKey = workText + "|" + workSub;
            if (_workKey != workKey)
            {
                _workKey = workKey;
                if (workSub.Length == 0) _work.Text = workText;
                else
                {
                    // The second line smaller, under the big "Work: ON".
                    var text = new global::Android.Text.SpannableString(workText + "\n" + workSub);
                    text.SetSpan(new global::Android.Text.Style.RelativeSizeSpan(0.6f), workText.Length + 1, text.Length(), global::Android.Text.SpanTypes.ExclusiveExclusive);
                    _work.TextFormatted = text;
                }
            }
            _work.SetBackgroundColor(Color.ParseColor(g.Working ? "#2E7D32" : "#9E9E9E"));
            _work.SetTextColor(Color.White);
            _stats.Text = g.WorkedSquareMeters > 0 || !double.IsNaN(g.FieldSquareMeters) ? FormatStats(g) : "";
            // Time to finish the rest of the field, at this job's pace (or from speed and width at first).
            if (!double.IsNaN(g.FieldSquareMeters) && g.FieldSquareMeters > 0 && g.WorkedSquareMeters > 0)
            {
                double leftHa = Math.Max(0, g.FieldSquareMeters - (double.IsNaN(g.WorkedInsideSquareMeters) ? 0 : g.WorkedInsideSquareMeters)) / 10000.0;
                double hours = WorkEstimate.HoursLeft(leftHa, AppState.Jobs.Current, g.Fix?.SpeedKmh ?? double.NaN, AppState.Settings.WorkingWidthMeters);
                if (!double.IsNaN(hours)) _stats.Text += "\n" + Tr.F("About {0} to finish", WorkEstimate.Format(hours));
            }

            _connect.Text = AppState.IsConnected ? Tr.T("Disconnect") : Tr.T("Connect");
            RenderSteer();

            // Fix badge and info line.
            SessionStats st = link?.Session;
            GnssFix fix = st?.Latest;
            bool fresh = link != null && link.State == LinkState.Connected && fix != null && st.SecondsSinceFix >= 0 && st.SecondsSinceFix < 3;
            if (link == null) SetBadge(Tr.T("Not connected"), "#757575");
            else if (link.State != LinkState.Connected) SetBadge(link.State == LinkState.Connecting ? Tr.T("Connecting") : Tr.T("Reconnecting"), "#757575");
            else if (!fresh) SetBadge(AppState.Simulator != null ? Tr.T("Sim: no position") : Tr.T("No position"), "#757575");
            else if (AppState.Simulator != null) SetBadge("SIM " + Tr.T(GnssFix.FixQualityName(fix.FixQuality)), "#6A1B9A");
            else SetBadge(Tr.T(GnssFix.FixQualityName(fix.FixQuality)), Ui.FixColor(fix.FixQuality));

            _fixInfo.Text = fresh
                ? string.Format(Inv, Tr.T("{0} sats   HDOP {1}   age {2} s   {3:0.0} Hz   {4} km/h   {5}"),
                    fix.Satellites, Num(fix.Hdop, "0.0"), Num(fix.AgeSeconds, "0.0"), st.RateHz, Num(fix.SpeedKmh, "0.0"), NtripText(link))
                : link == null ? Tr.T("Press Connect") : SourceText(link);

            // Without RTK fix the centimetres are not to be trusted: say so, and grey out the guidance.
            bool rtk = fresh && fix.FixQuality == 4;
            if (fresh && !rtk)
            {
                _accuracy.Text = fix.FixQuality == 5 ? Tr.T("RTK FLOAT - accuracy about ±0.3 m")
                    : Tr.T("NO RTK - accuracy about ±1-2 m") + (link.Ntrip != null ? Tr.T("  (corrections lost)") : "");
                _accuracy.SetBackgroundColor(Color.ParseColor(fix.FixQuality == 5 ? "#EF6C00" : "#C62828"));
                _accuracy.Visibility = ViewStates.Visible;
            }
            else _accuracy.Visibility = ViewStates.Gone;

            _lightbar.Show(fresh && g.Steer != null ? g.Steer.SteerDegrees : double.NaN, !rtk);

            // Distance off the line.
            AbGuidanceResult r = g.Result;
            if (r != null && fresh)
            {
                double abs = Math.Abs(r.CrossTrackMeters * 100.0);
                _xte.Text = FormatOffset(r.CrossTrackMeters);
                _xte.SetTextColor(Color.ParseColor(!rtk ? "#90A4AE" : abs < 5 ? "#66BB6A" : abs < 15 ? "#FFCA28" : "#EF5350"));
                // Steering by ear: only with RTK, when moving, and switched on in Settings.
                bool beep = AppState.Settings.GuidanceBeeps && rtk && g.Fix != null && g.Fix.SpeedKmh > 1.5;
                _beeper.Update(beep ? r.CrossTrackMeters : double.NaN, AppState.Settings.BeepQuietMeters);
                double nudge = g.ActiveLine?.NudgeMeters ?? 0;
                _lineInfo.Text = string.Format(Inv, Tr.T("{0}   pass {1}   {2:0.0}°{3}{4}"),
                    g.ActiveLine?.Name ?? Tr.T("Contour"), r.Pass, r.TravelLineHeading,
                    double.IsNaN(r.HeadingErrorDegrees) ? "" : string.Format(Inv, Tr.T("   heading err {0:+0.0;-0.0}°"), r.HeadingErrorDegrees),
                    nudge == 0 ? "" : string.Format(Inv, Tr.T("   nudged {0:+0;-0} cm"), nudge * 100))
                    + (g.OnTramline ? "   " + Tr.T("TRAMLINE PASS") : "");
            }
            else
            {
                _xte.Text = "";
                _lineInfo.Text = g.ActiveLine != null ? g.ActiveLine.Name : "";
            }

            // Field edge: warn within half the working width plus 3 m.
            if (fresh && g.InsideField == false)
            {
                _edge.Text = Tr.T("OUTSIDE FIELD");
                _edge.SetBackgroundColor(Color.ParseColor("#C62828"));
                _edge.Visibility = ViewStates.Visible;
            }
            else if (fresh && g.InsideField == true && g.DistanceToBoundary < g.PassWidth / 2 + 3)
            {
                _edge.Text = string.Format(Inv, Tr.T("Field edge {0:0.0} m"), g.DistanceToBoundary);
                _edge.SetBackgroundColor(Color.ParseColor("#EF6C00"));
                _edge.Visibility = ViewStates.Visible;
            }
            else _edge.Visibility = ViewStates.Gone;

            FollowRecording(g);

            // Field and boundary buttons.
            Field field = g.ActiveField;
            _driveInfo.Text = (field == null ? Tr.T("No field open") : Tr.F("Field: {0}", field.Name))
                + "\n" + (g.ActiveLine == null ? Tr.T("No line: open the Lines tab") : Tr.F("Line: {0}", g.ActiveLine.Name));
            _field.Text = field == null ? Tr.T("Field: none") : Tr.F("Field: {0}", field.Name
                + (field.HasBoundary ? "  " + field.AreaHectares.ToString("0.0", Inv) + " ha" : ""));
            _boundary.Text = g.RecordingBoundary ? Tr.T("Finish boundary") : field != null && field.HasBoundary ? Tr.T("New boundary") : Tr.T("Record boundary");
            _cancelBoundary.Visibility = g.RecordingBoundary ? ViewStates.Visible : ViewStates.Gone;
            ViewStates corners = g.RecordingBoundary && g.BoundaryMode == BoundaryMode.Corners ? ViewStates.Visible : ViewStates.Gone;
            _cornerRow.Visibility = corners;
            bool editing = _editor != null;
            _editBoundary.Visibility = !editing && !g.RecordingBoundary && field != null && field.HasBoundary ? ViewStates.Visible : ViewStates.Gone;
            _obstacles.Visibility = _editBoundary.Visibility;
            _headlandButton.Visibility = _editBoundary.Visibility;
            if (field != null && field.Holes != null && field.Holes.Count > 0) _obstacles.Text = Tr.F("Obstacles ({0})...", field.Holes.Count);
            else _obstacles.Text = Tr.T("Obstacles...");
            if (editing)
            {
                _boundary.Visibility = _cancelBoundary.Visibility = _cornerRow.Visibility = ViewStates.Gone;
                if (field == null || field.Id != _editFieldId) StopEditor(); // the field was closed or changed
            }
            else _boundary.Visibility = ViewStates.Visible;

            // Line recording state.
            _cancel.Visibility = g.Recording ? ViewStates.Visible : ViewStates.Gone;
            _b.Enabled = g.Recording;
            _a.Text = g.Recording ? Tr.T("Restart A") : "A";

            if (g.RecordingBoundary && g.BoundaryMode == BoundaryMode.Corners)
            {
                _recordInfo.Text = g.BoundaryCorners == 0 ? Tr.T("Drive to the first corner and press Corner")
                    : Tr.F("Corners: {0}. Drive to the next one and press Corner, or Finish.", g.BoundaryCorners);
            }
            else if (g.RecordingBoundary)
            {
                _recordInfo.Text = string.Format(Inv, Tr.T("Boundary: {0:0} m driven, {1:0} m to the start"),
                    g.BoundaryRecordedMeters, double.IsNaN(g.BoundaryGapMeters) ? 0 : g.BoundaryGapMeters);
            }
            else if (g.Recording)
            {
                string what = g.RecordingKind == LineKind.Curve ? "Recording curve: {0:0} m from A"
                    : g.RecordingKind == LineKind.Pivot ? "Recording the pivot circle: {0:0} m driven"
                    : g.RecordingKind == LineKind.Path ? "Recording the route: {0:0} m driven"
                    : "Recording line: {0:0} m from A";
                _recordInfo.Text = Tr.F(what, double.IsNaN(g.RecordedMeters) ? 0 : g.RecordedMeters);
            }
            else if (AppState.Guidance.Contour)
            {
                var (nowM, hasPass) = AppState.Guidance.ContourState;
                _recordInfo.Text = hasPass ? Tr.F("Contour: following the last pass; this one {0:0} m", nowM)
                    : Tr.F("Contour: drive the first pass with Work on ({0:0} m)", nowM);
            }
            else _recordInfo.Text = "";
            _contour.Text = AppState.Guidance.Contour ? Tr.T("Contour: ON") : Tr.T("Contour: OFF");
            _contour.SetBackgroundColor(Color.ParseColor(AppState.Guidance.Contour ? "#1565C0" : "#E0E0E0"));
            _contour.SetTextColor(AppState.Guidance.Contour ? Color.White : Color.ParseColor("#212121"));
            if (_editor != null) RenderEditor();
        }

        // ---------------------------------------------------------------- simulator

        private void SimSpeed(int step)
        {
            GnssSimulator sim = AppState.Simulator;
            if (sim != null) sim.SpeedKmh = Math.Round(sim.SpeedKmh + step);
        }

        /// <summary>Turns the wheel by <paramref name="degrees"/>; 0 centres it. Manual steering switches Auto off.</summary>
        private void SimSteer(double degrees)
        {
            GnssSimulator sim = AppState.Simulator;
            if (sim == null) return;
            sim.AutoSteer = false;
            // Turning the wheel by hand while the steer module steers is a take-over, as on the tractor.
            sim.DriverTurnsWheel(degrees == 0 ? 0 : sim.WheelAngle + degrees);
        }

        private void OnSteerClicked()
        {
            string why = AppState.ToggleSteer();
            if (why != null) Toast_(Tr.T(why), true);
        }

        private void RenderSteer()
        {
            bool enabled = AppState.Settings.SteerEnabled;
            _steer.Visibility = enabled ? ViewStates.Visible : ViewStates.Gone;
            _steerInfo.Visibility = _steer.Visibility;
            _uturnRow.Visibility = _steer.Visibility;
            if (!enabled) return;

            AppSettings st = AppState.Settings;
            GuidanceSnapshot gs = AppState.Guidance.GetSnapshot();
            bool right = AppState.Guidance.UTurnRight;
            _uturn.Text = !st.UTurnOn ? Tr.T("U-turn: off") : right ? Tr.T("U-turn: right ▶") : Tr.T("◀ U-turn: left");
            _uturn.SetBackgroundColor(Color.ParseColor(!st.UTurnOn ? "#E0E0E0" : gs.UTurnBlocked ? "#E53935" : gs.UTurnActive ? "#F9A825" : "#FFF59D"));
            _uturnPass.Text = st.UTurnPass == 1 ? Tr.T("Next pass") : st.UTurnPass == 2 ? Tr.T("2nd pass") : Tr.T("3rd pass");

            bool on = AppState.SteerEngaged;
            _steer.Text = on ? Tr.T("AutoSteer: ON") : Tr.T("AutoSteer: OFF");
            _steer.SetBackgroundColor(Color.ParseColor(on ? "#1565C0" : "#9E9E9E"));
            _steer.SetTextColor(Color.White);

            SteerFeedback fb = AppState.SteerFeedback;
            SteerCommand cmd = AppState.LastSteerCommand;
            if (fb == null || (DateTime.UtcNow - fb.ReceivedUtc).TotalSeconds > 2)
                _steerInfo.Text = AppState.IsConnected ? Tr.T("No steer module") : "";
            else if (on && gs.UTurnActive)
                _steerInfo.Text = Tr.T("Turning at the headland");
            else if (on && gs.UTurnBlocked)
                _steerInfo.Text = Tr.T("The turn does not fit: AutoSteer stops at the headland line");
            else if (on && cmd != null)
                _steerInfo.Text = Tr.F("Wheel {0:+0.0;-0.0;0.0}° → {1:+0.0;-0.0;0.0}°   PWM {2}", fb.ActualAngle, cmd.AngleDeg, fb.Pwm);
            else
                _steerInfo.Text = Tr.F("Wheel {0:+0.0;-0.0;0.0}°", fb.ActualAngle);
        }

        /// <summary>The planter lights: one per row, grey with a dash while there is no recent message.</summary>
        private void ShowLegend(bool open)
        {
            _legendOpen = open;
            _legend.Visibility = open ? ViewStates.Visible : ViewStates.Gone;
            _legendButton.SetBackgroundColor(Color.ParseColor(open ? "#1565C0" : "#E0E0E0"));
            _legendButton.SetTextColor(open ? Color.White : Color.ParseColor("#212121"));
        }

        /// <summary>The legend lists what is on the map now; above the simulator bar while it shows.</summary>
        private void RenderLegend(GuidanceSnapshot g)
        {
            if (_legend.Visibility != (_legendOpen ? ViewStates.Visible : ViewStates.Gone)) ShowLegend(_legendOpen);
            if (!_legendOpen) return;
            _legend.Show(LegendView.From(g, _view.Markers?.Count ?? 0, _editor != null));
            var lp = (FrameLayout.LayoutParams)_legend.LayoutParameters;
            int bottom = _simScroll.Visibility == ViewStates.Visible ? Dp(100) : Dp(30);
            if (lp.BottomMargin != bottom)
            {
                lp.BottomMargin = bottom;
                _legend.LayoutParameters = lp;
            }
        }

        private void RenderPlanter()
        {
            bool on = AppState.Settings.PlanterEnabled;
            _rowLights.Visibility = on ? ViewStates.Visible : ViewStates.Gone;
            // The strip lies behind the tractor: the map draws the tractor above it.
            var stripLp = (FrameLayout.LayoutParams)_rowLights.LayoutParameters;
            _view.BottomReserved = on && _rowLights.Height > 0 ? _rowLights.Height + stripLp.BottomMargin + Dp(6) : 0;
            // The Planter tab only with a planter monitor.
            if (_panelTabs.TryGetValue(PanelTab.Planter, out var planterTab))
            {
                ViewStates tabVis = on ? ViewStates.Visible : ViewStates.Gone;
                if (planterTab.Button.Visibility != tabVis) planterTab.Button.Visibility = tabVis;
                if (!on && _panelTab == PanelTab.Planter) ShowPanel(PanelTab.Drive);
            }
            if (!on) return;
            DateTime now = DateTime.UtcNow;
            PlanterStatus last = AppState.Planter.Last;
            bool fresh = AppState.Planter.Fresh(now);
            string caption = string.IsNullOrEmpty(AppState.Settings.PlanterAddress) ? Tr.T("Planter: choose it in Settings")
                : !fresh ? Tr.T("Planter: no connection")
                : last.Simulation ? Tr.T("Planter: simulation")
                : last.ImplementType == 2 ? Tr.T("Seed drill") : Tr.T("Planter");
            _rowLights.ButtonText = Tr.T(_panelTab == PanelTab.Planter ? "Statistics ◂" : "Statistics ▸");
            // The planter's averages in the strip's header, and per row seeds/ha and spacing under the lights.
            PlanterSummary sum = fresh ? AppState.PlanterSummary() : null;
            if (sum != null && !double.IsNaN(sum.SeedsPerHa))
            {
                _rowLights.Figures = Tr.F("{0} /ha · {1} · {2}", PlanterFormat.Population(sum.SeedsPerHa), PlanterFormat.Percent(sum.SingulationPercent), PlanterFormat.Hectares(sum.TripHectares));
                var figs = new List<(string, bool, string, bool)>();
                foreach (RowStats r in sum.Rows)
                    figs.Add((PlanterFormat.Thousands(r.SeedsPerHa), r.PopulationOff, double.IsNaN(r.SpacingCm) ? "" : r.SpacingCm.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " cm", r.PopulationOff));
                _rowLights.RowFigures = figs;
            }
            else
            {
                _rowLights.Figures = "";
                _rowLights.RowFigures = null;
            }
            _rowLights.Show(AppState.Planter.Lights(now), caption, fresh && last.Simulation);
            if (_panelTab == PanelTab.Planter)
            {
                RenderPlanterSettings(last, fresh);
                // Changes made on the planter itself (web page, console) show up within a few seconds.
                if ((now - _planterSettingsRead).TotalSeconds > 5)
                {
                    _planterSettingsRead = now;
                    AppState.RefreshPlanterSettings();
                }
                GuidanceSnapshot gs = AppState.Guidance.GetSnapshot();
                _planterStats.Show(sum ?? AppState.PlanterSummary(), fresh, gs.RowAlarmSquareMeters, gs.RowWarnSquareMeters);
            }
            // Above the simulator bar while it shows.
            var lp = (FrameLayout.LayoutParams)_rowLights.LayoutParameters;
            int bottom = _simScroll.Visibility == ViewStates.Visible ? Dp(100) : Dp(30);
            if (lp.BottomMargin != bottom)
            {
                lp.BottomMargin = bottom;
                _rowLights.LayoutParameters = lp;
            }
        }

        private void RenderSimulator()
        {
            GnssSimulator sim = AppState.Simulator;
            _simPanel.Visibility = sim == null ? ViewStates.Gone : ViewStates.Visible;
            _simScroll.Visibility = _simPanel.Visibility;
            if (sim == null) return;
            _simSpeed.Text = string.Format(Inv, "{0:0} km/h\n{1:+0;-0;0}°", sim.SpeedKmh, sim.WheelAngle);
            _simAuto.Text = sim.AutoSteer ? Tr.T("Auto ON") : "Auto";
            _simAuto.SetTextColor(Color.ParseColor(sim.AutoSteer ? "#2E7D32" : "#212121"));
        }

        /// <summary>Says what is connected and why there is no position, e.g. "Bluetooth: connected, but no data from the receiver".</summary>
        private static string SourceText(LinkSnapshot link)
        {
            string source = AppState.Simulator != null ? "Simulator" : "Bluetooth";
            if (link.State != LinkState.Connected) return Tr.F("{0}: {1}", source, Tr.T(link.Message));
            SessionStats st = link.Session;
            if (st == null || st.BytesIn == 0)
                return Tr.F(AppState.Simulator != null ? Tr.T("{0}: connected, but no data")
                    : Tr.T("{0}: connected, but no data from the receiver (is it on and wired to the bridge?)"), source);
            if (st.Sentences == 0 && st.PgnFrames == 0)
                return Tr.F("{0}: data arrives but no position sentences (check the receiver's output and baud rate)", source);
            return Tr.F("{0}: connected, no position fix yet", source);
        }

        private static string NtripText(LinkSnapshot link)
        {
            NtripStatus n = link.Ntrip;
            if (n == null) return "";
            return n.Frames > 0 && n.SecondsSinceLastFrame >= 0 && n.SecondsSinceLastFrame < 10 ? "NTRIP ok" : Tr.F("NTRIP: {0}", Tr.T(n.Headline));
        }

        private void SetBadge(string text, string color)
        {
            _fixBadge.Text = text;
            _fixBadge.SetBackgroundColor(Color.ParseColor(color));
        }

        private static string Num(double v, string format) => double.IsNaN(v) ? "-" : v.ToString(format, Inv);

        // ---------------------------------------------------------------- layout

        private int Dp(float v) => Ui.Dp(this, v);

        private void ShowPanel(PanelTab tab)
        {
            _panelTab = tab;
            if (tab == PanelTab.Planter) AppState.RefreshPlanterSettings();
            foreach (var kv in _panelTabs)
            {
                bool on = kv.Key == tab;
                kv.Value.Page.Visibility = on ? ViewStates.Visible : ViewStates.Gone;
                kv.Value.Button.SetBackgroundColor(Color.ParseColor(on ? "#1565C0" : "#E0E0E0"));
                kv.Value.Button.SetTextColor(on ? Color.White : Color.ParseColor("#212121"));
            }
            _panelScroll?.ScrollTo(0, 0);
        }

        /// <summary>Recording a boundary shows the Field tab, recording a line the Lines tab; when it ends, back to Drive.</summary>
        private void FollowRecording(GuidanceSnapshot g)
        {
            if (g.RecordingBoundary && !_wasRecordingBoundary) ShowPanel(PanelTab.Field);
            else if (!g.RecordingBoundary && _wasRecordingBoundary) ShowPanel(PanelTab.Drive);
            if (g.Recording && !_wasRecordingLine) ShowPanel(PanelTab.Lines);
            else if (!g.Recording && _wasRecordingLine && g.ActiveLine != null) ShowPanel(PanelTab.Drive);
            _wasRecordingBoundary = g.RecordingBoundary;
            _wasRecordingLine = g.Recording;
        }

        private TextView Label(string text)
        {
            TextView t = Ui.Text(this, 14, false, Palette.PanelLabel);
            t.Text = text;
            t.SetPadding(0, Dp(10), 0, 0);
            return t;
        }

        private View BuildLayout()
        {
            var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
            root.SetBackgroundColor(Color.ParseColor(Palette.Screen));

            // Top bar: fix, info, connect, settings.
            var bar = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            bar.SetGravity(GravityFlags.CenterVertical);
            bar.SetPadding(Dp(8), Dp(4), Dp(8), Dp(4));
            _fixBadge = Ui.Text(this, 22, true, "#FFFFFF");
            _fixBadge.Gravity = GravityFlags.Center;
            _fixBadge.SetPadding(Dp(16), Dp(8), Dp(16), Dp(8));
            _fixBadge.SetMinWidth(Dp(170));
            bar.AddView(_fixBadge);
            _fixInfo = Ui.Text(this, 16, false, Palette.InfoText);
            _fixInfo.SetPadding(Dp(12), 0, Dp(12), 0);
            _fixInfo.SetSingleLine(true);
            _fixInfo.Ellipsize = global::Android.Text.TextUtils.TruncateAt.End;
            bar.AddView(_fixInfo, Ui.Weight(1));
            _connect = Ui.Button(this, Tr.T("Connect"), OnConnectClicked, 48);
            bar.AddView(_connect);
            // Records, Help and Settings under one menu: more room for the fix and the info line.
            Button menuButton = null;
            menuButton = Ui.Button(this, "☰ " + Tr.T("Menu"), () =>
            {
                var menu = new PopupMenu(this, menuButton);
                menu.Menu.Add(0, 1, 0, Tr.T("Records"));
                menu.Menu.Add(0, 2, 1, Tr.T("Settings"));
                menu.Menu.Add(0, 3, 2, Tr.T("Help"));
                menu.Menu.Add(0, 4, 3, Tr.T("About"));
                if (AppState.Settings.PlanterEnabled) menu.Menu.Add(0, 5, 4, Tr.T("Planter screen (no map)"));
                menu.MenuItemClick += (s, e) =>
                {
                    if (e.Item.ItemId == 4) { AboutDialog.Show(this); return; }
                    if (e.Item.ItemId == 5) { StartActivity(new Intent(this, typeof(PlanterActivity))); return; }
                    Type screen = e.Item.ItemId == 1 ? typeof(RecordsActivity) : e.Item.ItemId == 2 ? typeof(SettingsActivity) : typeof(HelpActivity);
                    StartActivity(new Intent(this, screen));
                };
                menu.Show();
            }, 48);
            bar.AddView(menuButton);
            root.AddView(bar);

            // Portrait: the map on top and the panel below it (option A); landscape: the panel at the right.
            _builtPortrait = IsPortrait;
            var body = new LinearLayout(this) { Orientation = _builtPortrait ? Orientation.Vertical : Orientation.Horizontal };

            // Guidance view with the distance and edge overlay.
            var frame = new FrameLayout(this);
            _view = new GuidanceView(this);
            _view.MarkerTapped += EditMarker;
            _view.EditorChanged += RenderEditor;
            _view.EditorRefused += () => Toast_(Tr.T("A boundary needs at least 3 corners"));
            frame.AddView(_view);
            var overlay = new LinearLayout(this) { Orientation = Orientation.Vertical };
            overlay.SetGravity(GravityFlags.CenterHorizontal);
            _lightbar = new LightbarView(this);
            overlay.AddView(_lightbar, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, Dp(44)));
            _xte = Ui.Text(this, 48, true, "#FFFFFF");
            _xte.Gravity = GravityFlags.Center;
            _xte.SetShadowLayer(6, 0, 0, Color.Black);
            overlay.AddView(_xte);
            _lineInfo = Ui.Text(this, 16, false, "#ECEFF1");
            _lineInfo.Gravity = GravityFlags.Center;
            _lineInfo.SetShadowLayer(4, 0, 0, Color.Black);
            overlay.AddView(_lineInfo);
            _edge = Ui.Text(this, 24, true, "#FFFFFF");
            _edge.SetPadding(Dp(16), Dp(6), Dp(16), Dp(6));
            _edge.Visibility = ViewStates.Gone;
            overlay.AddView(_edge, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent));
            _accuracy = Ui.Text(this, 20, true, "#FFFFFF");
            _accuracy.SetPadding(Dp(16), Dp(6), Dp(16), Dp(6));
            _accuracy.Visibility = ViewStates.Gone;
            var ap = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(6) };
            overlay.AddView(_accuracy, ap);
            frame.AddView(overlay, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Top));

            // Map controls, right edge: a narrow column of small square buttons (compass, zoom, tilt,
            // whole field). Follow appears only when the map was moved away from the tractor.
            const int MapButtonDp = 58;
            var mapButtons = new LinearLayout(this) { Orientation = Orientation.Vertical };
            mapButtons.SetGravity(GravityFlags.CenterHorizontal);
            _compass = new CompassView(this);
            _compass.Click += (s, e) => _view.ToggleNorthUp();
            mapButtons.AddView(_compass, new LinearLayout.LayoutParams(Dp(52), Dp(52)) { BottomMargin = Dp(6) });
            Button MapButton(string text, Action onClick, float textSp = 20)
            {
                Button b = Ui.Button(this, text, onClick, 52);
                b.SetTextSize(global::Android.Util.ComplexUnitType.Sp, textSp);
                b.SetPadding(0, 0, 0, 0);
                b.SetMinWidth(0);
                b.SetMinimumWidth(0);
                b.Alpha = 0.92f;
                mapButtons.AddView(b, new LinearLayout.LayoutParams(Dp(MapButtonDp), Dp(52)) { BottomMargin = Dp(4) });
                return b;
            }
            MapButton("+", () => _view.ZoomBy(1.5), 24);
            MapButton("−", () => _view.ZoomBy(1 / 1.5), 24);
            _tiltButton = MapButton("3D", () => _view.CycleTilt(), 16);
            MapButton(Tr.T("Field"), () =>
            {
                if (!_view.ShowWholeField()) Toast_(Tr.T("Open a field with a boundary, or select a line"));
            }, 13);
            _legendButton = MapButton(Tr.T("Legend"), () => ShowLegend(!_legendOpen), 12);
            _followButton = MapButton(Tr.T("Follow"), () => _view.Follow(), 13);
            var mp = new FrameLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent,
                GravityFlags.Right | GravityFlags.CenterVertical) { RightMargin = Dp(6) };
            frame.AddView(mapButtons, mp);

            // Simulator controls, bottom left, only while the simulator drives.
            _simPanel = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            _simPanel.SetBackgroundColor(Color.Argb(170, 0, 0, 0));
            _simPanel.SetPadding(Dp(6), Dp(6), Dp(6), Dp(6));
            _simPanel.SetGravity(GravityFlags.CenterVertical);
            _simPanel.AddView(Ui.Button(this, "−", () => SimSpeed(-1), 48));
            _simSpeed = Ui.Text(this, 18, true, "#FFFFFF");
            _simSpeed.SetMinWidth(Dp(90));
            _simSpeed.Gravity = GravityFlags.Center;
            _simPanel.AddView(_simSpeed);
            _simPanel.AddView(Ui.Button(this, "+", () => SimSpeed(+1), 48));
            _simPanel.AddView(Ui.Button(this, "<", () => SimSteer(-3), 48));
            _simPanel.AddView(Ui.Button(this, "|", () => SimSteer(0), 48));
            _simPanel.AddView(Ui.Button(this, ">", () => SimSteer(+3), 48));
            _simAuto = Ui.Button(this, "Auto", () => { GnssSimulator sim = AppState.Simulator; if (sim != null) sim.AutoSteer = !sim.AutoSteer; }, 48);
            _simPanel.AddView(_simAuto);
            _simPanel.AddView(Ui.Button(this, Tr.T("To field"), () =>
            {
                if (AppState.MoveSimulatorToField()) _view.Follow();
                else Toast_(Tr.T("Open a field with a boundary first"));
            }, 48));
            _simPanel.Visibility = ViewStates.Gone;
            // Never under the map buttons: it stops left of their column and scrolls sideways if the map is narrow.
            _simScroll = new HorizontalScrollView(this) { HorizontalScrollBarEnabled = false };
            _simScroll.AddView(_simPanel);
            var sp = new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Bottom | GravityFlags.Left)
            { LeftMargin = Dp(8), RightMargin = Dp(MapButtonDp + 14), BottomMargin = Dp(24) };
            frame.AddView(_simScroll, sp);

            // Planter rows (SeedControl over Bluetooth LE): bottom middle of the map, when switched on.
            _rowLights = new RowLightsView(this) { Visibility = ViewStates.Gone };
            frame.AddView(_rowLights, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent,
                GravityFlags.Bottom | GravityFlags.CenterHorizontal) { BottomMargin = Dp(30) });
            // Tapping the lights opens the planting statistics at the right of the map.
            _rowLights.Clickable = true;
            // Tapping the lights opens the planting statistics in the side panel (its Planter tab), and back.
            _rowLights.Click += (s, e) => { ShowPanel(_panelTab == PanelTab.Planter ? PanelTab.Drive : PanelTab.Planter); RenderPlanter(); };
            // Legend: a small card at the bottom left, what the map shows now.
            _legend = new LegendView(this) { Visibility = ViewStates.Gone };
            _legend.Closed += () => ShowLegend(false);
            frame.AddView(_legend, new FrameLayout.LayoutParams(Dp(260), ViewGroup.LayoutParams.WrapContent,
                GravityFlags.Bottom | GravityFlags.Left) { LeftMargin = Dp(10), BottomMargin = Dp(30) });
            body.AddView(frame, _builtPortrait ? new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 0.6f)
                : Ui.Weight(1, ViewGroup.LayoutParams.MatchParent));

            // Right panel: tabs, then the chosen tab's page.
            var side = new LinearLayout(this) { Orientation = Orientation.Vertical };
            var tabRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            tabRow.SetPadding(Dp(6), Dp(4), Dp(6), 0);
            side.AddView(tabRow);
            _recordInfo = Ui.Text(this, 14, false, Palette.RecordText); // what is being recorded, on every tab
            _recordInfo.SetPadding(Dp(8), Dp(2), Dp(8), 0);
            side.AddView(_recordInfo);
            var pages = new LinearLayout(this) { Orientation = Orientation.Vertical };
            LinearLayout Page(PanelTab tab, string title)
            {
                var pg = new LinearLayout(this) { Orientation = Orientation.Vertical };
                pg.SetPadding(Dp(8), 0, Dp(8), Dp(8));
                pages.AddView(pg);
                Button b = Ui.Button(this, title, () => ShowPanel(tab), 44);
                b.SetTextSize(global::Android.Util.ComplexUnitType.Sp, 15);
                b.SetPadding(Dp(2), b.PaddingTop, Dp(2), b.PaddingBottom); // four tabs fit the narrow panel
                b.SetSingleLine(true);
                tabRow.AddView(b, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1) { RightMargin = Dp(2) });
                _panelTabs[tab] = (pg, b);
                return pg;
            }

            // --- Drive: what is used while working.
            LinearLayout panel = Page(PanelTab.Drive, Tr.T("Drive"));
            // AutoSteer: big and at the top, so it is always in reach.
            _steer = Ui.Button(this, Tr.T("AutoSteer: OFF"), OnSteerClicked, 80);
            _steer.SetTextSize(global::Android.Util.ComplexUnitType.Sp, 22);
            panel.AddView(_steer);
            _steerInfo = Ui.Text(this, 14, false, Palette.PanelText);
            panel.AddView(_steerInfo);
            _uturnRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            _uturn = Ui.Button(this, Tr.T("U-turn: off"), AppState.CycleUTurn, 52);
            _uturnPass = Ui.Button(this, Tr.T("Next pass"), AppState.CycleUTurnPass, 52);
            _uturnRow.AddView(_uturn, Ui.Weight(1.3f));
            _uturnRow.AddView(_uturnPass, Ui.Weight(1));
            panel.AddView(_uturnRow);

            _workLabel = Label(Tr.T("Implement"));
            panel.AddView(_workLabel);
            // The implement on the tractor: one tap to switch to another saved one.
            _implementButton = Ui.Button(this, "", () => ImplementDialogs.Choose(this, null), 48);
            _implementButton.SetTextSize(global::Android.Util.ComplexUnitType.Sp, 15);
            panel.AddView(_implementButton);
            _work = Ui.Button(this, Tr.T("Work: OFF"), AppState.ToggleWorkByHand, 72);
            _work.SetTextSize(global::Android.Util.ComplexUnitType.Sp, 22);
            _stats = Ui.Text(this, 15, false, Palette.PanelText);
            if (_builtPortrait)
            {
                // The wide panel below the map: Work and its figures side by side.
                var workRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
                workRow.SetGravity(GravityFlags.CenterVertical);
                workRow.AddView(_work, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1.2f));
                _stats.SetPadding(Dp(10), 0, 0, 0);
                workRow.AddView(_stats, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1));
                panel.AddView(workRow);
            }
            else
            {
                panel.AddView(_work);
                panel.AddView(_stats);
            }

            // Nudge: move the active line a step left/right (as seen from the seat), snap it to here, reset.
            panel.AddView(Label(Tr.T("Nudge line")));
            var nudge = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            nudge.AddView(Ui.Button(this, "◀", () => AppState.Nudge(-1), 60), Ui.Weight(1));
            nudge.AddView(Ui.Button(this, Tr.T("Snap"), AppState.SnapLine, 60), Ui.Weight(1.2f));
            nudge.AddView(Ui.Button(this, "▶", () => AppState.Nudge(+1), 60), Ui.Weight(1));
            panel.AddView(nudge);
            Button resetNudge = Ui.Button(this, Tr.T("Reset nudge"), AppState.ResetNudge, 44);
            Button jobs = Ui.Button(this, Tr.T("Jobs..."), ShowJobs, 48);
            Button mark = Ui.Button(this, "📍 " + Tr.T("Mark a spot"), MarkSpot, 48);
            if (_builtPortrait)
            {
                var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
                row.AddView(resetNudge, Ui.Weight(1));
                row.AddView(jobs, Ui.Weight(1));
                row.AddView(mark, Ui.Weight(1));
                panel.AddView(row);
            }
            else
            {
                panel.AddView(resetNudge);
                panel.AddView(jobs);
                panel.AddView(mark);
            }
            // Where you are, at a glance; tap to change it.
            _driveInfo = Ui.Text(this, 14, false, Palette.PanelLabel);
            _driveInfo.SetPadding(0, Dp(10), 0, 0);
            _driveInfo.Clickable = true;
            _driveInfo.Click += (s, e) => ShowPanel(AppState.Fields.Active == null ? PanelTab.Field : PanelTab.Lines);
            panel.AddView(_driveInfo);

            // --- Field: choosing the field and recording its boundary.
            panel = Page(PanelTab.Field, Tr.T("Field"));
            panel.AddView(Label(Tr.T("Field")));
            _field = Ui.Button(this, Tr.T("Field: none"), ShowFields, 52);
            _field.SetTextSize(global::Android.Util.ComplexUnitType.Sp, 16);
            panel.AddView(_field);
            panel.AddView(Label(Tr.T("Boundary")));
            _boundary = Ui.Button(this, Tr.T("Record boundary"), OnBoundaryClicked, 52);
            panel.AddView(_boundary);
            _cornerRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            Button corner = Ui.Button(this, Tr.T("Corner"), OnCornerClicked, 72);
            corner.SetTextSize(global::Android.Util.ComplexUnitType.Sp, 22);
            _cornerRow.AddView(corner, Ui.Weight(2));
            _cornerRow.AddView(Ui.Button(this, Tr.T("Undo"), () => AppState.Guidance.RemoveLastCorner(), 72), Ui.Weight(1));
            _cornerRow.Visibility = ViewStates.Gone;
            panel.AddView(_cornerRow);
            _cancelBoundary = Ui.Button(this, Tr.T("Cancel boundary"), () => AppState.Guidance.CancelBoundary(), 44);
            panel.AddView(_cancelBoundary);
            _editBoundary = Ui.Button(this, Tr.T("Edit boundary on the map"), StartEditBoundary, 48);
            panel.AddView(_editBoundary);
            _obstacles = Ui.Button(this, Tr.T("Obstacles..."), ShowObstacles, 48);
            panel.AddView(_obstacles);
            _headlandButton = Ui.Button(this, Tr.T("Headland..."), ShowHeadland, 48);
            panel.AddView(_headlandButton);
            // While a boundary is drawn or edited on the map.
            _editRow = new LinearLayout(this) { Orientation = Orientation.Vertical };
            _editSave = Ui.Button(this, Tr.T("Save boundary"), SaveEditor, 56);
            _editSave.SetBackgroundColor(Color.ParseColor("#2E7D32"));
            _editSave.SetTextColor(Color.White);
            _editRow.AddView(_editSave);
            _editUndo = Ui.Button(this, Tr.T("Undo last change"), () =>
            {
                if (_editor != null && _editor.Undo()) { _view.Invalidate(); RenderEditor(); }
            }, 56);
            _editRow.AddView(_editUndo);
            _editRow.AddView(Ui.Button(this, Tr.T("Cancel"), CancelEditor, 44));
            _editRow.Visibility = ViewStates.Gone;
            panel.AddView(_editRow);

            // --- Lines: recording a new A-B line, choosing a saved one.
            panel = Page(PanelTab.Lines, Tr.T("Lines"));
            panel.AddView(Label(Tr.T("New line")));
            var kinds = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            _straight = Ui.Button(this, Tr.T("Straight"), () => SetKind(LineKind.Straight), 48);
            _curve = Ui.Button(this, Tr.T("Curve"), () => SetKind(LineKind.Curve), 48);
            kinds.AddView(_straight, Ui.Weight(1));
            kinds.AddView(_curve, Ui.Weight(1));
            panel.AddView(kinds);
            var kinds2 = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            _pivot = Ui.Button(this, Tr.T("Pivot"), () => SetKind(LineKind.Pivot), 48);
            _path = Ui.Button(this, Tr.T("Route"), () => SetKind(LineKind.Path), 48);
            kinds2.AddView(_pivot, Ui.Weight(1));
            kinds2.AddView(_path, Ui.Weight(1));
            panel.AddView(kinds2);

            var ab = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            _a = Ui.Button(this, "A", OnAClicked, 88);
            _b = Ui.Button(this, "B", OnBClicked, 88);
            _a.SetTextSize(global::Android.Util.ComplexUnitType.Sp, 28);
            _b.SetTextSize(global::Android.Util.ComplexUnitType.Sp, 28);
            ab.AddView(_a, Ui.Weight(1));
            ab.AddView(_b, Ui.Weight(1));
            panel.AddView(ab);
            _cancel = Ui.Button(this, Tr.T("Cancel line"), () => AppState.Guidance.CancelAb(), 44);
            panel.AddView(_cancel);
            panel.AddView(Label(Tr.T("Without A and B")));
            panel.AddView(Ui.Button(this, Tr.T("Line along the boundary"), MakeBoundaryLine, 48));
            _contour = Ui.Button(this, Tr.T("Contour: OFF"), () => SetContour(!AppState.Guidance.Contour), 48);
            panel.AddView(_contour);
            panel.AddView(Label(Tr.T("Saved lines")));
            panel.AddView(Ui.Button(this, Tr.T("Lines..."), ShowLines, 56));

            // --- Planter: the planting statistics (tab shown only with a planter monitor).
            panel = Page(PanelTab.Planter, Tr.T("Planter"));
            _planterStats = new PlanterStatsPanel(this, compact: true);
            panel.AddView(_planterStats, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(6) });
            // The planter's own settings (newer SeedControl firmware): quick switches and the full list.
            panel.AddView(Label(Tr.T("Planter settings")));
            _planterDose = Ui.Button(this, "", () => TogglePlanter("dose"), 48);
            panel.AddView(_planterDose);
            _planterSpot = Ui.Button(this, "", () => TogglePlanter("spot"), 48);
            panel.AddView(_planterSpot);
            panel.AddView(Ui.Button(this, Tr.T("Planter settings..."), () => PlanterSettingsDialog.Show(this), 48));
            _planterSetHint = Ui.Text(this, 13, false, Palette.PanelText);
            panel.AddView(_planterSetHint);

            _panelScroll = new ScrollView(this);
            _panelScroll.AddView(pages);
            side.AddView(_panelScroll, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1));
            body.AddView(side, _builtPortrait ? new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 0.4f)
                : new LinearLayout.LayoutParams(Dp(260), ViewGroup.LayoutParams.MatchParent));
            root.AddView(body, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1));

            SetKind(LineKind.Straight);
            ShowPanel(_panelTab);
            return root;
        }
    }
}
