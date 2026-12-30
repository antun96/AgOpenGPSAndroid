using System;
using System.Collections.Generic;
using Android.Content;
using Android.Graphics;
using Android.Views;
using AgOpenGPS.Mobile.Core;

namespace AgOpenGPS.Droid
{
    /// <summary>
    /// The planter's rows as lights, on a dark strip over the map: grey = idle, green = OK,
    /// yellow = warning, red = alarm, with the row number and the reason below. Without a recent
    /// message every light is grey with a dash, so a lost link never looks like "all OK".
    /// </summary>
    public sealed class RowLightsView : View
    {
        private readonly float _d;
        private readonly Paint _back = new Paint(PaintFlags.AntiAlias) { Color = Color.Argb(170, 0, 0, 0) };
        private readonly Paint _light = new Paint(PaintFlags.AntiAlias);
        private readonly Paint _edge = new Paint(PaintFlags.AntiAlias) { Color = Color.Argb(200, 255, 255, 255) };
        private readonly Paint _number = new Paint(PaintFlags.AntiAlias) { TextAlign = Paint.Align.Center, FakeBoldText = true };
        private readonly Paint _label = new Paint(PaintFlags.AntiAlias) { Color = Color.ParseColor("#ECEFF1"), TextAlign = Paint.Align.Center };
        private readonly Paint _title = new Paint(PaintFlags.AntiAlias) { Color = Color.ParseColor("#ECEFF1"), FakeBoldText = true };
        private List<(RowLight Light, RowReason Reason)> _lights = new List<(RowLight, RowReason)>();
        private string _caption = "";
        private readonly Paint _pill = new Paint(PaintFlags.AntiAlias) { Color = Color.ParseColor("#1565C0") };
        private readonly Paint _pillText = new Paint(PaintFlags.AntiAlias) { Color = Color.White, FakeBoldText = true, TextAlign = Paint.Align.Center };

        private readonly Paint _figures = new Paint(PaintFlags.AntiAlias) { Color = Color.ParseColor("#ECEFF1") };
        private readonly Paint _off = new Paint(PaintFlags.AntiAlias) { Color = Color.ParseColor("#FFB74D"), TextAlign = Paint.Align.Center, FakeBoldText = true };

        /// <summary>The planter's averages after the caption ("20 400 /ha · 98.4 % · 0.42 ha"); "" for none.</summary>
        public string Figures
        {
            get => _figuresText;
            set
            {
                value ??= "";
                // Wider or narrower text: measure again, so the figures never run under the button.
                if (value.Length != _figuresText.Length) RequestLayout();
                _figuresText = value;
            }
        }
        private string _figuresText = "";

        /// <summary>Per row: seeds/ha short ("20.6k") and spacing ("65 cm"), orange when off; null or empty for none.</summary>
        public List<(string Population, bool PopulationOff, string Spacing, bool SpacingOff)> RowFigures { get; set; }

        /// <summary>Text of the small button in the corner (tapping anywhere on the strip opens the statistics); "" for none.</summary>
        public string ButtonText { get; set; } = "";

        private const float LightDp = 46, GapDp = 18, PadDp = 12;

        public RowLightsView(Context c) : base(c)
        {
            _d = c.Resources.DisplayMetrics.Density;
            _edge.SetStyle(Paint.Style.Stroke);
            _edge.StrokeWidth = 2f * _d;
            _number.TextSize = 20 * _d;
            _label.TextSize = 13 * _d;
            _title.TextSize = 15 * _d;
            _pillText.TextSize = 14 * _d;
            _figures.TextSize = 15 * _d;
            _off.TextSize = 13 * _d;
        }

        private float PillWidth => ButtonText.Length == 0 ? 0 : _pillText.MeasureText(ButtonText) + 20 * _d;

        /// <summary>The lights and a caption ("Planter", "Planter: no connection", "Planter: simulation").
        /// <paramref name="simulation"/>: the planter runs its own test, the caption is drawn in yellow.</summary>
        public void Show(List<(RowLight Light, RowReason Reason)> lights, string caption, bool simulation = false)
        {
            bool sizeChanged = lights.Count != _lights.Count;
            _lights = lights;
            _caption = caption ?? "";
            _title.Color = Color.ParseColor(simulation ? SimulationColour : "#ECEFF1");
            if (sizeChanged) RequestLayout();
            Invalidate();
        }

        private float RowWidth => (LightDp + GapDp) * _d;

        protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
        {
            int n = Math.Max(1, _lights.Count);
            float lightsWidth = n * RowWidth + 2 * PadDp * _d;
            float head = _title.MeasureText(_caption) + (Figures.Length > 0 ? _figures.MeasureText(Figures) + PadDp * _d : 0);
            float w = Math.Max(lightsWidth, head + PillWidth + 3 * PadDp * _d);
            float h = (PadDp + 20 + LightDp + 48 + PadDp - 4) * _d; // three short lines under each light
            SetMeasuredDimension(ResolveSize((int)Math.Ceiling(w), widthMeasureSpec), ResolveSize((int)Math.Ceiling(h), heightMeasureSpec));
        }

        /// <summary>Yellow for the planter's own simulation (the same as on the settings screen).</summary>
        internal const string SimulationColour = "#F9A825";

        internal static string Colour(RowLight l)
        {
            switch (l)
            {
                case RowLight.Ok: return "#43A047";
                case RowLight.Warn: return "#FDD835";
                case RowLight.Alarm: return "#E53935";
                case RowLight.Idle: return "#9E9E9E";
                default: return "#546E7A"; // no connection
            }
        }

        protected override void OnDraw(Canvas canvas)
        {
            base.OnDraw(canvas);
            float r = 10 * _d;
            canvas.DrawRoundRect(new RectF(0, 0, Width, Height), r, r, _back);
            canvas.DrawText(_caption, PadDp * _d, (PadDp + 14) * _d, _title);
            if (Figures.Length > 0) canvas.DrawText(Figures, (2 * PadDp) * _d + _title.MeasureText(_caption), (PadDp + 14) * _d, _figures);
            if (ButtonText.Length > 0)
            {
                float pw = PillWidth, right = Width - PadDp * _d * 0.7f, top = 6 * _d;
                canvas.DrawRoundRect(new RectF(right - pw, top, right, top + 24 * _d), 6 * _d, 6 * _d, _pill);
                canvas.DrawText(ButtonText, right - pw / 2, top + 17 * _d, _pillText);
            }

            int n = _lights.Count;
            float total = n * RowWidth;
            float x0 = (Width - total) / 2f + RowWidth / 2f;
            float cy = (PadDp + 20 + LightDp / 2) * _d;
            float lr = LightDp / 2 * _d;
            for (int i = 0; i < n; i++)
            {
                var (light, reason) = _lights[i];
                float cx = x0 + i * RowWidth;
                _light.Color = Color.ParseColor(Colour(light));
                canvas.DrawCircle(cx, cy, lr, _light);
                canvas.DrawCircle(cx, cy, lr, _edge);
                _number.Color = light == RowLight.Warn ? Color.ParseColor("#212121") : Color.White;
                string mark = light == RowLight.NoConnection ? "–" : (i + 1).ToString();
                canvas.DrawText(mark, cx, cy + 7 * _d, _number);
                float line = cy + lr + 16 * _d;
                var fig = RowFigures != null && i < RowFigures.Count && light != RowLight.NoConnection ? RowFigures[i] : default;
                if (!string.IsNullOrEmpty(fig.Population))
                {
                    canvas.DrawText(fig.Population, cx, line, fig.PopulationOff ? _off : _label);
                    line += 14 * _d;
                }
                string label = light == RowLight.Warn || light == RowLight.Alarm ? Tr.T(PlanterMonitor.ReasonLabel(reason)) : "";
                if (label.Length == 0)
                {
                    if (!string.IsNullOrEmpty(fig.Spacing)) canvas.DrawText(fig.Spacing, cx, line, fig.SpacingOff ? _off : _label);
                    continue;
                }
                // The reason instead of the spacing; wider than its row ("nema sjemena") on two lines, so labels never touch.
                Paint p = string.IsNullOrEmpty(fig.Population) ? _label : _off;
                int space = label.LastIndexOf(' ');
                if (p.MeasureText(label) > RowWidth - 4 * _d && space > 0)
                {
                    canvas.DrawText(label.Substring(0, space), cx, line, p);
                    canvas.DrawText(label.Substring(space + 1), cx, line + 14 * _d, p);
                }
                else canvas.DrawText(label, cx, line, p);
            }
        }
    }
}
