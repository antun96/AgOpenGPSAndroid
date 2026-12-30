using System;
using System.Collections.Generic;
using System.Linq;
using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;
using AgOpenGPS.Mobile.Core.Guidance;

namespace AgOpenGPS.Droid
{
    /// <summary>The kinds of things the map can show, for the legend.</summary>
    public enum MapSymbol
    {
        Boundary, Headland, Obstacle, RefLine, CurrentPass, OtherPasses, Tramline, Worked, Overlap, RowWarn, RowAlarm,
        Tractor, Goal, Marker, BoundaryRecording, LineRecording, EditCorner,
    }

    /// <summary>
    /// A small dark card at the bottom left of the map: what the lines and colours on the map mean,
    /// only for the things that are on the map now. Closed with its ✕ (or the Legend button).
    /// </summary>
    public sealed class LegendView : LinearLayout
    {
        private readonly LinearLayout _rows;
        private string _shownKey = "";
        private readonly float _d;

        /// <summary>The ✕ was tapped.</summary>
        public event Action Closed;

        public LegendView(Context c) : base(c)
        {
            _d = c.Resources.DisplayMetrics.Density;
            Orientation = Orientation.Vertical;
            var bg = new GradientDrawable();
            bg.SetColor(Color.Argb(235, 20, 28, 33));
            bg.SetCornerRadius(8 * _d);
            Background = bg;
            Elevation = 6 * _d;
            SetPadding(Px(12), Px(8), Px(8), Px(10));

            var header = new LinearLayout(c) { Orientation = Orientation.Horizontal };
            header.SetGravity(GravityFlags.CenterVertical);
            var title = new TextView(c) { Text = Tr.T("On the map now") };
            title.SetTextColor(Color.White);
            title.SetTextSize(global::Android.Util.ComplexUnitType.Sp, 15);
            title.SetTypeface(null, TypefaceStyle.Bold);
            header.AddView(title, new LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1));
            var close = new TextView(c) { Text = "✕", Gravity = GravityFlags.Center, Clickable = true };
            close.SetTextColor(Color.White);
            close.SetTextSize(global::Android.Util.ComplexUnitType.Sp, 18);
            var cb = new GradientDrawable();
            cb.SetColor(Color.ParseColor("#455A64"));
            cb.SetCornerRadius(20 * _d);
            close.Background = cb;
            close.Click += (s, e) => Closed?.Invoke();
            header.AddView(close, new LayoutParams(Px(40), Px(40)) { LeftMargin = Px(8) });
            AddView(header);

            _rows = new LinearLayout(c) { Orientation = Orientation.Vertical };
            AddView(_rows);
            var more = new TextView(c) { Text = Tr.T("All symbols: Help → What the map shows") };
            more.SetTextColor(Color.ParseColor("#90A4AE"));
            more.SetTextSize(global::Android.Util.ComplexUnitType.Sp, 12);
            more.SetPadding(0, Px(4), 0, 0);
            AddView(more);
        }

        private int Px(float dp) => (int)(dp * _d + 0.5f);

        /// <summary>What the map shows now, from a guidance snapshot (and the markers, and whether a boundary is edited).</summary>
        public static List<MapSymbol> From(GuidanceSnapshot s, int markers, bool editing)
        {
            var list = new List<MapSymbol>();
            if (s == null) return list;
            if (s.Boundary.Count >= 3) list.Add(MapSymbol.Boundary);
            if (s.HeadlandLine.Count >= 3 || s.HoleHeadlands.Count > 0) list.Add(MapSymbol.Headland);
            if (s.Holes.Count > 0) list.Add(MapSymbol.Obstacle);
            if (s.ActiveLine != null) list.Add(MapSymbol.RefLine);
            if (s.Result != null) list.Add(MapSymbol.CurrentPass);
            if (s.Passes.Count > 1) list.Add(MapSymbol.OtherPasses);
            if (s.Tramlines.Count > 0) list.Add(MapSymbol.Tramline);
            if (s.WorkedSquareMeters > 0) list.Add(MapSymbol.Worked);
            if (s.OverlapSquareMeters > 0.5) list.Add(MapSymbol.Overlap);
            if (s.RowWarnSquareMeters > 0) list.Add(MapSymbol.RowWarn);
            if (s.RowAlarmSquareMeters > 0) list.Add(MapSymbol.RowAlarm);
            if (s.Vehicle.HasValue) list.Add(MapSymbol.Tractor);
            if (s.Steer != null) list.Add(MapSymbol.Goal);
            if (markers > 0) list.Add(MapSymbol.Marker);
            if (s.RecordingBoundary) list.Add(MapSymbol.BoundaryRecording);
            if (s.Recording) list.Add(MapSymbol.LineRecording);
            if (editing) list.Add(MapSymbol.EditCorner);
            return list;
        }

        private static string Name(MapSymbol k)
        {
            switch (k)
            {
                case MapSymbol.Boundary: return Tr.T("Field boundary");
                case MapSymbol.Headland: return Tr.T("Headland line");
                case MapSymbol.Obstacle: return Tr.T("Obstacle");
                case MapSymbol.RefLine: return Tr.T("Your A-B line");
                case MapSymbol.CurrentPass: return Tr.T("Pass you are driving");
                case MapSymbol.OtherPasses: return Tr.T("Other passes");
                case MapSymbol.Tramline: return Tr.T("Tramline (wheel tracks)");
                case MapSymbol.Worked: return Tr.T("Worked");
                case MapSymbol.Overlap: return Tr.T("Worked twice");
                case MapSymbol.RowWarn: return Tr.T("Planter row warned (yellow)");
                case MapSymbol.RowAlarm: return Tr.T("Planter row in alarm: not sown properly");
                case MapSymbol.Tractor: return Tr.T("Tractor");
                case MapSymbol.Goal: return Tr.T("Steering goal point");
                case MapSymbol.Marker: return Tr.T("Field marker");
                case MapSymbol.BoundaryRecording: return Tr.T("Boundary being recorded");
                case MapSymbol.LineRecording: return Tr.T("Line being recorded");
                default: return Tr.T("Corner to drag (+ adds one)");
            }
        }

        /// <summary>Shows these symbols; rebuilds only when the set changes (or the colours do).</summary>
        public void Show(List<MapSymbol> symbols)
        {
            string key = string.Join(",", symbols) + "|" + Palette.Version + "|" + Tr.Version;
            if (key == _shownKey) return;
            _shownKey = key;
            _rows.RemoveAllViews();
            if (symbols.Count == 0)
            {
                var none = new TextView(Context) { Text = Tr.T("Nothing on the map yet") };
                none.SetTextColor(Color.ParseColor("#B0BEC5"));
                none.SetPadding(0, Px(6), 0, Px(6));
                _rows.AddView(none);
                return;
            }
            foreach (MapSymbol k in symbols)
            {
                var row = new LinearLayout(Context) { Orientation = Orientation.Horizontal };
                row.SetGravity(GravityFlags.CenterVertical);
                row.SetPadding(0, Px(3), 0, Px(3));
                row.AddView(new SymbolView(Context, k), new LayoutParams(Px(40), Px(24)) { RightMargin = Px(10) });
                var t = new TextView(Context) { Text = Name(k) };
                t.SetTextColor(Color.ParseColor("#ECEFF1"));
                t.SetTextSize(global::Android.Util.ComplexUnitType.Sp, 14);
                row.AddView(t);
                _rows.AddView(row);
            }
        }

        /// <summary>One symbol, drawn as the map draws it (same colours).</summary>
        private sealed class SymbolView : View
        {
            private readonly MapSymbol _k;
            public SymbolView(Context c, MapSymbol k) : base(c) { _k = k; }

            protected override void OnDraw(Canvas canvas)
            {
                float d = Resources.DisplayMetrics.Density, w = Width, h = Height, cy = h / 2;
                Paint Stroke(string col, float width) => new Paint(PaintFlags.AntiAlias) { Color = Color.ParseColor(col), StrokeWidth = width * d };
                Paint Fill(Color col) => new Paint(PaintFlags.AntiAlias) { Color = col };
                switch (_k)
                {
                    case MapSymbol.Boundary: canvas.DrawLine(2, cy, w - 2, cy, Stroke(Palette.Boundary, 3)); break;
                    case MapSymbol.Headland:
                        using (Paint p = Stroke(Palette.Headland, 3))
                        {
                            p.SetPathEffect(new DashPathEffect(new[] { 7 * d, 4 * d }, 0));
                            canvas.DrawLine(2, cy, w - 2, cy, p);
                        }
                        break;
                    case MapSymbol.Obstacle:
                        canvas.DrawRect(4 * d, 5 * d, w - 4 * d, h - 5 * d, Fill(Color.Argb(150, 69, 39, 160)));
                        using (Paint p = Stroke(Palette.Boundary, 2)) { p.SetStyle(Paint.Style.Stroke); canvas.DrawRect(4 * d, 5 * d, w - 4 * d, h - 5 * d, p); }
                        break;
                    case MapSymbol.RefLine:
                        canvas.DrawLine(2, cy, w - 2, cy, Stroke(Palette.RefLine, 3));
                        canvas.DrawCircle(w / 2, cy, 7 * d, Stroke(Palette.RefLine, 1));
                        using (var t = new Paint(PaintFlags.AntiAlias) { Color = Color.White, TextSize = 9 * d, TextAlign = Paint.Align.Center, FakeBoldText = true })
                            canvas.DrawText("A", w / 2, cy + 3.5f * d, t);
                        break;
                    case MapSymbol.CurrentPass: canvas.DrawLine(2, cy, w - 2, cy, Stroke(Palette.CurrentPass, 5)); break;
                    case MapSymbol.OtherPasses: canvas.DrawLine(2, cy, w - 2, cy, Stroke(Palette.OtherPass, 2)); break;
                    case MapSymbol.Tramline:
                        canvas.DrawLine(2, cy - 4 * d, w - 2, cy - 4 * d, Stroke("#FF9800", 2.5f));
                        canvas.DrawLine(2, cy + 4 * d, w - 2, cy + 4 * d, Stroke("#FF9800", 2.5f));
                        break;
                    case MapSymbol.Worked: canvas.DrawRect(4 * d, 5 * d, w - 4 * d, h - 5 * d, Fill(Color.Argb(200, 102, 187, 106))); break;
                    case MapSymbol.Overlap: canvas.DrawRect(4 * d, 5 * d, w - 4 * d, h - 5 * d, Fill(Color.Argb(220, 239, 83, 80))); break;
                    case MapSymbol.RowWarn: canvas.DrawRect(4 * d, 5 * d, w - 4 * d, h - 5 * d, Fill(new Color(GuidanceView.RowWarn))); break;
                    case MapSymbol.RowAlarm: canvas.DrawRect(4 * d, 5 * d, w - 4 * d, h - 5 * d, Fill(new Color(GuidanceView.RowAlarm))); break;
                    case MapSymbol.Tractor:
                        using (var path = new Path())
                        {
                            float x = w / 2, s = 0.55f * d;
                            path.MoveTo(x, cy - 18 * s); path.LineTo(x + 14 * s, cy + 12 * s); path.LineTo(x, cy + 4 * s); path.LineTo(x - 14 * s, cy + 12 * s);
                            path.Close();
                            canvas.DrawPath(path, Fill(Color.ParseColor(Palette.Vehicle)));
                        }
                        break;
                    case MapSymbol.Goal:
                        canvas.DrawLine(6 * d, cy, w - 10 * d, cy, Stroke(Palette.Goal, 1.5f));
                        canvas.DrawCircle(w - 10 * d, cy, 5 * d, Fill(Color.ParseColor(Palette.Goal)));
                        break;
                    case MapSymbol.Marker:
                        canvas.DrawCircle(w / 2, cy, 10 * d, Fill(Color.White));
                        canvas.DrawCircle(w / 2, cy, 8 * d, Fill(Color.ParseColor("#8D6E63")));
                        break;
                    case MapSymbol.BoundaryRecording:
                        canvas.DrawLine(2, cy, w - 2, cy, Stroke(Palette.BoundaryRecording, 4));
                        canvas.DrawCircle(w / 2, cy, 5 * d, Fill(Color.ParseColor("#4DD0E1")));
                        break;
                    case MapSymbol.LineRecording:
                        canvas.DrawLine(2, cy, w - 2, cy, Stroke(Palette.Recording, 4));
                        canvas.DrawCircle(6 * d, cy, 5 * d, Fill(Color.ParseColor("#FF7043")));
                        break;
                    default:
                        canvas.DrawCircle(w / 2, cy, 9 * d, Fill(Color.ParseColor("#FFEB3B")));
                        using (Paint p = Stroke("#212121", 2)) { p.SetStyle(Paint.Style.Stroke); canvas.DrawCircle(w / 2, cy, 9 * d, p); }
                        break;
                }
            }
        }
    }
}
