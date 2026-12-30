using System;
using Android.Graphics;

namespace AgOpenGPS.Droid
{
    /// <summary>How the vehicle is drawn on the map (Settings → Vehicle → Vehicle picture).</summary>
    public enum VehiclePicture { Arrow, Tractor, TractorImplement, Chevron, Dot, Classic }

    /// <summary>
    /// Draws the vehicle at the origin of the canvas, pointing up (the canvas is already moved to the
    /// guidance point and turned to the vehicle's heading). The guidance point is the implement's
    /// centre line level with the rear axle, so a tractor body is drawn <c>toolRight</c> to the left of it.
    /// </summary>
    public static class VehicleDrawer
    {
        public static VehiclePicture Parse(string s)
            => Enum.TryParse(s, true, out VehiclePicture p) ? p : VehiclePicture.Arrow;

        public static readonly VehiclePicture[] All =
            { VehiclePicture.Arrow, VehiclePicture.Tractor, VehiclePicture.TractorImplement, VehiclePicture.Chevron, VehiclePicture.Dot, VehiclePicture.Classic };

        /// <summary>English names for Settings (translated where shown).</summary>
        public static string Name(VehiclePicture p)
        {
            switch (p)
            {
                case VehiclePicture.Tractor: return "Tractor (from above)";
                case VehiclePicture.TractorImplement: return "Tractor and implement (true width)";
                case VehiclePicture.Chevron: return "Navigation chevron";
                case VehiclePicture.Dot: return "Dot with heading";
                case VehiclePicture.Classic: return "Classic small tractor (red)";
                default: return "Arrow";
            }
        }

        /// <param name="pxPerMeter">Map scale.</param>
        /// <param name="toolWidth">Implement width, metres.</param>
        /// <param name="toolBehind">Implement working line behind the rear axle, metres (negative = front mounted).</param>
        /// <param name="toolRight">Implement centre right of the tractor's centre line, metres.</param>
        public static void Draw(Canvas c, VehiclePicture kind, float density, float pxPerMeter,
            double toolWidth, double toolBehind, double toolRight, Paint arrowFill, Paint arrowEdge)
        {
            switch (kind)
            {
                case VehiclePicture.Tractor:
                    Tractor(c, density, pxPerMeter, toolRight, false);
                    break;
                case VehiclePicture.TractorImplement:
                    Implement(c, density, pxPerMeter, toolWidth, toolBehind, toolRight);
                    Tractor(c, density, pxPerMeter, toolRight, false);
                    break;
                case VehiclePicture.Classic:
                    Tractor(c, density, pxPerMeter, toolRight, true);
                    break;
                case VehiclePicture.Chevron:
                    using (var halo = new Paint(PaintFlags.AntiAlias) { Color = Color.Argb(64, 66, 165, 245) })
                    using (var blue = new Paint(PaintFlags.AntiAlias) { Color = Color.ParseColor("#1E88E5") })
                    using (var white = new Paint(PaintFlags.AntiAlias) { Color = Color.White })
                    using (var ring = new Paint(PaintFlags.AntiAlias) { Color = Color.White, StrokeWidth = 3 * density })
                    {
                        ring.SetStyle(Paint.Style.Stroke);
                        c.DrawCircle(0, 0, 26 * density, halo);
                        c.DrawCircle(0, 0, 15 * density, blue);
                        c.DrawCircle(0, 0, 15 * density, ring);
                        using (var p = new Path())
                        {
                            float d = density;
                            p.MoveTo(0, -9 * d); p.LineTo(7 * d, 6 * d); p.LineTo(0, 2 * d); p.LineTo(-7 * d, 6 * d); p.Close();
                            c.DrawPath(p, white);
                        }
                    }
                    break;
                case VehiclePicture.Dot:
                    using (var cone = new Paint(PaintFlags.AntiAlias) { Color = Color.Argb(110, 255, 255, 255) })
                    using (var white = new Paint(PaintFlags.AntiAlias) { Color = Color.White })
                    using (var edge = new Paint(PaintFlags.AntiAlias) { Color = Color.ParseColor("#263238"), StrokeWidth = 3 * density })
                    {
                        edge.SetStyle(Paint.Style.Stroke);
                        float d = density;
                        using (var p = new Path())
                        {
                            p.MoveTo(0, -34 * d); p.LineTo(-14 * d, -8 * d); p.LineTo(14 * d, -8 * d); p.Close();
                            c.DrawPath(p, cone);
                        }
                        c.DrawCircle(0, 0, 11 * d, white);
                        c.DrawCircle(0, 0, 11 * d, edge);
                    }
                    break;
                default:
                    float w = 14 * density, len = 30 * density;
                    using (var arrow = new Path())
                    {
                        arrow.MoveTo(0, -len * 0.6f);
                        arrow.LineTo(w, len * 0.4f);
                        arrow.LineTo(0, len * 0.15f);
                        arrow.LineTo(-w, len * 0.4f);
                        arrow.Close();
                        c.DrawPath(arrow, arrowFill);
                        c.DrawPath(arrow, arrowEdge);
                    }
                    break;
            }
        }

        /// <summary>The implement: a bar at its true width and place, with a drawbar to the tractor.</summary>
        private static void Implement(Canvas c, float density, float k, double width, double behind, double right)
        {
            float axleX = (float)(-right * k);                 // tractor centre line
            float y = (float)(behind * k);                     // working line (down = behind)
            float half = (float)(Math.Max(0.1, width) / 2 * k);
            float depth = Math.Max(6 * density, (float)(0.7 * k));
            using (var fill = new Paint(PaintFlags.AntiAlias) { Color = Color.ParseColor("#FF7043") })
            using (var edge = new Paint(PaintFlags.AntiAlias) { Color = Color.ParseColor("#BF360C"), StrokeWidth = 1.5f * density })
            using (var bar = new Paint(PaintFlags.AntiAlias) { Color = Color.ParseColor("#BF360C"), StrokeWidth = Math.Max(2.5f * density, (float)(0.15 * k)) })
            {
                edge.SetStyle(Paint.Style.Stroke);
                if (Math.Abs(behind) > 0.3) c.DrawLine(axleX, 0, 0, y, bar);
                var r = new RectF(-half, y - depth / 2, half, y + depth / 2);
                c.DrawRoundRect(r, 2 * density, 2 * density, fill);
                c.DrawRoundRect(r, 2 * density, 2 * density, edge);
            }
        }

        /// <summary>
        /// A tractor seen from above, in metres (about 4.2 m long, a classic one 3.2 m) but never smaller
        /// than about 34 dp, so it stays visible when zoomed out. The rear axle is at y = 0.
        /// </summary>
        private static void Tractor(Canvas c, float density, float pxPerMeter, double toolRight, bool classic)
        {
            float length = classic ? 3.2f : 4.2f;
            float k = Math.Max(pxPerMeter, 34 * density / length); // px per metre for the body
            c.Save();
            c.Translate((float)(-toolRight * pxPerMeter), 0);
            Color body = Color.ParseColor(classic ? "#C62828" : "#43A047");
            Color dark = Color.ParseColor(classic ? "#7F0000" : "#1B5E20");
            using (var tyre = new Paint(PaintFlags.AntiAlias) { Color = Color.ParseColor("#212121") })
            using (var paint = new Paint(PaintFlags.AntiAlias) { Color = body })
            using (var edge = new Paint(PaintFlags.AntiAlias) { Color = dark, StrokeWidth = Math.Max(1, 0.05f * k) })
            using (var glass = new Paint(PaintFlags.AntiAlias) { Color = Color.ParseColor("#B3E5FC") })
            using (var grey = new Paint(PaintFlags.AntiAlias) { Color = Color.ParseColor("#9E9E9E") })
            {
                edge.SetStyle(Paint.Style.Stroke);
                RectF R(float x0, float y0, float x1, float y1) => new RectF(x0 * k, y0 * k, x1 * k, y1 * k);
                float rr = 0.15f * k;
                if (classic)
                {
                    // Big rear wheels, small front wheels close together, narrow hood, open seat (no cab).
                    c.DrawRoundRect(R(-0.95f, -0.6f, -0.55f, 0.6f), rr, rr, tyre);
                    c.DrawRoundRect(R(0.55f, -0.6f, 0.95f, 0.6f), rr, rr, tyre);
                    c.DrawRoundRect(R(-0.62f, -2.35f, -0.42f, -1.85f), rr, rr, tyre);
                    c.DrawRoundRect(R(0.42f, -2.35f, 0.62f, -1.85f), rr, rr, tyre);
                    c.DrawRoundRect(R(-0.32f, -2.55f, 0.32f, -0.45f), rr, rr, paint);   // hood
                    c.DrawRoundRect(R(-0.32f, -2.55f, 0.32f, -0.45f), rr, rr, edge);
                    c.DrawRoundRect(R(-0.24f, -2.45f, 0.24f, -2.25f), rr, rr, grey);    // grille
                    c.DrawRoundRect(R(-0.55f, -0.55f, 0.55f, 0.45f), rr, rr, paint);    // fenders and body
                    c.DrawRoundRect(R(-0.55f, -0.55f, 0.55f, 0.45f), rr, rr, edge);
                    c.DrawCircle(0, 0.05f * k, 0.2f * k, grey);                          // seat
                    c.DrawCircle(0, -0.4f * k, 0.12f * k, tyre);                          // steering wheel
                }
                else
                {
                    c.DrawRoundRect(R(-1.05f, -0.75f, -0.55f, 0.75f), rr, rr, tyre);
                    c.DrawRoundRect(R(0.55f, -0.75f, 1.05f, 0.75f), rr, rr, tyre);
                    c.DrawRoundRect(R(-0.85f, -2.95f, -0.5f, -2.25f), rr, rr, tyre);
                    c.DrawRoundRect(R(0.5f, -2.95f, 0.85f, -2.25f), rr, rr, tyre);
                    c.DrawRoundRect(R(-0.45f, -3.35f, 0.45f, -1.2f), rr, rr, paint);    // hood
                    c.DrawRoundRect(R(-0.45f, -3.35f, 0.45f, -1.2f), rr, rr, edge);
                    c.DrawRoundRect(R(-0.7f, -1.35f, 0.7f, 0.65f), rr, rr, paint);      // cab
                    c.DrawRoundRect(R(-0.7f, -1.35f, 0.7f, 0.65f), rr, rr, edge);
                    c.DrawRoundRect(R(-0.5f, -1.15f, 0.5f, -0.25f), rr, rr, glass);     // roof window
                }
            }
            c.Restore();
        }
    }
}
