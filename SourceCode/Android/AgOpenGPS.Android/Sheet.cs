using System;
using System.Collections.Generic;
using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Text;
using Android.Views;
using Android.Views.InputMethods;
using Android.Widget;

namespace AgOpenGPS.Droid
{
    /// <summary>
    /// The app's pop-up window, the same everywhere: a title, then a list of rows (with a ⋮ menu),
    /// big option cards, a message or a form, and the buttons in one bar at the bottom
    /// (actions on the left, Cancel / Done and the main action on the right).
    /// </summary>
    public sealed class Sheet
    {
        public enum Kind { Normal, Primary, Danger, Quiet }

        private const string Green = "#2E7D32", Red = "#C62828", Teal = "#00796B", Text = "#212121", Muted = "#607D8B";
        private readonly Activity _a;
        private readonly LinearLayout _body;
        private readonly LinearLayout _left, _right;
        private readonly LinearLayout _header;
        private readonly List<(View Row, string Text)> _searchable = new List<(View, string)>();
        private Dialog _dialog;
        private bool _wide;
        private View _focus;

        public Sheet(Activity a, string title, string subtitle = null)
        {
            _a = a;
            _header = new LinearLayout(a) { Orientation = Orientation.Horizontal };
            _header.SetGravity(GravityFlags.CenterVertical);
            _header.SetPadding(Dp(22), Dp(18), Dp(18), Dp(8));
            var titles = new LinearLayout(a) { Orientation = Orientation.Vertical };
            var t = new TextView(a) { Text = title };
            t.SetTextColor(Color.ParseColor(Text));
            t.SetTextSize(global::Android.Util.ComplexUnitType.Sp, 22);
            t.SetTypeface(null, TypefaceStyle.Bold);
            titles.AddView(t);
            if (!string.IsNullOrEmpty(subtitle))
            {
                var st = Label(subtitle, 15, Muted);
                st.SetPadding(0, Dp(2), 0, 0);
                titles.AddView(st);
            }
            _header.AddView(titles, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1));

            _body = new LinearLayout(a) { Orientation = Orientation.Vertical };
            _body.SetPadding(Dp(14), Dp(2), Dp(14), Dp(8));
            _left = new LinearLayout(a) { Orientation = Orientation.Horizontal };
            _right = new LinearLayout(a) { Orientation = Orientation.Horizontal };
        }

        /// <summary>The window is wide (lists); otherwise it is narrow (questions, small forms).</summary>
        public Sheet Wide()
        {
            _wide = true;
            return this;
        }

        public Sheet Message(string text)
        {
            if (string.IsNullOrEmpty(text)) return this;
            var m = Label(text, 17, "#37474F");
            m.SetPadding(Dp(8), Dp(4), Dp(8), Dp(10));
            m.SetLineSpacing(0, 1.15f);
            _body.AddView(m);
            return this;
        }

        /// <summary>A grey line inside the list, e.g. "No lines yet".</summary>
        public Sheet Empty(string text)
        {
            var m = Label(text, 16, Muted);
            m.SetPadding(Dp(8), Dp(16), Dp(8), Dp(16));
            _body.AddView(m);
            return this;
        }

        /// <summary>A grey status line that can be changed later (e.g. "Searching...").</summary>
        public TextView Status(string text)
        {
            var m = Label(text, 15, Muted);
            m.SetPadding(Dp(8), Dp(4), Dp(8), Dp(8));
            _body.AddView(m);
            return m;
        }

        /// <summary>Removes all list rows (to fill the list again while the window is open).</summary>
        public void ClearRows()
        {
            foreach (var (row, _) in _searchable) _body.RemoveView(row);
            _searchable.Clear();
        }

        /// <summary>A small heading between groups of rows or options.</summary>
        public Sheet Heading(string text)
        {
            var h = Label(text, 14, Muted);
            h.SetTypeface(null, TypefaceStyle.Bold);
            h.SetPadding(Dp(8), Dp(12), Dp(8), Dp(4));
            _body.AddView(h);
            return this;
        }

        /// <summary>A form or any view; <paramref name="focus"/> gets the keyboard when the window opens.</summary>
        public Sheet Content(View v, View focus = null)
        {
            _body.AddView(v);
            _focus = focus;
            return this;
        }

        /// <summary>A search box in the title bar that hides rows not containing the typed text.</summary>
        public Sheet Search(string hint)
        {
            var box = new EditText(_a) { Hint = "🔍  " + hint };
            box.SetSingleLine(true);
            box.SetTextSize(global::Android.Util.ComplexUnitType.Sp, 16);
            box.Background = Rounded("#FFFFFF", 22, "#B0BEC5");
            box.SetPadding(Dp(16), Dp(8), Dp(16), Dp(8));
            box.TextChanged += (s, e) =>
            {
                string q = (box.Text ?? "").Trim();
                foreach (var (row, text) in _searchable)
                    row.Visibility = q.Length == 0 || text.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0 ? ViewStates.Visible : ViewStates.Gone;
            };
            _header.AddView(box, new LinearLayout.LayoutParams(Dp(240), ViewGroup.LayoutParams.WrapContent));
            return this;
        }

        /// <summary>
        /// A list row: picture, bold title (with a badge), grey details, a value on the right, and a ⋮
        /// menu. Tapping the row runs <paramref name="onTap"/> and closes the window.
        /// </summary>
        public Sheet Row(string title, string details, Action onTap, View icon = null, string right = null, string badge = null,
            bool highlight = false, IList<(string Text, Action Act, bool Danger)> menu = null)
        {
            var row = new LinearLayout(_a) { Orientation = Orientation.Horizontal, Clickable = true, Focusable = true };
            row.SetGravity(GravityFlags.CenterVertical);
            row.SetPadding(Dp(12), Dp(10), Dp(6), Dp(10));
            row.Background = highlight ? Rounded("#E8F5E9", 8, Green, 2) : Pressable();
            if (icon != null)
            {
                row.AddView(icon, new LinearLayout.LayoutParams(Dp(64), Dp(64)) { RightMargin = Dp(14) });
            }
            var texts = new LinearLayout(_a) { Orientation = Orientation.Vertical };
            var line1 = new LinearLayout(_a) { Orientation = Orientation.Horizontal };
            line1.SetGravity(GravityFlags.CenterVertical);
            var name = Label(title, 19, Text);
            name.SetTypeface(null, TypefaceStyle.Bold);
            line1.AddView(name);
            if (!string.IsNullOrEmpty(badge))
            {
                var b = Label(badge, 11, "#FFFFFF");
                b.SetTypeface(null, TypefaceStyle.Bold);
                b.Background = Rounded(Green, 10);
                b.SetPadding(Dp(8), Dp(2), Dp(8), Dp(2));
                line1.AddView(b, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent) { LeftMargin = Dp(10) });
            }
            texts.AddView(line1);
            if (!string.IsNullOrEmpty(details))
            {
                var d = Label(details, 15, Muted);
                d.SetPadding(0, Dp(3), 0, 0);
                texts.AddView(d);
            }
            row.AddView(texts, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1));
            if (!string.IsNullOrEmpty(right))
            {
                var r = Label(right, 15, "#455A64");
                r.Gravity = GravityFlags.Right;
                r.SetPadding(Dp(8), 0, Dp(8), 0);
                row.AddView(r);
            }
            if (menu != null && menu.Count > 0)
            {
                var dots = Label("⋮", 26, "#546E7A");
                dots.Gravity = GravityFlags.Center;
                dots.Background = Rounded("#F1F3F4", 24);
                dots.Clickable = true;
                dots.Click += (s, e) => Menu(_a, title, menu);
                row.AddView(dots, new LinearLayout.LayoutParams(Dp(48), Dp(48)));
            }
            row.Click += (s, e) =>
            {
                Close();
                onTap?.Invoke();
            };
            var lp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { BottomMargin = Dp(4) };
            _body.AddView(row, lp);
            _searchable.Add((row, title + " " + details));
            return this;
        }

        /// <summary>A big option card (title and a line of explanation). Tapping it closes the window.</summary>
        public Sheet Option(string title, string description, Action onTap, bool danger = false, string icon = null)
        {
            var card = new LinearLayout(_a) { Orientation = Orientation.Horizontal, Clickable = true, Focusable = true };
            card.SetGravity(GravityFlags.CenterVertical);
            card.SetPadding(Dp(16), Dp(12), Dp(16), Dp(12));
            card.Background = Pressable("#F5F7F8");
            if (!string.IsNullOrEmpty(icon))
            {
                var ic = Label(icon, 26, Text);
                ic.Gravity = GravityFlags.Center;
                card.AddView(ic, new LinearLayout.LayoutParams(Dp(44), ViewGroup.LayoutParams.WrapContent) { RightMargin = Dp(10) });
            }
            var texts = new LinearLayout(_a) { Orientation = Orientation.Vertical };
            var t = Label(title, 18, danger ? Red : Text);
            t.SetTypeface(null, TypefaceStyle.Bold);
            texts.AddView(t);
            if (!string.IsNullOrEmpty(description))
            {
                var d = Label(description, 15, Muted);
                d.SetPadding(0, Dp(2), 0, 0);
                texts.AddView(d);
            }
            card.AddView(texts, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1));
            card.Click += (s, e) =>
            {
                Close();
                onTap?.Invoke();
            };
            _body.AddView(card, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { BottomMargin = Dp(6) });
            return this;
        }

        /// <summary>A button in the bottom bar: Normal and Primary on the right, or on the left with <paramref name="left"/>.</summary>
        public Sheet Button(string text, Action onTap, Kind kind = Kind.Normal, bool left = false, bool close = true)
        {
            var b = new global::Android.Widget.Button(_a) { Text = text };
            b.SetAllCaps(false);
            b.SetTextSize(global::Android.Util.ComplexUnitType.Sp, 16);
            b.SetTypeface(null, TypefaceStyle.Bold);
            b.SetMinHeight(Dp(50));
            b.SetPadding(Dp(18), 0, Dp(18), 0);
            b.StateListAnimator = null;
            switch (kind)
            {
                case Kind.Primary: b.Background = Rounded(Green, 4); b.SetTextColor(Color.White); break;
                case Kind.Danger: b.Background = Rounded(Red, 4); b.SetTextColor(Color.White); break;
                case Kind.Quiet: b.Background = Pressable("#FFFFFF"); b.SetTextColor(Color.ParseColor(Teal)); break;
                default: b.Background = Rounded("#E3E7EA", 4); b.SetTextColor(Color.ParseColor(Text)); break;
            }
            b.Click += (s, e) =>
            {
                if (close) Close();
                onTap?.Invoke();
            };
            var lp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent);
            if (left) { lp.RightMargin = Dp(8); _left.AddView(b, lp); }
            else { lp.LeftMargin = Dp(8); _right.AddView(b, lp); }
            return this;
        }

        public Dialog Show()
        {
            var root = new LinearLayout(_a) { Orientation = Orientation.Vertical };
            root.Background = Rounded("#FFFFFF", 8);
            root.AddView(_header);

            float screenH = _a.Resources.DisplayMetrics.HeightPixels, screenW = _a.Resources.DisplayMetrics.WidthPixels;
            var scroll = new CappedScroll(_a) { MaxHeight = (int)(screenH * 0.9f) - Dp(150) };
            scroll.AddView(_body);
            root.AddView(scroll);

            if (_left.ChildCount + _right.ChildCount > 0)
            {
                var line = new View(_a);
                line.SetBackgroundColor(Color.ParseColor("#ECEFF1"));
                root.AddView(line, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, Dp(1)));
                var bar = new LinearLayout(_a) { Orientation = Orientation.Horizontal };
                bar.SetGravity(GravityFlags.CenterVertical);
                bar.SetPadding(Dp(14), Dp(10), Dp(14), Dp(12));
                // Many buttons on a narrow screen: they scroll sideways instead of being squeezed.
                var buttons = new LinearLayout(_a) { Orientation = Orientation.Horizontal };
                buttons.AddView(_left);
                buttons.AddView(new View(_a), new LinearLayout.LayoutParams(0, 1, 1));
                buttons.AddView(_right);
                var hs = new HorizontalScrollView(_a) { FillViewport = true, HorizontalScrollBarEnabled = false };
                hs.AddView(buttons, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
                bar.AddView(hs, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
                root.AddView(bar);
            }

            _dialog = new Dialog(_a);
            _dialog.RequestWindowFeature((int)WindowFeatures.NoTitle);
            _dialog.SetContentView(root);
            Window w = _dialog.Window;
            w.SetBackgroundDrawable(new ColorDrawable(Color.Transparent));
            if (_focus != null)
            {
                w.SetSoftInputMode(SoftInput.StateVisible | SoftInput.AdjustResize);
                _focus.RequestFocus();
            }
            _dialog.Show();
            // The width only holds when set after Show on some Android versions.
            int width = (int)Math.Min(screenW * 0.92f, Dp(_wide ? 900 : 580));
            w.SetLayout(width, ViewGroup.LayoutParams.WrapContent);
            return _dialog;
        }

        public void Close()
        {
            try { _dialog?.Dismiss(); } catch (Exception) { /* already gone */ }
        }

        // ---------------------------------------------------------------- common windows

        /// <summary>The actions of one thing (a field, a line, a job): big options, Delete in red, Cancel.</summary>
        public static void Menu(Activity a, string title, IList<(string Text, Action Act, bool Danger)> items)
        {
            var s = new Sheet(a, title);
            foreach (var (text, act, danger) in items) s.Option(text, null, act, danger);
            s.Button(Tr.T("Cancel"), null, Kind.Quiet).Show();
        }

        /// <summary>A yes/no question. A yes like Delete or Clear shows in red.</summary>
        public static void Confirm(Activity a, string title, string message, string yes, Action action, bool danger = false)
        {
            new Sheet(a, title).Message(message)
                .Button(Tr.T("Cancel"), null, Kind.Quiet)
                .Button(yes, action, danger ? Kind.Danger : Kind.Primary)
                .Show();
        }

        /// <summary>Asks for one line of text (a name). An empty answer keeps <paramref name="initial"/>.</summary>
        public static void AskText(Activity a, string title, string initial, Action<string> ok, string hint = null)
        {
            var input = new EditText(a) { Text = initial ?? "", Hint = hint };
            input.SetSingleLine(true);
            input.SetSelectAllOnFocus(true);
            input.SetTextSize(global::Android.Util.ComplexUnitType.Sp, 18);
            input.InputType = InputTypes.ClassText | InputTypes.TextFlagCapSentences;
            var frame = new FrameLayout(a);
            frame.SetPadding(Ui.Dp(a, 8), 0, Ui.Dp(a, 8), Ui.Dp(a, 8));
            frame.AddView(input);
            Sheet s = null;
            void Done()
            {
                string text = input.Text?.Trim();
                ok(string.IsNullOrEmpty(text) ? initial ?? "" : text);
            }
            input.EditorAction += (o, e) =>
            {
                if (e.ActionId == ImeAction.Done || e.ActionId == ImeAction.Unspecified) { s.Close(); Done(); }
            };
            s = new Sheet(a, title).Content(frame, input)
                .Button(Tr.T("Cancel"), null, Kind.Quiet)
                .Button(Tr.T("OK"), Done, Kind.Primary);
            s.Show();
        }

        // ---------------------------------------------------------------- drawing helpers

        private int Dp(float v) => Ui.Dp(_a, v);

        private TextView Label(string text, float sp, string colour)
        {
            var t = new TextView(_a) { Text = text };
            t.SetTextSize(global::Android.Util.ComplexUnitType.Sp, sp);
            t.SetTextColor(Color.ParseColor(colour));
            return t;
        }

        private Drawable Rounded(string fill, float radiusDp, string stroke = null, float strokeDp = 1)
        {
            var g = new GradientDrawable();
            g.SetColor(Color.ParseColor(fill));
            g.SetCornerRadius(Dp(radiusDp));
            if (stroke != null) g.SetStroke(Dp(strokeDp), Color.ParseColor(stroke));
            return g;
        }

        /// <summary>A background that darkens while pressed.</summary>
        private Drawable Pressable(string fill = "#FFFFFF")
        {
            var states = new StateListDrawable();
            states.AddState(new[] { global::Android.Resource.Attribute.StatePressed }, Rounded("#DDE3E6", 8));
            states.AddState(new int[0], Rounded(fill, 8));
            return states;
        }

        /// <summary>A scroll view that grows with its content up to a height, then scrolls.</summary>
        private sealed class CappedScroll : ScrollView
        {
            public int MaxHeight;
            public CappedScroll(Context c) : base(c) { }
            protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
            {
                if (MaxHeight > 0) heightMeasureSpec = MeasureSpec.MakeMeasureSpec(MaxHeight, MeasureSpecMode.AtMost);
                base.OnMeasure(widthMeasureSpec, heightMeasureSpec);
            }
        }
    }

    /// <summary>
    /// A small picture of a field for list rows: its outline over the satellite picture (when the
    /// satellite map is on), else a plain shape; a grey box when it has no boundary.
    /// </summary>
    public sealed class ShapeIcon : View
    {
        private readonly List<(double X, double Y)> _pts = new List<(double, double)>();
        private readonly Paint _fill = new Paint(PaintFlags.AntiAlias), _edge = new Paint(PaintFlags.AntiAlias), _bg = new Paint(PaintFlags.AntiAlias);
        private readonly Paint _satEdge = new Paint(PaintFlags.AntiAlias), _satShadow = new Paint(PaintFlags.AntiAlias);
        private readonly string _empty;
        private readonly AgOpenGPS.Mobile.Core.Guidance.LocalPlane _plane;
        private int _tries;

        public ShapeIcon(Context c, IReadOnlyList<AgOpenGPS.Mobile.Core.Guidance.GeoPoint> local, string colour, string emptyText,
            AgOpenGPS.Mobile.Core.Guidance.LocalPlane plane = null) : base(c)
        {
            float d = c.Resources.DisplayMetrics.Density;
            if (local != null) foreach (var p in local) _pts.Add((p.Easting, p.Northing));
            Color col = Color.ParseColor(colour);
            _fill.Color = new Color(col.R, col.G, col.B, (byte)50);
            _edge.Color = col;
            _edge.SetStyle(Paint.Style.Stroke);
            _edge.StrokeWidth = 2.5f * d;
            _edge.StrokeJoin = Paint.Join.Round;
            // Over the satellite picture: yellow with a thin dark edge, readable on any ground.
            _satEdge.Color = Color.ParseColor("#FFEB3B");
            _satEdge.SetStyle(Paint.Style.Stroke);
            _satEdge.StrokeWidth = 2f * d;
            _satEdge.StrokeJoin = Paint.Join.Round;
            _satShadow.Color = Color.Argb(200, 0, 0, 0);
            _satShadow.SetStyle(Paint.Style.Stroke);
            _satShadow.StrokeWidth = 4f * d;
            _satShadow.StrokeJoin = Paint.Join.Round;
            _bg.Color = Color.ParseColor("#ECEFF1");
            _empty = emptyText;
            _plane = plane;
        }

        protected override void OnDraw(Canvas canvas)
        {
            float d = Resources.DisplayMetrics.Density, w = Width, h = Height;
            canvas.DrawRoundRect(0, 0, w, h, 6 * d, 6 * d, _bg);
            if (_pts.Count < 3)
            {
                using (var t = new Paint(PaintFlags.AntiAlias) { Color = Color.ParseColor("#90A4AE"), TextAlign = Paint.Align.Center, TextSize = 10 * d })
                    canvas.DrawText(_empty ?? "", w / 2, h / 2 + 4 * d, t);
                return;
            }
            double minX = double.MaxValue, maxX = double.MinValue, minY = double.MaxValue, maxY = double.MinValue;
            foreach (var (x, y) in _pts) { minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minY = Math.Min(minY, y); maxY = Math.Max(maxY, y); }
            double pad = 7 * d, s = Math.Min((w - 2 * pad) / Math.Max(1e-6, maxX - minX), (h - 2 * pad) / Math.Max(1e-6, maxY - minY));
            double ox = (w - (maxX - minX) * s) / 2, oy = (h - (maxY - minY) * s) / 2;
            (float X, float Y) ToScreen(double e, double n) => ((float)(ox + (e - minX) * s), (float)(h - oy - (n - minY) * s)); // north up
            using (var path = new Path())
            {
                for (int i = 0; i < _pts.Count; i++)
                {
                    var (px, py) = ToScreen(_pts[i].X, _pts[i].Y);
                    if (i == 0) path.MoveTo(px, py); else path.LineTo(px, py);
                }
                path.Close();

                if (_plane != null && SatelliteBackdrop.Enabled)
                {
                    canvas.Save();
                    using (var clip = new Path())
                    {
                        clip.AddRoundRect(0, 0, w, h, 6 * d, 6 * d, Path.Direction.Cw);
                        canvas.ClipPath(clip);
                    }
                    bool complete = SatelliteBackdrop.Draw(canvas, this, _plane, s, p => ToScreen(p.Easting, p.Northing));
                    SatelliteBackdrop.DimOutside(canvas, this, path);
                    canvas.DrawPath(path, _satShadow);
                    canvas.DrawPath(path, _satEdge);
                    canvas.Restore();
                    if (!complete) SatelliteBackdrop.RetryLater(this, ref _tries);
                    return;
                }
                canvas.DrawPath(path, _fill);
                canvas.DrawPath(path, _edge);
            }
        }
    }
}
