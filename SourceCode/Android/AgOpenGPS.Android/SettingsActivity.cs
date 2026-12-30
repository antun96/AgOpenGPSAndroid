using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Android.App;
using Android.Bluetooth;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Text;
using Android.Views;
using Android.Widget;
using AgLibrary.Ntrip;
using AgOpenGPS.Mobile.Core;
using AgOpenGPS.Mobile.Core.Guidance;

namespace AgOpenGPS.Droid
{
    /// <summary>
    /// All settings: receiver, implement, NTRIP, plus a diagnostics panel. Changes are saved when
    /// the screen is left; connection changes reconnect a running link.
    /// </summary>
    [Activity(Label = "Settings", Theme = "@android:style/Theme.Material.Light.NoActionBar",
        ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout
            | ConfigChanges.SmallestScreenSize | ConfigChanges.KeyboardHidden | ConfigChanges.Keyboard)]
    public class SettingsActivity : Activity
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        private readonly List<string> _deviceAddresses = new List<string>();
        private string _connectionKeyAtStart;
        private bool _simulatorAtStart;
        private Handler _ui;
        private bool _refreshing;

        private Spinner _devices;
        private Spinner _language, _colours;
        private VehiclePicture _chosenPicture;
        private VehiclePictureView _pictureTile;
        private TextView _pictureName;
        private CheckBox _beeps, _autoBackup;
        private EditText _beepQuiet;
        private TextView _autoBackupStatus;
        private EditText _headlandWidth, _tramTrack;
        private CheckBox _autoHeadland;
        private bool _skipSave; // after a restore: the fields on screen still hold the old values
        private static readonly string[] LanguageCodes = { Tr.System, Tr.English, Tr.Croatian };
        private CheckBox _autoConnect, _ntripEnabled, _rawLog, _recordCoverage, _showCoverage, _useSim, _showMap;
        private EditText _mapMaxZoom, _alertEdge, _alertOffLine;
        private readonly Dictionary<AlertKind, CheckBox> _alertBoxes = new Dictionary<AlertKind, CheckBox>();
        private EditText _antHeight, _antForward, _antRight, _wheelbase, _nudgeStep, _simLat, _simLon, _mapUrl, _mapAttribution;
        private TextView _mapStatus;
        private System.Threading.CancellationTokenSource _prefetch;
        private EditText _host, _port, _mount, _user, _password, _gga;
        private TextView _status, _raw;
        private LinearLayout _implementList;
        private CheckBox _steerEnabled, _steerInvertWas, _steerInvertMotor, _steerCytron, _steerRequireRtk, _steerSwitchEngages;
        private EditText _steerGain, _steerHighPwm, _steerMinPwm, _steerCounts, _steerWasOffset, _steerAckermann,
            _steerMaxAngle, _steerMinSpeed, _steerMaxSpeed, _steerMaxOffLine, _uturnRadius;
        private Spinner _steerSwitch, _steerTakeOver;
        private EditText _steerTakeOverLimit;
        private static readonly string[] TakeOverCodes = { "none", "encoder", "current" };
        private TextView _steerLive;
        private static readonly string[] SteerSwitchCodes = { "none", "switch", "button" };

        protected override void OnCreate(Bundle savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            AppState.Init(this);
            _ui = new Handler(Looper.MainLooper);
            SetContentView(Ui.KeepClearOfSystemBars(BuildLayout()));
            LoadFields();
            LoadPairedDevices();
            _connectionKeyAtStart = AppState.Settings.ConnectionKey;
            _simulatorAtStart = AppState.Settings.UseSimulator;
        }

        protected override void OnResume()
        {
            base.OnResume();
            _refreshing = true;
            _ui.Post(Refresh);
        }

        protected override void OnPause()
        {
            _refreshing = false;
            if (!_skipSave) SaveFields();
            base.OnPause();
        }

        private void SaveFields()
        {
            AppSettings s = AppState.Settings;
            int index = _devices.SelectedItemPosition;
            if (index >= 0 && index < _deviceAddresses.Count) s.DeviceAddress = _deviceAddresses[index];
            s.AutoConnect = _autoConnect.Checked;
            s.PlanterEnabled = _planterEnabled.Checked;
            s.PlanterRowSpacingCm = _planterSpacing.Text.Trim();
            s.PlanterTarget = _planterTarget.Text.Trim();
            s.StartWithPlanter = _startPlanter.Checked;
            s.WorkFollowsPlanter = _workFollowsPlanter.Checked;
            s.NtripEnabled = _ntripEnabled.Checked;
            s.NtripHost = _host.Text.Trim();
            s.NtripPort = _port.Text.Trim();
            s.NtripMount = _mount.Text.Trim();
            s.NtripUser = _user.Text.Trim();
            s.NtripPassword = _password.Text;
            s.NtripGgaSeconds = _gga.Text.Trim();
            s.ShowRawLog = _rawLog.Checked;
            s.AntennaHeight = _antHeight.Text.Trim();
            s.AntennaForward = _antForward.Text.Trim();
            s.AntennaRight = _antRight.Text.Trim();
            s.Wheelbase = _wheelbase.Text.Trim();
            s.NudgeStepCm = _nudgeStep.Text.Trim();
            s.UseSimulator = _useSim.Checked;
            if (!s.UseSimulator && (_simLat.Text.Trim().Length > 0 || _simLon.Text.Trim().Length > 0)
                && (_simLat.Text.Trim() != s.SimLatitude || _simLon.Text.Trim() != s.SimLongitude))
                Toast.MakeText(this, Tr.T("The start position is used only with 'Use the simulator' ticked"), ToastLength.Long).Show();
            s.SimLatitude = _simLat.Text.Trim();
            s.SimLongitude = _simLon.Text.Trim();
            s.ShowMap = _showMap.Checked;
            s.MapUrl = string.IsNullOrWhiteSpace(_mapUrl.Text) ? MapTiles.DefaultUrl : _mapUrl.Text.Trim();
            s.MapAttribution = _mapAttribution.Text.Trim();
            s.MapMaxZoom = _mapMaxZoom.Text.Trim();
            s.Alerts.Clear();
            foreach (var kv in _alertBoxes) if (kv.Value.Checked) s.Alerts.Add(kv.Key);
            s.AlertEdgeMeters = _alertEdge.Text.Trim();
            s.AlertOffLineCm = _alertOffLine.Text.Trim();
            s.HeadlandWidth = _headlandWidth.Text.Trim();
            s.TramTrack = _tramTrack.Text.Trim();
            s.AutoHeadland = _autoHeadland.Checked;
            s.SteerEnabled = _steerEnabled.Checked;
            s.SteerGain = _steerGain.Text.Trim();
            s.SteerHighPwm = _steerHighPwm.Text.Trim();
            s.SteerMinPwm = _steerMinPwm.Text.Trim();
            s.SteerCountsPerDegree = _steerCounts.Text.Trim();
            s.SteerWasOffset = _steerWasOffset.Text.Trim();
            s.SteerAckermann = _steerAckermann.Text.Trim();
            s.SteerMaxAngle = _steerMaxAngle.Text.Trim();
            s.SteerMinSpeed = _steerMinSpeed.Text.Trim();
            s.SteerMaxSpeed = _steerMaxSpeed.Text.Trim();
            s.SteerMaxOffLine = _steerMaxOffLine.Text.Trim();
            s.SteerInvertWas = _steerInvertWas.Checked;
            s.SteerInvertMotor = _steerInvertMotor.Checked;
            s.SteerCytron = _steerCytron.Checked;
            s.SteerRequireRtk = _steerRequireRtk.Checked;
            s.SteerSwitchEngages = _steerSwitchEngages.Checked;
            s.UTurnRadius = _uturnRadius.Text.Trim();
            int to = _steerTakeOver.SelectedItemPosition;
            s.SteerTakeOver = to >= 0 && to < TakeOverCodes.Length ? TakeOverCodes[to] : "none";
            s.SteerTakeOverLimit = _steerTakeOverLimit.Text.Trim();
            int sw = _steerSwitch.SelectedItemPosition;
            s.SteerSwitch = sw >= 0 && sw < SteerSwitchCodes.Length ? SteerSwitchCodes[sw] : "none";
            s.DayColours = _colours.SelectedItemPosition == 1;
            s.AutoColours = _colours.SelectedItemPosition == 2;
            s.VehiclePicture = _chosenPicture.ToString();
            s.GuidanceBeeps = _beeps.Checked;
            s.BeepQuietCm = _beepQuiet.Text.Trim();
            s.AutoBackupEnabled = _autoBackup.Checked && !string.IsNullOrEmpty(s.AutoBackupFolder);
            if (s.RecordCoverage && !_recordCoverage.Checked) AppState.SetWorking(false); // switched off: stop and save
            s.RecordCoverage = _recordCoverage.Checked;
            s.ShowCoverage = _showCoverage.Checked;
            s.Save();
            AppState.Guidance.PassWidth = s.WorkingWidthMeters;
            AppState.Guidance.ToolWidth = s.ToolWidthMeters;
            AppState.Guidance.CoverageEnabled = s.RecordCoverage;
            AppState.Guidance.Vehicle = s.BuildVehicleGeometry();
            AppState.ApplySettings();
            AppState.Map.UrlTemplate = s.MapUrl;

            string key = s.ConnectionKey;
            if (key != _connectionKeyAtStart)
            {
                bool simChanged = s.UseSimulator != _simulatorAtStart;
                _connectionKeyAtStart = key;
                _simulatorAtStart = s.UseSimulator;
                if (AppState.IsConnected) Task.Run(AppState.Reconnect);
                // Ticking the simulator means "drive it now": connect without a trip to the Connect button.
                else if (simChanged && s.UseSimulator && HasBluetoothPermission()) AppState.Connect();
            }
        }

        private void LoadFields()
        {
            AppSettings s = AppState.Settings;
            _autoConnect.Checked = s.AutoConnect;
            _planterEnabled.Checked = s.PlanterEnabled;
            _planterSpacing.Text = s.PlanterRowSpacingCm;
            _planterTarget.Text = s.PlanterTarget;
            _startPlanter.Checked = s.StartWithPlanter;
            _workFollowsPlanter.Checked = s.WorkFollowsPlanter;
            _ntripEnabled.Checked = s.NtripEnabled;
            _host.Text = s.NtripHost;
            _port.Text = s.NtripPort;
            _mount.Text = s.NtripMount;
            _user.Text = s.NtripUser;
            _password.Text = s.NtripPassword;
            _gga.Text = s.NtripGgaSeconds;
            _rawLog.Checked = s.ShowRawLog;
            _recordCoverage.Checked = s.RecordCoverage;
            _showCoverage.Checked = s.ShowCoverage;
            _showCoverage.Enabled = s.RecordCoverage;
            _antHeight.Text = s.AntennaHeight;
            _antForward.Text = s.AntennaForward;
            _antRight.Text = s.AntennaRight;
            _wheelbase.Text = s.Wheelbase;
            _nudgeStep.Text = s.NudgeStepCm;
            _useSim.Checked = s.UseSimulator;
            _simLat.Text = s.SimLatitude;
            _simLon.Text = s.SimLongitude;
            _showMap.Checked = s.ShowMap;
            _mapUrl.Text = s.MapUrl;
            _mapAttribution.Text = s.MapAttribution;
            _mapMaxZoom.Text = s.MapMaxZoom;
            foreach (var kv in _alertBoxes) kv.Value.Checked = s.Alerts.Contains(kv.Key);
            _alertEdge.Text = s.AlertEdgeMeters;
            _alertOffLine.Text = s.AlertOffLineCm;
            _beeps.Checked = s.GuidanceBeeps;
            _beepQuiet.Text = s.BeepQuietCm;
            _autoBackup.Checked = s.AutoBackupEnabled;
            RenderAutoBackup();
            _headlandWidth.Text = s.HeadlandWidth;
            _tramTrack.Text = s.TramTrack;
            _autoHeadland.Checked = s.AutoHeadland;
            _steerEnabled.Checked = s.SteerEnabled;
            _steerGain.Text = s.SteerGain;
            _steerHighPwm.Text = s.SteerHighPwm;
            _steerMinPwm.Text = s.SteerMinPwm;
            _steerCounts.Text = s.SteerCountsPerDegree;
            _steerWasOffset.Text = s.SteerWasOffset;
            _steerAckermann.Text = s.SteerAckermann;
            _steerMaxAngle.Text = s.SteerMaxAngle;
            _steerMinSpeed.Text = s.SteerMinSpeed;
            _steerMaxSpeed.Text = s.SteerMaxSpeed;
            _steerMaxOffLine.Text = s.SteerMaxOffLine;
            _steerInvertWas.Checked = s.SteerInvertWas;
            _steerInvertMotor.Checked = s.SteerInvertMotor;
            _steerCytron.Checked = s.SteerCytron;
            _steerRequireRtk.Checked = s.SteerRequireRtk;
            _steerSwitchEngages.Checked = s.SteerSwitchEngages;
            _uturnRadius.Text = s.UTurnRadius;
            _steerTakeOver.SetSelection(System.Math.Max(0, System.Array.IndexOf(TakeOverCodes, s.SteerTakeOver)));
            _steerTakeOverLimit.Text = s.SteerTakeOverLimit;
            _steerSwitch.SetSelection(System.Math.Max(0, System.Array.IndexOf(SteerSwitchCodes, s.SteerSwitch)));
            Task.Run(() =>
            {
                long bytes = AppState.Map.DiskBytes();
                RunOnUiThread(() => _mapStatus.Text = string.Format(Inv, Tr.T("Saved on the tablet: {0:0.0} MB"), bytes / 1048576.0));
            });
        }

        /// <summary>The saved implements as buttons: tap to edit; "Use" puts one on the tractor.</summary>
        private void ShowImplements()
        {
            if (_implementList == null) return;
            // An implement may bring its own headland width: show it, so leaving Settings keeps it.
            if (_headlandWidth != null) _headlandWidth.Text = AppState.Settings.HeadlandWidth;
            _implementList.RemoveAllViews();
            string active = AppState.Implements.Active?.Id;
            foreach (Implement i in AppState.Implements.Implements)
            {
                Implement item = i;
                var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
                row.SetGravity(GravityFlags.CenterVertical);
                var text = new LinearLayout(this) { Orientation = Orientation.Vertical };
                TextView title = Ui.Text(this, 17, true);
                title.Text = (i.Id == active ? "▶ " : "") + i.Name;
                text.AddView(title);
                text.AddView(Ui.Hint(this, ImplementDialogs.Details(i)));
                text.Clickable = true;
                text.Click += (s, e) => ImplementDialogs.Edit(this, item, ShowImplements);
                row.AddView(text, Ui.Weight(1));
                if (i.Id != active)
                    row.AddView(Ui.Button(this, Tr.T("Use"), () =>
                    {
                        AppState.UseImplement(item);
                        ShowImplements();
                    }, 44));
                else
                {
                    TextView inUse = Ui.Hint(this, Tr.T("in use"));
                    inUse.SetPadding(Ui.Dp(this, 12), 0, Ui.Dp(this, 12), 0);
                    row.AddView(inUse);
                }
                _implementList.AddView(row, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { BottomMargin = Ui.Dp(this, 8) });
            }
        }

        // ---------------------------------------------------------------- planter monitor

        private CheckBox _planterEnabled, _startPlanter, _workFollowsPlanter;
        private EditText _planterSpacing, _planterTarget;
        private TextView _planterDevice, _planterStatus;
        private PlanterScanner _scanner;
        private const int PlanterPermissionRequest = 42;

        private void RenderPlanterStatus()
        {
            if (_planterDevice == null) return;
            AppSettings s = AppState.Settings;
            _planterDevice.Text = string.IsNullOrEmpty(s.PlanterAddress) ? Tr.T("No planter chosen") : Tr.F("Planter: {0}", s.PlanterName);
            string state = AppState.PlanterState;
            PlanterInfo info = AppState.PlanterInfo;
            PlanterStatus last = AppState.Planter.Last;
            if (!s.PlanterEnabled) _planterStatus.Text = Tr.T("Off");
            else if (state.Length == 0) _planterStatus.Text = Tr.T("Choose the planter first");
            else if (AppState.Planter.Fresh(DateTime.UtcNow) && last != null)
                _planterStatus.Text = Tr.F("Connected: {0} rows, {1:0.0} km/h", last.Rows.Count, last.SpeedKmh)
                    + (last.Simulation ? "   " + Tr.T("(planter simulation)") : "");
            else _planterStatus.Text = Tr.T(state) + (info != null && info.Rows > 0 ? "   " + Tr.F("{0} rows", info.Rows) : "");
        }

        /// <summary>Bluetooth LE scanning needs "nearby devices" (Android 12+) or location (older).</summary>
        private string[] MissingScanPermissions()
        {
            var wanted = new List<string>();
            if (OperatingSystem.IsAndroidVersionAtLeast(31))
            {
                if (CheckSelfPermission(global::Android.Manifest.Permission.BluetoothScan) != Permission.Granted) wanted.Add(global::Android.Manifest.Permission.BluetoothScan);
                if (CheckSelfPermission(global::Android.Manifest.Permission.BluetoothConnect) != Permission.Granted) wanted.Add(global::Android.Manifest.Permission.BluetoothConnect);
            }
            else if (CheckSelfPermission(global::Android.Manifest.Permission.AccessFineLocation) != Permission.Granted)
                wanted.Add(global::Android.Manifest.Permission.AccessFineLocation);
            return wanted.ToArray();
        }

        private void FindPlanter()
        {
            string[] missing = MissingScanPermissions();
            if (missing.Length > 0)
            {
                RequestPermissions(missing, PlanterPermissionRequest);
                return;
            }
            var found = new List<(string Address, string Name, int Rssi)>();
            var sheet = new Sheet(this, Tr.T("Searching for planters..."), Tr.T("Switch the planter monitor on; it shows here in a few seconds"));
            TextView status = sheet.Status(Tr.T("Searching..."));
            void Choose(string address, string name)
            {
                AppSettings st = AppState.Settings;
                st.PlanterAddress = address;
                st.PlanterName = name;
                st.PlanterEnabled = true;
                _planterEnabled.Checked = true;
                st.Save();
                AppState.ApplyPlanter();
                Toast.MakeText(this, Tr.F("Planter {0} chosen", name), ToastLength.Short).Show();
            }
            _scanner?.Stop();
            _scanner = new PlanterScanner(AppState.Adapter, (address, name, rssi) => RunOnUiThread(() =>
            {
                int at = found.FindIndex(f => f.Address == address);
                if (at >= 0) found[at] = (address, name, rssi);
                else found.Add((address, name, rssi));
                status.Text = Tr.F("Planters found: {0}", found.Count);
                sheet.ClearRows();
                foreach (var (fa, fn, fr) in found.OrderByDescending(f => f.Rssi))
                    sheet.Row(fn, Tr.F("signal {0} dBm", fr), () => Choose(fa, fn), null, null,
                        fa == AppState.Settings.PlanterAddress ? Tr.T("CHOSEN") : null);
            }));
            if (!_scanner.Start())
            {
                Toast.MakeText(this, Tr.T("Cannot search: switch Bluetooth on (on Android 11 and older also location)."), ToastLength.Long).Show();
                return;
            }
            sheet.Button(Tr.T("Close"), null, Sheet.Kind.Quiet);
            Dialog dialog = sheet.Show();
            dialog.DismissEvent += (s, e) => _scanner?.Stop();
            // Stop searching after 15 s to save battery; the list stays.
            new Handler(Looper.MainLooper).PostDelayed(() => _scanner?.Stop(), 15000);
        }

        public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
        {
            base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
            if (requestCode != PlanterPermissionRequest) return;
            if (MissingScanPermissions().Length == 0) FindPlanter();
            else Toast.MakeText(this, Tr.T("Without the Bluetooth permission the planter cannot be found."), ToastLength.Long).Show();
        }

        private void LoadPairedDevices()
        {
            _deviceAddresses.Clear();
            var names = new List<string>();
            BluetoothAdapter adapter = AppState.Adapter;

            if (adapter == null) names.Add(Tr.T("This tablet has no Bluetooth"));
            else if (!adapter.IsEnabled) names.Add(Tr.T("Bluetooth is off - turn it on and press Refresh"));
            else
            {
                try
                {
                    foreach (BluetoothDevice d in adapter.BondedDevices.OrderBy(d => d.Name ?? ""))
                    {
                        _deviceAddresses.Add(d.Address);
                        names.Add((string.IsNullOrEmpty(d.Name) ? Tr.T("(no name)") : d.Name) + "  " + d.Address);
                    }
                }
                catch (Java.Lang.SecurityException)
                {
                    names.Add(Tr.T("Allow 'Nearby devices' for Centriranje in Android settings"));
                }
                if (names.Count == 0) names.Add(Tr.T("No paired devices - press Pair..."));
            }

            var a = new ArrayAdapter<string>(this, global::Android.Resource.Layout.SimpleSpinnerItem, names);
            a.SetDropDownViewResource(global::Android.Resource.Layout.SimpleSpinnerDropDownItem);
            _devices.Adapter = a;
            int selected = _deviceAddresses.IndexOf(AppState.Settings.DeviceAddress);
            if (selected >= 0) _devices.SetSelection(selected);
        }

        // The background service (connectedDevice) needs the Bluetooth permission, also for the simulator.
        private bool HasBluetoothPermission()
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(31)) return true;
            return CheckSelfPermission(global::Android.Manifest.Permission.BluetoothConnect) == Permission.Granted;
        }

        // ---------------------------------------------------------------- AutoSteer

        private void BuildSteerSection(LinearLayout right)
        {
            InputTypes num = InputTypes.ClassNumber;
            InputTypes dec = InputTypes.ClassNumber | InputTypes.NumberFlagDecimal;
            right.AddView(Ui.Heading(this, Tr.T("AutoSteer")));
            _steerEnabled = new CheckBox(this) { Text = Tr.T("A steer module is fitted (show the AutoSteer button)") };
            right.AddView(_steerEnabled);
            right.AddView(Ui.Hint(this, Tr.T("The ESP32 steer module turns the steering wheel with a motor to the angle the tablet asks for. Keep your hands near the wheel: turning it switches AutoSteer off.")));
            _steerLive = Ui.Hint(this, "");
            right.AddView(_steerLive);
            right.AddView(Ui.Button(this, Tr.T("Wheels are straight now: set sensor zero"), ZeroWheelAngle, 48));

            _steerMaxOffLine = Ui.Field(this, right, Tr.T("Switch off further than this from the line (m)"), dec);
            _steerMinSpeed = Ui.Field(this, right, Tr.T("Minimum steering speed (km/h)"), dec);
            _steerMaxSpeed = Ui.Field(this, right, Tr.T("Maximum steering speed (km/h)"), dec);
            _steerMaxAngle = Ui.Field(this, right, Tr.T("Largest wheel angle (degrees)"), dec);
            _steerRequireRtk = new CheckBox(this) { Text = Tr.T("Steer only with RTK fix") };
            right.AddView(_steerRequireRtk);
            _uturnRadius = Ui.Field(this, right, Tr.T("Turning radius for the headland turn (m)"), dec);
            right.AddView(Ui.Hint(this, Tr.T("The turn needs a headland about one turning radius wide (more when the passes are closer than two radii). Turn on and pick the direction with the U-turn button on the driving screen.")));

            right.AddView(Ui.Hint(this, Tr.T("Motor and sensor (sent to the module, same meaning as in AgOpenGPS):")));
            _steerGain = Ui.Field(this, right, Tr.T("Proportional gain"), num);
            _steerHighPwm = Ui.Field(this, right, Tr.T("Maximum PWM (0-255)"), num);
            _steerMinPwm = Ui.Field(this, right, Tr.T("Minimum PWM (0-255)"), num);
            _steerCounts = Ui.Field(this, right, Tr.T("Sensor counts per degree"), num);
            _steerWasOffset = Ui.Field(this, right, Tr.T("Sensor zero (counts)"), num | InputTypes.NumberFlagSigned);
            _steerAckermann = Ui.Field(this, right, Tr.T("Ackermann (%, 100 = none)"), num);
            _steerInvertWas = new CheckBox(this) { Text = Tr.T("Invert the wheel angle sensor") };
            right.AddView(_steerInvertWas);
            _steerInvertMotor = new CheckBox(this) { Text = Tr.T("Invert the motor direction") };
            right.AddView(_steerInvertMotor);
            _steerCytron = new CheckBox(this) { Text = Tr.T("Cytron motor driver (PWM + direction); off = IBT-2") };
            right.AddView(_steerCytron);

            right.AddView(Ui.Hint(this, Tr.T("Steer switch on the module")));
            _steerSwitch = new Spinner(this);
            var a = new ArrayAdapter<string>(this, global::Android.Resource.Layout.SimpleSpinnerItem,
                new[] { Tr.T("None"), Tr.T("Toggle switch"), Tr.T("Push button") });
            a.SetDropDownViewResource(global::Android.Resource.Layout.SimpleSpinnerDropDownItem);
            _steerSwitch.Adapter = a;
            right.AddView(_steerSwitch);
            _steerSwitchEngages = new CheckBox(this) { Text = Tr.T("The switch also switches AutoSteer on") };
            right.AddView(_steerSwitchEngages);

            right.AddView(Ui.Hint(this, Tr.T("Hand on the wheel: how the module notices you turning the wheel")));
            _steerTakeOver = new Spinner(this);
            var t = new ArrayAdapter<string>(this, global::Android.Resource.Layout.SimpleSpinnerItem,
                new[] { Tr.T("Not fitted (steer switch or tablet only)"), Tr.T("Encoder pulses"), Tr.T("Motor current sensor") });
            t.SetDropDownViewResource(global::Android.Resource.Layout.SimpleSpinnerDropDownItem);
            _steerTakeOver.Adapter = t;
            right.AddView(_steerTakeOver);
            _steerTakeOverLimit = Ui.Field(this, right, Tr.T("Take-over limit (pulses, or current x10)"), num);
        }

        private void ZeroWheelAngle()
        {
            SaveFields(); // the typed counts and zero first
            if (AppState.ZeroWheelAngle())
            {
                _steerWasOffset.Text = AppState.Settings.SteerWasOffset;
                Toast.MakeText(this, Tr.T("Sensor zero set"), ToastLength.Short).Show();
            }
            else Toast.MakeText(this, Tr.T("No steer module: connect first"), ToastLength.Long).Show();
        }

        private void RenderSteerLive()
        {
            SteerFeedback fb = AppState.SteerFeedback;
            if (fb == null || (System.DateTime.UtcNow - fb.ReceivedUtc).TotalSeconds > 2)
                _steerLive.Text = Tr.T("Steer module: no messages");
            else
                _steerLive.Text = Tr.F("Steer module: wheel {0:+0.0;-0.0;0.0}°, PWM {1}, steer switch {2}",
                    fb.ActualAngle, fb.Pwm, fb.SteerSwitchHigh ? Tr.T("off") : Tr.T("on"));
        }

        // ---------------------------------------------------------------- diagnostics, 2 Hz

        private void Refresh()
        {
            if (!_refreshing) return;
            try { RenderStatus(); }
            finally { _ui.PostDelayed(Refresh, 500); }
        }

        private void RenderStatus()
        {
            RenderSteerLive();
            RenderPlanterStatus();
            LinkSnapshot snap = AppState.Link?.GetSnapshot();
            var sb = new StringBuilder();
            if (snap == null)
            {
                sb.Append(Tr.T("Bluetooth: not connected"));
            }
            else
            {
                sb.Append(Tr.F("{0}: {1} - {2}", AppState.Simulator != null ? "Simulator" : "Bluetooth", Tr.T(snap.State.ToString()), Tr.T(snap.Message)));
                if (snap.Connects > 1) sb.Append(Tr.F("  (reconnects: {0})", snap.Connects - 1));
                SessionStats st = snap.Session;
                if (st != null)
                {
                    GnssFix f = st.Latest;
                    sb.Append('\n').AppendFormat(Inv, Tr.T("Data: {0:0.0} Hz, {1}"), st.RateHz,
                        f == null ? Tr.T("no position yet") : f.Source == FixSource.Pgn ? Tr.T("AgOpenGPS PGN (bridge)") : Tr.T("NMEA (receiver)"));
                    if (f != null && f.HasPosition)
                        sb.Append('\n').AppendFormat(Inv, Tr.T("{0}  {1:0.0000000} {2:0.0000000}  sats {3}  HDOP {4:0.00}  age {5:0.0} s"),
                            Tr.T(GnssFix.FixQualityName(f.FixQuality)), f.Latitude, f.Longitude, f.Satellites, f.Hdop, f.AgeSeconds);
                    sb.Append('\n').AppendFormat(Inv,
                        Tr.T("In {0:N0} B   out {1:N0} B   NMEA ok {2:N0} / bad {3:N0}   PGN {4:N0}   skipped {5:N0} B"),
                        st.BytesIn, st.BytesOut, st.Sentences, st.BadSentences, st.PgnFrames, st.SkippedBytes);
                }
                NtripStatus n = snap.Ntrip;
                sb.Append('\n').Append("NTRIP: ");
                if (n == null) sb.Append(AppState.Settings.NtripEnabled ? Tr.T("not running (check settings)") : Tr.T("off"));
                else
                {
                    sb.Append(n.Headline);
                    if (n.Frames > 0) sb.AppendFormat(Inv, Tr.T(", {0} frames, last {1:0.0} s ago, {2:N0} B to receiver"), n.Frames, n.SecondsSinceLastFrame, snap.NtripBytesSent);
                    else if (!string.IsNullOrEmpty(n.Message)) sb.Append(" - ").Append(n.Message);
                }
            }
            _status.Text = sb.ToString();

            _raw.Visibility = _rawLog.Checked ? ViewStates.Visible : ViewStates.Gone;
            if (_rawLog.Checked) _raw.Text = string.Join("\n", AppState.RawLog.ToArray());
        }

        private void ChangeLanguage(string code)
        {
            if (code == AppState.Settings.Language) return; // the spinner reports its first selection too
            SaveFields();
            AppState.Settings.Language = code;
            AppState.Settings.Save();
            int before = Tr.Version;
            Tr.SetLanguage(code);
            if (Tr.Version != before) Recreate(); // rebuild this screen; the driving screen follows on return
        }

        // ---------------------------------------------------------------- backup

        private void SaveBackup()
        {
            SaveFields();
            DataBackup.Save(this);
        }

        private void PickBackup() => DataBackup.Pick(this);

        /// <summary>The vehicle pictures as big cards; tapping one chooses it.</summary>
        private void ChooseVehiclePicture()
        {
            var grid = new LinearLayout(this) { Orientation = Orientation.Vertical };
            grid.SetPadding(Dp(8), 0, Dp(8), Dp(8));
            Sheet sheet = new Sheet(this, Tr.T("Vehicle picture"), Tr.T("How the tractor is drawn on the map")).Wide().Content(grid);
            LinearLayout row = null;
            for (int i = 0; i < VehicleDrawer.All.Length; i++)
            {
                VehiclePicture p = VehicleDrawer.All[i];
                if (i % 3 == 0)
                {
                    row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
                    grid.AddView(row);
                }
                bool chosen = p == _chosenPicture;
                var card = new LinearLayout(this) { Orientation = Orientation.Vertical, Clickable = true };
                card.SetGravity(GravityFlags.CenterHorizontal);
                card.SetPadding(Dp(8), Dp(10), Dp(8), Dp(10));
                var bg = new global::Android.Graphics.Drawables.GradientDrawable();
                bg.SetColor(Color.ParseColor(chosen ? "#E8F5E9" : "#FFFFFF"));
                bg.SetStroke(Dp(chosen ? 3 : 1), Color.ParseColor(chosen ? "#2E7D32" : "#CFD8DC"));
                bg.SetCornerRadius(Dp(8));
                card.Background = bg;
                card.AddView(new VehiclePictureView(this, p), new LinearLayout.LayoutParams(Dp(120), Dp(120)));
                TextView name = Ui.Text(this, 15, chosen, "#212121");
                name.Text = Tr.T(VehicleDrawer.Name(p)) + (chosen ? " ✓" : "");
                name.Gravity = GravityFlags.Center;
                name.SetPadding(0, Dp(8), 0, 0);
                card.AddView(name);
                card.Click += (s, e) =>
                {
                    _chosenPicture = p;
                    _pictureTile.Picture = p;
                    _pictureName.Text = Tr.T(VehicleDrawer.Name(p));
                    AppState.Settings.VehiclePicture = p.ToString();
                    AppState.Settings.Save();
                    sheet.Close();
                };
                row.AddView(card, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1) { LeftMargin = Dp(6), RightMargin = Dp(6), BottomMargin = Dp(12) });
            }
            sheet.Button(Tr.T("Done"), null, Sheet.Kind.Quiet).Show();
        }

        private void PickAutoBackupFolder()
        {
            var intent = new Intent(Intent.ActionOpenDocumentTree);
            intent.AddFlags(ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission | ActivityFlags.GrantPersistableUriPermission);
            StartActivityForResult(intent, AutoBackup.PickFolderRequest);
        }

        private void RenderAutoBackup()
        {
            if (_autoBackupStatus == null) return;
            AppSettings s = AppState.Settings;
            string folder = AutoBackup.FolderName(s.AutoBackupFolder);
            _autoBackupStatus.Text = string.IsNullOrEmpty(folder) ? Tr.T("No folder chosen yet.")
                : !string.IsNullOrEmpty(s.AutoBackupError) ? Tr.F("Folder: {0}. The last automatic backup failed: {1}", folder, s.AutoBackupError)
                : s.AutoBackupLastUtc == DateTime.MinValue ? Tr.F("Folder: {0}. No automatic backup yet.", folder)
                : Tr.F("Folder: {0}. Last automatic backup: {1}", folder, s.AutoBackupLastUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", Inv));
        }

        protected override void OnActivityResult(int requestCode, Result resultCode, Intent data)
        {
            base.OnActivityResult(requestCode, resultCode, data);
            if (FileSaver.HandleResult(this, requestCode, resultCode, data)) return;
            if (AutoBackup.HandleResult(this, requestCode, resultCode, data))
            {
                _autoBackup.Checked = AppState.Settings.AutoBackupEnabled;
                RenderAutoBackup();
                _ui.PostDelayed(RenderAutoBackup, 3000); // the first backup runs in the background
                return;
            }
            DataBackup.HandleResult(this, requestCode, resultCode, data, () =>
            {
                _skipSave = true; // the fields on screen still hold the old values
                Recreate();
            });
        }

        // ---------------------------------------------------------------- map download

        /// <summary>Downloads zoom 14 to 19 for the open field's boundary (or 500 m around the tractor), plus 100 m.</summary>
        private void DownloadFieldMap()
        {
            if (_prefetch != null)
            {
                _prefetch.Cancel();
                return;
            }
            SaveFields();

            double south, west, north, east;
            Field field = AppState.Fields.Active;
            GnssFix fix = AppState.Guidance.GetSnapshot().Fix;
            if (field != null && field.HasBoundary)
            {
                south = field.Boundary.Min(p => p.Latitude); north = field.Boundary.Max(p => p.Latitude);
                west = field.Boundary.Min(p => p.Longitude); east = field.Boundary.Max(p => p.Longitude);
            }
            else if (fix != null && fix.HasPosition)
            {
                south = north = fix.Latitude;
                west = east = fix.Longitude;
                double m = 400;
                south -= m / 111132; north += m / 111132;
                double dl = m / (111320 * Math.Cos(fix.Latitude * Math.PI / 180));
                west -= dl; east += dl;
            }
            else
            {
                Toast.MakeText(this, Tr.T("Open a field with a boundary, or connect to get a position first"), ToastLength.Long).Show();
                return;
            }
            double margin = 100;
            south -= margin / 111132; north += margin / 111132;
            double dm = margin / (111320 * Math.Cos(south * Math.PI / 180));
            west -= dm; east += dm;

            var tiles = new List<TileId>();
            for (int z = 14; z <= AppState.Settings.MapMaxZoomLevel; z++) tiles.AddRange(MapTiles.TilesFor(south, west, north, east, z));
            if (tiles.Count > 3000)
            {
                Toast.MakeText(this, Tr.F("That area is too large ({0} tiles)", tiles.Count), ToastLength.Long).Show();
                return;
            }

            Sheet.Confirm(this, Tr.T("Download the map?"), string.Format(Inv, Tr.T("{0} map squares, about {1:0} MB. Best over Wi-Fi."), tiles.Count, tiles.Count * 0.02),
                Tr.T("Download"), () => StartPrefetch(tiles));
        }

        private void StartPrefetch(List<TileId> tiles)
        {
            _prefetch = new System.Threading.CancellationTokenSource();
            var ct = _prefetch.Token;
            _mapStatus.Text = Tr.T("Downloading... (press the button again to stop)");
            Task.Run(async () =>
            {
                int failed = await AppState.Map.PrefetchAsync(tiles,
                    (done, total) => RunOnUiThread(() => _mapStatus.Text = string.Format(Inv, Tr.T("Downloading {0} / {1}"), done, total)), ct);
                long bytes = AppState.Map.DiskBytes();
                RunOnUiThread(() =>
                {
                    _prefetch = null;
                    _mapStatus.Text = ct.IsCancellationRequested ? Tr.T("Download stopped")
                        : failed == 0 ? string.Format(Inv, Tr.T("Map ready. Saved on the tablet: {0:0.0} MB"), bytes / 1048576.0)
                        : string.Format(Inv, Tr.T("{0} squares failed (no internet?). Try again later."), failed);
                });
            });
        }

        private void ClearMapCache()
        {
            Sheet.Confirm(this, Tr.T("Delete the saved map?"), Tr.T("It is downloaded again when needed. Do this only when you want newer imagery."),
                Tr.T("Delete"), () =>
                {
                    AppState.Map.ClearDisk();
                    _mapStatus.Text = Tr.T("Saved on the tablet: 0.0 MB");
                }, danger: true);
        }

        // ---------------------------------------------------------------- layout

        private int Dp(float v) => Ui.Dp(this, v);

        // Sections of the screen: the chosen one is kept while the app runs (also across a language change).
        private static int _section;
        private readonly List<(string Name, LinearLayout Page, Button Button)> _sections = new List<(string, LinearLayout, Button)>();
        private ScrollView _pageScroll;

        private void ShowSection(int index)
        {
            _section = index;
            for (int i = 0; i < _sections.Count; i++)
            {
                var (_, pg, b) = _sections[i];
                bool on = i == index;
                pg.Visibility = on ? ViewStates.Visible : ViewStates.Gone;
                b.SetBackgroundColor(Color.ParseColor(on ? "#1565C0" : "#FAFAFA"));
                b.SetTextColor(on ? Color.White : Color.ParseColor("#212121"));
            }
            _pageScroll?.ScrollTo(0, 0);
        }

        private View BuildLayout()
        {
            var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
            root.SetBackgroundColor(Color.ParseColor("#37474F")); // shows behind the system bars

            // Title bar.
            var bar = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            bar.SetBackgroundColor(Color.ParseColor("#37474F"));
            bar.SetPadding(Dp(8), Dp(4), Dp(8), Dp(4));
            bar.SetGravity(GravityFlags.CenterVertical);
            bar.AddView(Ui.Button(this, Tr.T("< Back"), Finish, 48));
            TextView title = Ui.Text(this, 22, true, "#FFFFFF");
            title.Text = Tr.T("  Settings");
            bar.AddView(title);
            root.AddView(bar);

            // Settings in sections: a menu on the left, the chosen section on the right.
            var body = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            body.SetBackgroundColor(Color.ParseColor("#F2F2F2"));
            var menu = new LinearLayout(this) { Orientation = Orientation.Vertical };
            menu.SetPadding(Dp(8), Dp(8), Dp(8), Dp(8));
            var menuScroll = new ScrollView(this);
            menuScroll.SetBackgroundColor(Color.ParseColor("#E3E7EA"));
            menuScroll.AddView(menu);
            body.AddView(menuScroll, new LinearLayout.LayoutParams(Dp(220), ViewGroup.LayoutParams.MatchParent));
            var pages = new LinearLayout(this) { Orientation = Orientation.Vertical };
            pages.SetPadding(Dp(12), Dp(12), Dp(12), Dp(12));
            _pageScroll = new ScrollView(this);
            _pageScroll.AddView(pages);
            body.AddView(_pageScroll, Ui.Weight(1, ViewGroup.LayoutParams.MatchParent));
            _sections.Clear();

            // A section's page; the same name again continues the same page.
            LinearLayout Section(string name)
            {
                foreach (var sec in _sections) if (sec.Name == name) return sec.Page;
                LinearLayout pg = Ui.Card(this);
                pg.AddView(Ui.Heading(this, name));
                pages.AddView(pg, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
                int index = _sections.Count;
                Button b = Ui.Button(this, name, () => ShowSection(index), 52);
                b.Gravity = GravityFlags.CenterVertical | GravityFlags.Start;
                b.SetPadding(Dp(16), b.PaddingTop, Dp(10), b.PaddingBottom); // text away from the edge
                menu.AddView(b, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { BottomMargin = Dp(4) });
                _sections.Add((name, pg, b));
                return pg;
            }
            // The menu order.
            foreach (string name in new[] { "General", "Receiver", "NTRIP", "Planter monitor", "Implement", "Vehicle", "AutoSteer", "Headland", "Tramlines", "Map", "Sound alerts", "Simulator", "Backup", "Diagnostics" })
                Section(Tr.T(name));
            LinearLayout page;

            // Language first, labelled in both languages so it can be found in either.
            page = Section(Tr.T("General"));
            page.AddView(Ui.Heading(this, "Language / Jezik"));
            _language = new Spinner(this);
            var langAdapter = new ArrayAdapter<string>(this, global::Android.Resource.Layout.SimpleSpinnerItem,
                new[] { "System / Sustav", "English", "Hrvatski" });
            langAdapter.SetDropDownViewResource(global::Android.Resource.Layout.SimpleSpinnerDropDownItem);
            _language.Adapter = langAdapter;
            _language.SetSelection(Math.Max(0, Array.IndexOf(LanguageCodes, AppState.Settings.Language)), false);
            _language.ItemSelected += (s, e) => ChangeLanguage(LanguageCodes[e.Position]);
            page.AddView(_language);

            page.AddView(Ui.Heading(this, Tr.T("Colours")));
            _colours = new Spinner(this);
            var colourAdapter = new ArrayAdapter<string>(this, global::Android.Resource.Layout.SimpleSpinnerItem,
                new[] { Tr.T("Night (dark)"), Tr.T("Day (light, for bright sun)"), Tr.T("Automatic (by sunrise and sunset)") });
            colourAdapter.SetDropDownViewResource(global::Android.Resource.Layout.SimpleSpinnerDropDownItem);
            _colours.Adapter = colourAdapter;
            _colours.SetSelection(AppState.Settings.AutoColours ? 2 : AppState.Settings.DayColours ? 1 : 0, false);
            page.AddView(_colours);

            // Extra features that stay hidden until unlocked with a code (AutoSteer).
            page.AddView(Ui.Heading(this, Tr.T("Extra features")));
            if (AppState.Settings.AutoSteerUnlocked)
            {
                page.AddView(Ui.Hint(this, Tr.T("AutoSteer is unlocked on this tablet: see the AutoSteer section.")));
                page.AddView(Ui.Button(this, Tr.T("Lock AutoSteer again"), () =>
                    Sheet.Confirm(this, Tr.T("Lock AutoSteer again?"), Tr.T("It is switched off and hidden until the code is entered again. Its settings are kept."),
                        Tr.T("Lock"), () =>
                        {
                            SaveFields();
                            AppState.Settings.AutoSteerUnlocked = false;
                            AppState.Settings.SteerEnabled = false;
                            AppState.Settings.Save();
                            AppState.ApplySettings();
                            _skipSave = true;
                            Recreate();
                        })));
            }
            else
            {
                page.AddView(Ui.Hint(this, Tr.T("AutoSteer (the tractor steers itself, with a steer module) is hidden until it is unlocked with a code.")));
                page.AddView(Ui.Button(this, Tr.T("Unlock with a code..."), () =>
                    Sheet.AskText(this, Tr.T("Unlock code"), "", code =>
                    {
                        if (!FeatureLock.UnlocksAutoSteer(code))
                        {
                            Toast.MakeText(this, Tr.T("Wrong code"), ToastLength.Short).Show();
                            return;
                        }
                        SaveFields();
                        AppState.Settings.AutoSteerUnlocked = true;
                        AppState.Settings.Save();
                        Toast.MakeText(this, Tr.T("AutoSteer unlocked: set it up in the AutoSteer section"), ToastLength.Long).Show();
                        _skipSave = true;
                        Recreate();
                    })));
            }

            page = Section(Tr.T("Receiver"));
            _devices = new Spinner(this);
            page.AddView(_devices);
            var devButtons = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            devButtons.AddView(Ui.Button(this, Tr.T("Refresh"), LoadPairedDevices), Ui.Weight(1));
            devButtons.AddView(Ui.Button(this, Tr.T("Pair..."), () => StartActivity(new Intent(global::Android.Provider.Settings.ActionBluetoothSettings))), Ui.Weight(1));
            page.AddView(devButtons);
            _autoConnect = new CheckBox(this) { Text = Tr.T("Connect automatically when the app starts") };
            page.AddView(_autoConnect);

            page = Section(Tr.T("Implement"));
            page.AddView(Ui.Hint(this, Tr.T("Save each implement once with its width, overlap and position. Choose the one on the tractor here or with the Implement button on the Drive tab.")));
            _implementList = new LinearLayout(this) { Orientation = Orientation.Vertical };
            page.AddView(_implementList);
            page.AddView(Ui.Button(this, Tr.T("+ New implement"), () => ImplementDialogs.Edit(this, null, ShowImplements), 48));
            page.AddView(Ui.Hint(this, Tr.T("Guidance is for the antenna position.")));
            ShowImplements();

            page = Section(Tr.T("Vehicle"));
            page.AddView(Ui.Heading(this, Tr.T("Vehicle picture on the map")));
            // The picture in use, with its name; tapping opens the choice with big pictures.
            _chosenPicture = VehicleDrawer.Parse(AppState.Settings.VehiclePicture);
            var pictureRow = new LinearLayout(this) { Orientation = Orientation.Horizontal, Clickable = true };
            pictureRow.SetGravity(GravityFlags.CenterVertical);
            pictureRow.SetPadding(Dp(8), Dp(8), Dp(8), Dp(8));
            var rowBg = new global::Android.Graphics.Drawables.GradientDrawable();
            rowBg.SetColor(Color.White);
            rowBg.SetStroke(Dp(1), Color.ParseColor("#CFD8DC"));
            rowBg.SetCornerRadius(Dp(6));
            pictureRow.Background = rowBg;
            _pictureTile = new VehiclePictureView(this, _chosenPicture);
            pictureRow.AddView(_pictureTile, new LinearLayout.LayoutParams(Dp(64), Dp(64)) { RightMargin = Dp(14) });
            _pictureName = Ui.Text(this, 17, false, "#212121");
            _pictureName.Text = Tr.T(VehicleDrawer.Name(_chosenPicture));
            pictureRow.AddView(_pictureName, Ui.Weight(1));
            TextView change = Ui.Text(this, 15, true, "#00796B");
            change.Text = Tr.T("Change ›");
            pictureRow.AddView(change);
            pictureRow.Click += (s, e) => ChooseVehiclePicture();
            page.AddView(pictureRow, new LinearLayout.LayoutParams(Dp(460), ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(6) });
            page.AddView(Ui.Hint(this, Tr.T("\"Tractor and implement\" draws the implement at its real width and place, from the implement settings.")));
            page.AddView(Ui.Heading(this, Tr.T("Antenna")));
            page.AddView(Ui.Hint(this, Tr.T("Metres. Measure from the middle of the rear axle. Left / behind = negative.")));
            InputTypes signed = InputTypes.ClassNumber | InputTypes.NumberFlagDecimal | InputTypes.NumberFlagSigned;
            _antHeight = Ui.Field(this, page, Tr.T("Antenna height above ground (corrects tilt on slopes; needs roll from the receiver)"), signed);
            _antForward = Ui.Field(this, page, Tr.T("Antenna ahead of the rear axle"), signed);
            _antRight = Ui.Field(this, page, Tr.T("Antenna right of the centre line"), signed);
            _wheelbase = Ui.Field(this, page, Tr.T("Wheelbase (simulator and steering)"), InputTypes.ClassNumber | InputTypes.NumberFlagDecimal);
            page.AddView(Ui.Hint(this, Tr.T("Guidance follows the implement's centre line; the worked area is painted where the implement works. Where the implement sits is set per implement (Implement section).")));
            _nudgeStep = Ui.Field(this, page, Tr.T("Nudge step (cm)"), InputTypes.ClassNumber | InputTypes.NumberFlagDecimal);

            page = Section(Tr.T("Headland"));
            _headlandWidth = Ui.Field(this, page, Tr.T("Headland width (m, 0 = no headland)"), InputTypes.ClassNumber | InputTypes.NumberFlagDecimal);
            page.AddView(Ui.Hint(this, Tr.T("A strip of this width along the field boundary, drawn as a dashed line. Usually a multiple of the implement width.")));
            _autoHeadland = new CheckBox(this) { Text = Tr.T("Work off in the headland, on again in the main part") };
            page.AddView(_autoHeadland);
            page.AddView(Ui.Hint(this, Tr.T("Only after you switched Work on yourself; switching it off by hand ends the automatic until the next Work: ON.")));

            page = Section(Tr.T("Tramlines"));
            _tramTrack = Ui.Field(this, page, Tr.T("Sprayer wheel spacing (m)"), InputTypes.ClassNumber | InputTypes.NumberFlagDecimal);
            page.AddView(Ui.Hint(this, Tr.T("How far apart the two wheel tracks of a tramline are drawn. Tramlines are set per line: Lines tab, Lines..., the line's ⋮ menu.")));

            // AutoSteer: built always (its fields are saved), shown only once unlocked with the code.
            page = Section(Tr.T("AutoSteer"));
            BuildSteerSection(page);
            foreach (var sec in _sections)
                if (sec.Name == Tr.T("AutoSteer") && !AppState.Settings.AutoSteerUnlocked) sec.Button.Visibility = ViewStates.Gone;

            page = Section(Tr.T("Sound alerts"));
            page.AddView(Ui.Hint(this, Tr.T("Each alert sounds once per event, on the alarm channel (also with the tablet on silent).")));
            void AlertBox(AlertKind kind, string text)
            {
                var cb = new CheckBox(this) { Text = Tr.T(text) };
                _alertBoxes[kind] = cb;
                page.AddView(cb);
            }
            AlertBox(AlertKind.FieldEdge, "Field edge ahead");
            AlertBox(AlertKind.HeadlandAhead, "Headland ahead");
            AlertBox(AlertKind.MarkerAhead, "Field marker ahead (stone, wet spot...)");
            AlertBox(AlertKind.RowAlarm, "Planter row turns red (no seed, blocked...)");
            _alertEdge = Ui.Field(this, page, Tr.T("Warn this far from the edge (m)"), InputTypes.ClassNumber | InputTypes.NumberFlagDecimal);
            AlertBox(AlertKind.LeftField, "Left the field");
            AlertBox(AlertKind.RtkLost, "RTK Fix lost");
            AlertBox(AlertKind.RtkBack, "RTK Fix is back");
            AlertBox(AlertKind.CorrectionsStopped, "NTRIP corrections stopped (15 s)");
            AlertBox(AlertKind.LinkLost, "Connection to the receiver lost");
            AlertBox(AlertKind.OffLine, "Off the line");
            _alertOffLine = Ui.Field(this, page, Tr.T("Off the line after (cm, for 2 s, when moving)"), InputTypes.ClassNumber | InputTypes.NumberFlagDecimal);
            page.AddView(Ui.Heading(this, Tr.T("Steering by ear")));
            _beeps = new CheckBox(this) { Text = Tr.T("Guidance beeps: faster the further off the line") };
            page.AddView(_beeps);
            page.AddView(Ui.Hint(this, Tr.T("High tone: steer right. Low tone: steer left. Only with RTK Fix and when moving; quiet when far off (changing passes). Loudness: the tablet's media volume.")));
            _beepQuiet = Ui.Field(this, page, Tr.T("Quiet within (cm of the line)"), InputTypes.ClassNumber | InputTypes.NumberFlagDecimal);
            page.AddView(Ui.Button(this, Tr.T("Test sound"), () =>
            {
                AppState.Sounds.Play(AlertKind.RtkLost);
                Toast.MakeText(this, Tr.T("Too quiet? Turn up the alarm volume of the tablet."), ToastLength.Long).Show();
            }));

            page = Section(Tr.T("Map"));
            page.AddView(Ui.Heading(this, Tr.T("Worked area")));
            _recordCoverage = new CheckBox(this) { Text = Tr.T("Record worked area (Work button, statistics)") };
            page.AddView(_recordCoverage);
            _showCoverage = new CheckBox(this) { Text = Tr.T("Show worked area on the map") };
            page.AddView(_showCoverage);
            _recordCoverage.CheckedChange += (s, e) => _showCoverage.Enabled = e.IsChecked;
            page.AddView(Ui.Hint(this, Tr.T("Recording uses very little; on a slow tablet hide it from the map first.")));

            page = Section(Tr.T("Diagnostics"));
            _status = Ui.Text(this, 14);
            page.AddView(_status);
            _rawLog = new CheckBox(this) { Text = Tr.T("Show raw NMEA") };
            page.AddView(_rawLog);
            _raw = Ui.Text(this, 12);
            _raw.Typeface = Typeface.Monospace;
            page.AddView(_raw);

            page = Section(Tr.T("Planter monitor"));
            page.AddView(Ui.Hint(this, Tr.T("A SeedControl planter monitor sends the state of each row over Bluetooth LE, next to the receiver's connection. The driving screen then shows one light per row.")));
            _planterEnabled = new CheckBox(this) { Text = Tr.T("Show the planter rows (planter monitor on)") };
            page.AddView(_planterEnabled);
            _planterDevice = Ui.Text(this, 16, true);
            page.AddView(_planterDevice);
            page.AddView(Ui.Button(this, Tr.T("Find planter..."), FindPlanter, 48));
            _planterStatus = Ui.Hint(this, "");
            page.AddView(_planterStatus);
            page.AddView(Ui.Hint(this, Tr.T("The planter is remembered and connected again by itself. A short sound when a row turns red can be switched off under Sound alerts.")));
            _workFollowsPlanter = new CheckBox(this) { Text = Tr.T("Work follows the planter") };
            page.AddView(_workFollowsPlanter);
            page.AddView(Ui.Hint(this, Tr.T("Work switches on while the planter is lowered and moving, and off when it is raised or standing. Tapping Work by hand pauses this until the planter is raised and lowered again. Without a message from the planter, Work stays as it is.")));
            page.AddView(Ui.Heading(this, Tr.T("Planting statistics")));
            _planterSpacing = Ui.Field(this, page, Tr.T("Row spacing, cm (seed drill: section width; empty = from the planter, else 70)"), InputTypes.ClassNumber | InputTypes.NumberFlagDecimal);
            _planterTarget = Ui.Field(this, page, Tr.T("Target seeds per hectare (empty = none: rows are compared with each other)"), InputTypes.ClassNumber);
            page.AddView(Ui.Heading(this, Tr.T("Planter screen")));
            page.AddView(Ui.Hint(this, Tr.T("Only the planter: big row cards and the statistics, no map, no receiver needed. Open it from ☰ Menu on the driving screen.")));
            _startPlanter = new CheckBox(this) { Text = Tr.T("Open the app with the planter screen") };
            page.AddView(_startPlanter);
            page.AddView(Ui.Button(this, Tr.T("Open the planter screen"), () =>
            {
                SaveFields();
                AppState.Settings.Save();
                AppState.ApplyPlanter();
                StartActivity(new Intent(this, typeof(PlanterActivity)));
            }, 48));

            page = Section(Tr.T("NTRIP"));
            _ntripEnabled = new CheckBox(this) { Text = Tr.T("Send NTRIP corrections to the receiver over Bluetooth") };
            page.AddView(_ntripEnabled);
            page.AddView(Ui.Hint(this, Tr.T("Turn off if the Raspberry Pi or receiver gets corrections itself.")));
            _host = Ui.Field(this, page, Tr.T("Caster host"), InputTypes.ClassText | InputTypes.TextVariationUri);
            _port = Ui.Field(this, page, "Port", InputTypes.ClassNumber);
            _mount = Ui.Field(this, page, "Mountpoint", InputTypes.ClassText);
            _user = Ui.Field(this, page, Tr.T("User"), InputTypes.ClassText);
            _password = Ui.Field(this, page, Tr.T("Password"), InputTypes.ClassText | InputTypes.TextVariationPassword);
            _gga = Ui.Field(this, page, Tr.T("Send GGA every (s, 0 = once)"), InputTypes.ClassNumber);
            page.AddView(Ui.Hint(this, Tr.T("Changes apply when you leave this screen; a running connection reconnects.")));

            page = Section(Tr.T("Simulator"));
            _useSim = new CheckBox(this) { Text = Tr.T("Use the simulator instead of the receiver") };
            page.AddView(_useSim);
            page.AddView(Ui.Hint(this, Tr.T("A virtual tractor with RTK fix, to try everything at home. Speed and steering on the driving screen.")));
            _simLat = Ui.Field(this, page, Tr.T("Start latitude (empty = open field or last position)"), InputTypes.ClassNumber | InputTypes.NumberFlagDecimal | InputTypes.NumberFlagSigned);
            _simLon = Ui.Field(this, page, Tr.T("Start longitude"), InputTypes.ClassNumber | InputTypes.NumberFlagDecimal | InputTypes.NumberFlagSigned);

            page = Section(Tr.T("Map"));
            page.AddView(Ui.Heading(this, Tr.T("Satellite map")));
            _showMap = new CheckBox(this) { Text = Tr.T("Show the satellite map") };
            page.AddView(_showMap);
            page.AddView(Ui.Hint(this, Tr.T("Each map square is downloaded once and kept on the tablet; it works without internet afterwards.")));
            var mapButtons = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            mapButtons.AddView(Ui.Button(this, Tr.T("Download map for the open field"), DownloadFieldMap), Ui.Weight(2));
            mapButtons.AddView(Ui.Button(this, Tr.T("Clear map cache"), ClearMapCache), Ui.Weight(1));
            page.AddView(mapButtons);
            _mapStatus = Ui.Hint(this, "");
            page.AddView(_mapStatus);
            _mapUrl = Ui.Field(this, page, Tr.T("Map source (tile URL with {z} {x} {y})"), InputTypes.ClassText | InputTypes.TextVariationUri);
            _mapAttribution = Ui.Field(this, page, Tr.T("Attribution shown on the map"), InputTypes.ClassText);
            _mapMaxZoom = Ui.Field(this, page, Tr.T("Most detailed zoom to download (10-22, default 19)"), InputTypes.ClassNumber);
            page.AddView(Ui.Hint(this, Tr.T("If close-up imagery is missing or grey in your area, try 18 or 17. Closer than this, the map is enlarged.")));
            page.AddView(Ui.Hint(this, Tr.T("Default: Esri World Imagery, free with attribution. Check the source's terms, especially for commercial use.")));

            page = Section(Tr.T("Backup"));
            page.AddView(Ui.Hint(this, Tr.T("One file with everything: all settings, fields, lines, jobs, tracks and worked areas, to move to another tablet (also under Records → Data). Contains the NTRIP password: keep it private.")));
            var backup = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            backup.AddView(Ui.Button(this, Tr.T("Save backup"), SaveBackup), Ui.Weight(1));
            backup.AddView(Ui.Button(this, Tr.T("Restore backup"), PickBackup), Ui.Weight(1));
            page.AddView(backup);

            page.AddView(Ui.Heading(this, Tr.T("Automatic backup")));
            _autoBackup = new CheckBox(this) { Text = Tr.T("Back up by itself: every day and after each job") };
            _autoBackup.CheckedChange += (s, e) =>
            {
                if (e.IsChecked && string.IsNullOrEmpty(AppState.Settings.AutoBackupFolder)) PickAutoBackupFolder();
            };
            page.AddView(_autoBackup);
            page.AddView(Ui.Hint(this, Tr.T("Into a folder you choose on the tablet (e.g. Documents/Centriranje). It stays when the app is uninstalled. The newest 10 are kept.")));
            page.AddView(Ui.Button(this, Tr.T("Choose the folder..."), PickAutoBackupFolder));
            _autoBackupStatus = Ui.Hint(this, "");
            page.AddView(_autoBackupStatus);

            root.AddView(body, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1));
            ShowSection(Math.Min(_section, _sections.Count - 1));
            return root;
        }
    }
}
