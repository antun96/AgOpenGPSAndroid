using System;
using System.Collections.Generic;
using System.Globalization;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Views;
using Android.Widget;
using AgOpenGPS.Mobile.Core;

namespace AgOpenGPS.Droid
{
    /// <summary>How the planting figures are written on screen.</summary>
    public static class PlanterFormat
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>Seeds per hectare with a space between thousands ("71 400"); "–" when unknown.</summary>
        public static string Population(double v) =>
            double.IsNaN(v) ? "–" : Math.Round(v / 100.0) * 100 >= 1000 ? (Math.Round(v / 100.0) * 100).ToString("#,0", Inv).Replace(",", " ") : Math.Round(v).ToString(Inv);

        /// <summary>Seeds per hectare in thousands, short for under a light ("20.6k"); "" when unknown.</summary>
        public static string Thousands(double v) => double.IsNaN(v) ? "" : (v / 1000.0).ToString(v >= 100000 ? "0" : "0.0", Inv) + "k";

        public static string Percent(double v) => double.IsNaN(v) ? "–" : v.ToString("0.0", Inv) + " %";
        public static string Cm(double v) => double.IsNaN(v) ? "–" : v.ToString("0.0", Inv) + " cm";
        public static string Hectares(double v) => double.IsNaN(v) ? "–" : v.ToString(v < 100 ? "0.00" : "0.0", Inv) + " ha";
        /// <summary>A small area in m², from 1000 m² in hectares.</summary>
        public static string Area(double m2) => m2 < 1000 ? Math.Round(m2).ToString("0", Inv) + " m²" : Hectares(m2 / 10000.0);
        public static string Speed(double v) => double.IsNaN(v) ? "–" : v.ToString("0.0", Inv) + " km/h";
        public static string Rate(double v) => double.IsNaN(v) ? "–" : v.ToString("0.0", Inv) + " ha/h";

        /// <summary>A small figure tile: big value, small caption under it.</summary>
        public static LinearLayout Tile(Context c, out TextView value, out TextView caption, float valueSp, string background)
        {
            var t = new LinearLayout(c) { Orientation = Orientation.Vertical };
            var bg = new GradientDrawable();
            bg.SetColor(Color.ParseColor(background));
            bg.SetCornerRadius(Ui.Dp(c, 8));
            t.Background = bg;
            t.SetPadding(Ui.Dp(c, 12), Ui.Dp(c, 8), Ui.Dp(c, 12), Ui.Dp(c, 8));
            value = Ui.Text(c, valueSp, true);
            caption = Ui.Text(c, 13, false, "#546E7A");
            t.AddView(value);
            t.AddView(caption);
            return t;
        }

        public const string OffColour = "#E65100";
    }

    /// <summary>
    /// The planting statistics card at the side of the map (option A): average seeds per hectare,
    /// singulation, area and work rate, then a table with one line per row. Values that are off
    /// are orange. Closed with its ✕.
    /// </summary>
    public sealed class PlanterStatsPanel : LinearLayout
    {
        private readonly TextView _pop, _popCap, _sing, _singCap, _area, _areaCap, _rate, _rateCap, _foot, _problems;
        private readonly LinearLayout _table;
        private readonly List<TextView[]> _cells = new List<TextView[]>();

        public event Action Closed;

        private readonly bool _compact;

        /// <param name="compact">In the narrow side panel: smaller text, no ✕ (it is a tab there).</param>
        public PlanterStatsPanel(Context c, bool compact = false) : base(c)
        {
            _compact = compact;
            Orientation = Orientation.Vertical;
            var bg = new GradientDrawable();
            bg.SetColor(Color.White);
            bg.SetCornerRadius(Ui.Dp(c, 10));
            Background = bg;
            Elevation = Ui.Dp(c, 8);
            SetPadding(Ui.Dp(c, 14), Ui.Dp(c, 10), Ui.Dp(c, 14), Ui.Dp(c, 12));

            var header = new LinearLayout(c) { Orientation = Orientation.Horizontal };
            header.SetGravity(GravityFlags.CenterVertical);
            TextView title = Ui.Text(c, compact ? 17 : 19, true);
            title.Text = Tr.T("Planting statistics");
            header.AddView(title, Ui.Weight(1));
            if (!compact)
            {
                Button close = Ui.Button(c, "✕", () => Closed?.Invoke(), 40);
                header.AddView(close, new LayoutParams(Ui.Dp(c, 48), Ui.Dp(c, 44)));
            }
            AddView(header);
            if (compact) SetPadding(Ui.Dp(c, 10), Ui.Dp(c, 8), Ui.Dp(c, 10), Ui.Dp(c, 10));

            var grid1 = new LinearLayout(c) { Orientation = Orientation.Horizontal };
            var grid2 = new LinearLayout(c) { Orientation = Orientation.Horizontal };
            LayoutParams Cell(bool left) => new LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1) { RightMargin = left ? Ui.Dp(c, 8) : 0, TopMargin = Ui.Dp(c, 8) };
            float big = compact ? 19 : 22;
            grid1.AddView(PlanterFormat.Tile(c, out _pop, out _popCap, big, "#ECEFF1"), Cell(true));
            grid1.AddView(PlanterFormat.Tile(c, out _sing, out _singCap, big, "#ECEFF1"), Cell(false));
            grid2.AddView(PlanterFormat.Tile(c, out _area, out _areaCap, big, "#ECEFF1"), Cell(true));
            grid2.AddView(PlanterFormat.Tile(c, out _rate, out _rateCap, big, "#ECEFF1"), Cell(false));
            AddView(grid1);
            AddView(grid2);

            _problems = Ui.Text(c, 14, true, "#B71C1C");
            _problems.SetPadding(0, Ui.Dp(c, 8), 0, 0);
            AddView(_problems);

            _table = new LinearLayout(c) { Orientation = Orientation.Vertical };
            _table.SetPadding(0, Ui.Dp(c, 10), 0, 0);
            AddView(_table);
            _foot = Ui.Text(c, 12, false, "#546E7A");
            _foot.SetPadding(0, Ui.Dp(c, 8), 0, 0);
            AddView(_foot);
        }

        private TextView[] TableLine(bool header)
        {
            var line = new LinearLayout(Context) { Orientation = Orientation.Horizontal };
            line.SetPadding(0, Ui.Dp(Context, header ? 2 : 5), 0, Ui.Dp(Context, header ? 2 : 5));
            float[] weights = { 0.6f, 1.1f, 1.3f, 1f, 1f };
            var cells = new TextView[5];
            for (int i = 0; i < 5; i++)
            {
                TextView t = Ui.Text(Context, header ? (_compact ? 11 : 12) : (_compact ? 13 : 15), false, header ? "#546E7A" : "#212121");
                t.SetSingleLine(true);
                t.Ellipsize = global::Android.Text.TextUtils.TruncateAt.End;
                t.Gravity = i == 0 ? GravityFlags.Start : GravityFlags.End;
                line.AddView(t, new LayoutParams(0, ViewGroup.LayoutParams.WrapContent, weights[i]));
                cells[i] = t;
            }
            if (!header)
            {
                var rule = new View(Context);
                rule.SetBackgroundColor(Color.ParseColor("#ECEFF1"));
                _table.AddView(rule, new LayoutParams(ViewGroup.LayoutParams.MatchParent, Ui.Dp(Context, 1)));
            }
            _table.AddView(line);
            return cells;
        }

        /// <param name="alarmM2">Ground on this field's map where a row was red (not sown properly), m².</param>
        /// <param name="warnM2">Ground where a row was yellow, m².</param>
        public void Show(PlanterSummary s, bool fresh, double alarmM2 = 0, double warnM2 = 0)
        {
            _problems.Text = alarmM2 <= 0 && warnM2 <= 0 ? ""
                : Tr.F("On the map: {0} not sown properly (red), {1} with warnings (yellow)", PlanterFormat.Area(alarmM2), PlanterFormat.Area(warnM2));
            _problems.Visibility = _problems.Text.Length > 0 ? ViewStates.Visible : ViewStates.Gone;
            _pop.Text = PlanterFormat.Population(s.SeedsPerHa);
            _popCap.Text = s.TargetSeedsPerHa > 0 ? Tr.F("seeds/ha (target {0})", PlanterFormat.Population(s.TargetSeedsPerHa)) : Tr.T("seeds/ha");
            _sing.Text = PlanterFormat.Percent(s.SingulationPercent);
            _singCap.Text = Tr.T("singulation");
            _area.Text = PlanterFormat.Hectares(s.TripHectares);
            _areaCap.Text = double.IsNaN(s.PlanterTotalHectares) ? Tr.T("sown (trip)") : Tr.F("sown (trip) · planter total {0}", PlanterFormat.Hectares(s.PlanterTotalHectares));
            _rate.Text = PlanterFormat.Rate(s.WorkRateHaPerHour);
            _rateCap.Text = Tr.F("work rate · {0}", PlanterFormat.Speed(s.SpeedKmh));

            if (_cells.Count != s.Rows.Count + 1)
            {
                _table.RemoveAllViews();
                _cells.Clear();
                TextView[] h = TableLine(true);
                h[0].Text = Tr.T("Row");
                h[1].Text = Tr.T("Spacing");
                h[2].Text = Tr.T("Seeds/ha");
                h[3].Text = Tr.T("Misses");
                h[4].Text = Tr.T("Doubles");
                _cells.Add(h);
                for (int i = 0; i < s.Rows.Count; i++) _cells.Add(TableLine(false));
            }
            for (int i = 0; i < s.Rows.Count; i++)
            {
                RowStats r = s.Rows[i];
                TextView[] c = _cells[i + 1];
                c[0].Text = (i + 1).ToString(CultureInfo.InvariantCulture);
                Set(c[1], PlanterFormat.Cm(r.SpacingCm), r.PopulationOff);
                Set(c[2], PlanterFormat.Population(r.SeedsPerHa), r.PopulationOff);
                Set(c[3], PlanterFormat.Percent(r.MissesPercent), r.MissesHigh);
                Set(c[4], PlanterFormat.Percent(r.DoublesPercent), r.DoublesHigh);
            }
            _foot.Text = !fresh ? Tr.T("Planter: no connection")
                : Tr.T("Averages over the last 100 m of each row. Orange: off the target (or the other rows) by more than 10 %, or over 5 % misses or doubles.");
        }

        private static void Set(TextView t, string text, bool off)
        {
            t.Text = text;
            t.SetTextColor(Color.ParseColor(off ? PlanterFormat.OffColour : "#212121"));
            t.SetTypeface(null, off ? TypefaceStyle.Bold : TypefaceStyle.Normal);
        }
    }

    /// <summary>
    /// The planter screen (option B): only the planter, no map and no receiver needed. One big card
    /// per row with its colour and figures, then the totals. Speed, distance and area come from the
    /// planter itself. Alarms sound as on the driving screen.
    /// </summary>
    [Activity(Label = "Planter", Theme = "@android:style/Theme.Material.Light.NoActionBar", LaunchMode = LaunchMode.SingleTop,
        ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout
            | ConfigChanges.SmallestScreenSize | ConfigChanges.KeyboardHidden | ConfigChanges.Keyboard)]
    public class PlanterActivity : Activity
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        /// <summary>Opened as the app's first screen (no driving screen behind it).</summary>
        public const string ExtraStart = "start";

        private readonly Handler _ui = new Handler(Looper.MainLooper);
        private bool _running;
        private TextView _status, _alert, _hint;
        private LinearLayout _rowsBox;
        private readonly List<(LinearLayout Card, TextView Head, TextView Why, TextView Pop, TextView More)> _cards = new List<(LinearLayout, TextView, TextView, TextView, TextView)>();
        private TextView _pop, _popCap, _sing, _singCap, _speed, _speedCap, _trip, _tripCap;
        private DateTime _shownAlertUtc;

        private int Dp(float v) => Ui.Dp(this, v);

        protected override void OnCreate(Bundle savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            AppState.Init(this);
            AppState.ApplyPlanter();
            Window.AddFlags(WindowManagerFlags.KeepScreenOn);
            SetContentView(Ui.KeepClearOfSystemBars(Build()));
        }

        private View Build()
        {
            var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
            root.SetBackgroundColor(Color.ParseColor("#37474F"));

            var bar = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            bar.SetPadding(Dp(8), Dp(4), Dp(8), Dp(4));
            bar.SetGravity(GravityFlags.CenterVertical);
            bar.AddView(Ui.Button(this, Tr.T("Map"), OpenMap, 48));
            TextView title = Ui.Text(this, 20, true, "#FFFFFF");
            title.Text = "  " + Tr.T("Planter");
            bar.AddView(title);
            _status = Ui.Text(this, 15, false, "#FFFFFF");
            _status.SetPadding(Dp(12), Dp(4), Dp(12), Dp(4));
            bar.AddView(_status, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent) { LeftMargin = Dp(14) });
            // A spacer must have a fixed height: a bare View with "wrap content" takes all the height it is offered.
            bar.AddView(new View(this), new LinearLayout.LayoutParams(0, 1, 1));
            bar.AddView(Ui.Button(this, Tr.T("Reset trip"), ResetTrip, 48));
            bar.AddView(Ui.Button(this, Tr.T("Settings"), () => StartActivity(new Intent(this, typeof(SettingsActivity))), 48),
                new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent) { LeftMargin = Dp(6) });
            root.AddView(bar);

            var page = new LinearLayout(this) { Orientation = Orientation.Vertical };
            page.SetBackgroundColor(Color.ParseColor("#F5F5F5"));
            page.SetPadding(Dp(12), Dp(10), Dp(12), Dp(12));

            _alert = Ui.Text(this, 18, true, "#FFFFFF");
            _alert.SetBackgroundColor(Color.ParseColor("#E53935"));
            _alert.SetPadding(Dp(14), Dp(8), Dp(14), Dp(8));
            _alert.Visibility = ViewStates.Gone;
            page.AddView(_alert, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { BottomMargin = Dp(8) });

            _rowsBox = new LinearLayout(this) { Orientation = Orientation.Vertical };
            page.AddView(_rowsBox);

            var tiles = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            LinearLayout.LayoutParams T(bool last) => new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1) { RightMargin = last ? 0 : Dp(10), TopMargin = Dp(10) };
            tiles.AddView(PlanterFormat.Tile(this, out _pop, out _popCap, 32, "#FFFFFF"), T(false));
            tiles.AddView(PlanterFormat.Tile(this, out _sing, out _singCap, 32, "#FFFFFF"), T(false));
            tiles.AddView(PlanterFormat.Tile(this, out _speed, out _speedCap, 32, "#FFFFFF"), T(false));
            tiles.AddView(PlanterFormat.Tile(this, out _trip, out _tripCap, 32, "#FFFFFF"), T(true));
            page.AddView(tiles);

            _hint = Ui.Text(this, 14, false, "#546E7A");
            _hint.SetPadding(Dp(2), Dp(12), Dp(2), 0);
            page.AddView(_hint);

            var scroll = new ScrollView(this) { FillViewport = true };
            scroll.AddView(page);
            root.AddView(scroll, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1)); // the rest of the height
            return root;
        }

        private void OpenMap()
        {
            var i = new Intent(this, typeof(MainActivity));
            i.AddFlags(ActivityFlags.ClearTop | ActivityFlags.SingleTop);
            StartActivity(i);
            Finish();
        }

        private void ResetTrip()
        {
            Sheet.Confirm(this, Tr.T("Reset the trip?"), Tr.T("The sown area of the trip starts again from 0. The planter's own total stays."),
                Tr.T("Reset"), () =>
                {
                    AppState.Planter.Stats.ResetTrip();
                    AppState.SavePlanterTrip();
                    Render();
                });
        }

        private void BuildCards(int n)
        {
            _rowsBox.RemoveAllViews();
            _cards.Clear();
            int perLine = n <= 8 ? n : (n + 1) / 2;
            LinearLayout line = null;
            for (int i = 0; i < n; i++)
            {
                if (i % perLine == 0)
                {
                    line = new LinearLayout(this) { Orientation = Orientation.Horizontal };
                    _rowsBox.AddView(line, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { BottomMargin = Dp(10) });
                }
                var card = new LinearLayout(this) { Orientation = Orientation.Vertical };
                var bg = new GradientDrawable();
                bg.SetColor(Color.White);
                bg.SetCornerRadius(Dp(12));
                card.Background = bg;
                card.Elevation = Dp(2);
                card.ClipToOutline = true;
                TextView head = Ui.Text(this, n > 8 ? 26 : 40, true, "#FFFFFF");
                head.Gravity = GravityFlags.Center;
                head.SetPadding(0, Dp(n > 8 ? 4 : 10), 0, Dp(n > 8 ? 4 : 10));
                card.AddView(head, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
                TextView why = Ui.Text(this, 14, true);
                why.Gravity = GravityFlags.Center;
                TextView pop = Ui.Text(this, n > 8 ? 16 : 20, true, "#37474F");
                pop.Gravity = GravityFlags.Center;
                TextView rest = Ui.Text(this, 13, false, "#37474F");
                rest.Gravity = GravityFlags.Center;
                rest.SetPadding(Dp(4), 0, Dp(4), Dp(8));
                card.AddView(why);
                card.AddView(pop);
                card.AddView(rest);
                line.AddView(card, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1) { RightMargin = (i % perLine) == perLine - 1 ? 0 : Dp(10) });
                _cards.Add((card, head, why, pop, rest));
            }
            // Fill a short last line so its cards keep the same width.
            int last = n % perLine;
            if (last != 0)
                for (int k = last; k < perLine; k++) line.AddView(new View(this), new LinearLayout.LayoutParams(0, 1, 1) { RightMargin = k == perLine - 1 ? 0 : Dp(10) });
        }

        private void Render()
        {
            DateTime now = DateTime.UtcNow;
            PlanterStatus last = AppState.Planter.Last;
            bool fresh = AppState.Planter.Fresh(now);
            bool chosen = AppState.Settings.PlanterEnabled && !string.IsNullOrEmpty(AppState.Settings.PlanterAddress);
            string name = string.IsNullOrEmpty(AppState.Settings.PlanterName) ? Tr.T("Planter") : AppState.Settings.PlanterName;
            _status.Text = !chosen ? Tr.T("Planter: choose it in Settings") : !fresh ? Tr.F("{0}: no connection", name)
                : last.Simulation ? Tr.F("{0}: simulation", name) : Tr.F("{0}: connected", name);
            _status.SetBackgroundColor(Color.ParseColor(!chosen || !fresh ? "#E53935" : last.Simulation ? RowLightsView.SimulationColour : "#2E7D32"));

            List<(RowLight Light, RowReason Reason)> lights = AppState.Planter.Lights(now);
            PlanterSummary s = AppState.PlanterSummary();
            if (_cards.Count != lights.Count) BuildCards(lights.Count);
            for (int i = 0; i < lights.Count; i++)
            {
                var (light, reason) = lights[i];
                var c = _cards[i];
                c.Head.Text = light == RowLight.NoConnection ? "–" : (i + 1).ToString(CultureInfo.InvariantCulture);
                c.Head.SetBackgroundColor(Color.ParseColor(RowLightsView.Colour(light)));
                c.Head.SetTextColor(Color.ParseColor(light == RowLight.Warn ? "#212121" : "#FFFFFF"));
                string why = light == RowLight.Warn || light == RowLight.Alarm ? Tr.T(PlanterMonitor.ReasonLabel(reason)) : "";
                c.Why.Text = why;
                c.Why.Visibility = why.Length > 0 ? ViewStates.Visible : ViewStates.Gone;
                RowStats r = fresh && i < s.Rows.Count ? s.Rows[i] : null;
                c.Pop.Text = r == null ? "–" : Tr.F("{0}/ha", PlanterFormat.Population(r.SeedsPerHa));
                c.Pop.SetTextColor(Color.ParseColor(r != null && r.PopulationOff ? PlanterFormat.OffColour : "#37474F"));
                c.More.Text = r == null ? "" : PlanterFormat.Cm(r.SpacingCm) + "\n"
                    + Tr.F("misses {0} · doubles {1}", PlanterFormat.Percent(r.MissesPercent), PlanterFormat.Percent(r.DoublesPercent));
                c.More.SetTextColor(Color.ParseColor(r != null && (r.MissesHigh || r.DoublesHigh) ? PlanterFormat.OffColour : "#37474F"));
            }

            _pop.Text = fresh ? PlanterFormat.Population(s.SeedsPerHa) : "–";
            _popCap.Text = s.TargetSeedsPerHa > 0 ? Tr.F("seeds/ha average (target {0})", PlanterFormat.Population(s.TargetSeedsPerHa)) : Tr.T("seeds/ha average");
            _sing.Text = fresh ? PlanterFormat.Percent(s.SingulationPercent) : "–";
            _singCap.Text = Tr.T("singulation");
            _speed.Text = fresh ? PlanterFormat.Speed(s.SpeedKmh) : "–";
            _speedCap.Text = Tr.F("speed (from the planter) · {0}", PlanterFormat.Rate(s.WorkRateHaPerHour));
            _trip.Text = PlanterFormat.Hectares(s.TripHectares);
            _tripCap.Text = double.IsNaN(s.PlanterTotalHectares) ? Tr.T("sown (trip)") : Tr.F("sown (trip) · planter total {0}", PlanterFormat.Hectares(s.PlanterTotalHectares));
            _hint.Text = Tr.F("Row spacing {0} cm. Figures are averages over the last 100 m. Speed, distance and area come from the planter's own sensor, so no GPS receiver is needed.",
                (AppState.Planter.Stats.RowSpacingMeters * 100).ToString("0.#", Inv));

            bool recent = AppState.LastAlert != null && (now - AppState.LastAlertUtc).TotalSeconds < 15;
            if (AppState.LastAlertUtc != _shownAlertUtc && recent) _shownAlertUtc = AppState.LastAlertUtc;
            _alert.Text = AppState.LastAlert ?? "";
            _alert.Visibility = recent ? ViewStates.Visible : ViewStates.Gone;
        }

        private void Loop()
        {
            if (!_running) return;
            try { AppState.Tick(); Render(); }
            catch (Exception ex) { CrashLog.Record(ex, "Planter screen"); }
            _ui.PostDelayed(Loop, 500);
        }

        protected override void OnResume()
        {
            base.OnResume();
            AppState.ApplyPlanter();
            _running = true;
            Loop();
        }

        protected override void OnPause()
        {
            _running = false;
            _ui.RemoveCallbacksAndMessages(null);
            AppState.SavePlanterTrip();
            base.OnPause();
        }
    }
}

namespace AgOpenGPS.Droid
{
    /// <summary>
    /// The planter's own settings (newer SeedControl firmware), changed from the tablet: seed and
    /// row spacing, alarms, the micro-granule doser. Values in the planter's units are shown in cm
    /// where that reads better. Save sends only what changed; the planter checks every value and
    /// changes nothing when one is wrong.
    /// </summary>
    public static class PlanterSettingsDialog
    {
        public static void Show(Activity a)
        {
            PlanterSettings current = AppState.PlanterSettings;
            if (!AppState.PlanterSettingsSupported || current == null)
            {
                Toast.MakeText(a, Tr.T(AppState.PlanterSettingsSupported ? "Reading the planter's settings, try again in a moment" : "This planter cannot be set up from the tablet: connect it, or update its SeedControl firmware"), ToastLength.Long).Show();
                AppState.RefreshPlanterSettings();
                return;
            }
            AppState.RefreshPlanterSettings(); // see changes made on the planter since

            int Dp(float v) => Ui.Dp(a, v);
            var box = new LinearLayout(a) { Orientation = Orientation.Vertical };
            box.SetPadding(Dp(4), 0, Dp(4), Dp(4));
            var fields = new List<(PlanterSettingDef Def, EditText Edit, CheckBox Check)>();
            string group = null;
            foreach (PlanterSettingDef d in PlanterSettings.All)
            {
                if (!current.Has(d.Key)) continue; // older firmware without this one
                string g = d.Advanced ? "Advanced" : d.Doser ? "Micro-granule doser" : "Sowing";
                if (g != group)
                {
                    group = g;
                    box.AddView(Ui.Heading(a, Tr.T(g)));
                }
                double v = current.Get(d.Key);
                if (d.OnOff)
                {
                    var cb = new CheckBox(a) { Text = Tr.T(d.Label), Checked = v != 0 };
                    box.AddView(cb);
                    fields.Add((d, null, cb));
                    continue;
                }
                var line = new LinearLayout(a) { Orientation = Orientation.Horizontal };
                line.SetGravity(GravityFlags.CenterVertical);
                TextView label = Ui.Text(a, 15);
                label.Text = Tr.T(d.Label);
                line.AddView(label, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1));
                var edit = new EditText(a)
                {
                    Text = PlanterSettings.ToShown(d, v),
                    InputType = global::Android.Text.InputTypes.ClassNumber | global::Android.Text.InputTypes.NumberFlagDecimal
                        | (d.Min < 0 ? global::Android.Text.InputTypes.NumberFlagSigned : 0),
                    Gravity = GravityFlags.End,
                };
                edit.SetSingleLine(true);
                line.AddView(edit, new LinearLayout.LayoutParams(Dp(90), ViewGroup.LayoutParams.WrapContent));
                TextView unit = Ui.Text(a, 14, false, "#546E7A");
                unit.Text = " " + d.Unit;
                line.AddView(unit, new LinearLayout.LayoutParams(Dp(52), ViewGroup.LayoutParams.WrapContent));
                box.AddView(line);
                TextView range = Ui.Text(a, 12, false, "#78909C");
                range.Text = PlanterSettings.RangeText(d);
                range.Gravity = GravityFlags.End;
                box.AddView(range);
                fields.Add((d, edit, null));
            }
            TextView status = Ui.Text(a, 14, true, "#B71C1C");
            status.SetPadding(0, Dp(8), 0, 0);
            box.AddView(status);

            var scroll = new ScrollView(a);
            scroll.AddView(box);
            var sheet = new Sheet(a, Tr.T("Planter settings"), Tr.T("Saved on the planter and used at once. The planter checks every value: if one is wrong, nothing changes."));
            sheet.Wide().Content(scroll);
            sheet.Button(Tr.T("Cancel"), () => { }, Sheet.Kind.Quiet);
            sheet.Button(Tr.T("Save on the planter"), () =>
            {
                var changes = new List<KeyValuePair<string, double>>();
                foreach (var (d, edit, check) in fields)
                {
                    double before = current.Get(d.Key), now;
                    if (check != null) now = check.Checked ? 1 : 0;
                    else
                    {
                        double? parsed = PlanterSettings.FromShown(d, edit.Text, out string error);
                        if (parsed == null)
                        {
                            status.Text = Tr.F("{0}: {1}", Tr.T(d.Label), Tr.F("use {0}", PlanterSettings.RangeText(d)));
                            edit.RequestFocus();
                            return;
                        }
                        now = parsed.Value;
                    }
                    if (Math.Abs(now - before) > d.Step / 2) changes.Add(new KeyValuePair<string, double>(d.Key, now));
                }
                if (changes.Count == 0) { sheet.Close(); return; }
                status.SetTextColor(Color.ParseColor("#546E7A"));
                status.Text = Tr.T("Sending to the planter...");
                System.Threading.Tasks.Task.Run(async () =>
                {
                    string why = await AppState.SendPlanterSettings(changes);
                    a.RunOnUiThread(() =>
                    {
                        if (why == null)
                        {
                            Toast.MakeText(a, Tr.T("Saved on the planter"), ToastLength.Short).Show();
                            sheet.Close();
                        }
                        else
                        {
                            status.SetTextColor(Color.ParseColor("#B71C1C"));
                            status.Text = Tr.F("The planter did not take it: {0}", why);
                        }
                    });
                });
            }, Sheet.Kind.Primary, close: false);
            sheet.Show();
        }

        /// <summary>Switches one on/off setting on the planter (the quick switches in the Planter tab).</summary>
        public static void Toggle(Activity a, string key, bool on)
        {
            System.Threading.Tasks.Task.Run(async () =>
            {
                string why = await AppState.SendPlanterSettings(new[] { new KeyValuePair<string, double>(key, on ? 1 : 0) });
                if (why != null) a.RunOnUiThread(() => Toast.MakeText(a, Tr.F("The planter did not take it: {0}", why), ToastLength.Long).Show());
            });
        }
    }
}
