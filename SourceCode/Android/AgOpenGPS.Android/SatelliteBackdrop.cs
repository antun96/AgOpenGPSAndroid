using System;
using System.Collections.Generic;
using Android.Graphics;
using Android.Views;
using AgOpenGPS.Mobile.Core.Guidance;

namespace AgOpenGPS.Droid
{
    /// <summary>
    /// The satellite picture behind a small north-up map (field list pictures, Records previews).
    /// Uses the map pieces saved on the tablet; missing ones load in the background and the view is
    /// redrawn when they arrive. Nothing is drawn with the satellite map switched off in Settings.
    /// </summary>
    public static class SatelliteBackdrop
    {
        private static readonly Paint TilePaint = new Paint { FilterBitmap = true };

        /// <summary>The satellite map is on (Settings), so the pictures may use it.</summary>
        public static bool Enabled => AppState.Settings != null && AppState.Settings.ShowMap && AppState.Map != null;

        /// <summary>
        /// Draws the tiles under the view. <paramref name="toScreen"/> maps a local point (metres on
        /// <paramref name="plane"/>) to view pixels, north up, at <paramref name="pixelsPerMeter"/>.
        /// Returns true when every tile was there; false while some still load (then redraw later).
        /// </summary>
        public static bool Draw(Canvas canvas, View view, LocalPlane plane, double pixelsPerMeter, Func<GeoPoint, (float X, float Y)> toScreen)
        {
            MapTileProvider map = AppState.Map;
            if (!Enabled || plane == null || pixelsPerMeter <= 0) return true;

            // The ground the view shows, from its corners.
            double metersAcross = view.Width / pixelsPerMeter, metersDown = view.Height / pixelsPerMeter;
            (float x0, float y0) = toScreen(new GeoPoint(0, 0));
            double eastLeft = -x0 / pixelsPerMeter, northTop = y0 / pixelsPerMeter;
            plane.ToWgs84(new GeoPoint(northTop, eastLeft), out double nLat, out double wLon);
            plane.ToWgs84(new GeoPoint(northTop - metersDown, eastLeft + metersAcross), out double sLat, out double eLon);

            int maxZoom = AppState.Settings.MapMaxZoomLevel;
            int zoom = MapTiles.ZoomFor(1.0 / pixelsPerMeter, (nLat + sLat) / 2, maxZoom);
            List<TileId> tiles = MapTiles.TilesFor(sLat, wLon, nLat, eLon, zoom);
            while (tiles.Count > 24 && zoom > MapTiles.MinZoom) tiles = MapTiles.TilesFor(sLat, wLon, nLat, eLon, --zoom);

            bool complete = true;
            foreach (TileId t in tiles)
            {
                Bitmap bmp = map.Get(t);
                Rect src = null;
                if (bmp == null) complete = false;
                // Still loading or missing: the matching part of a coarser tile, enlarged.
                for (int up = 1; bmp == null && up <= 6 && t.Z - up >= MapTiles.MinZoom; up++)
                {
                    TileId parent = MapTiles.Parent(t, up, out int sx, out int sy, out int part);
                    bmp = map.Get(parent);
                    if (bmp == null) continue;
                    float k = (float)bmp.Width / MapTiles.TileSize;
                    src = new Rect((int)(sx * k), (int)(sy * k), (int)((sx + part) * k), (int)((sy + part) * k));
                }
                if (bmp == null) continue;
                MapTiles.ToLatLon(t.X, t.Y, t.Z, out double tn, out double tw);
                MapTiles.ToLatLon(t.X + 1, t.Y + 1, t.Z, out double ts, out double te);
                (float l, float top) = toScreen(plane.ToLocal(tn, tw));
                (float r, float bottom) = toScreen(plane.ToLocal(ts, te));
                canvas.DrawBitmap(bmp, src, new RectF(l, top, r + 0.5f, bottom + 0.5f), TilePaint);
            }
            return complete;
        }

        /// <summary>
        /// Darkens everything outside <paramref name="outline"/> (a closed path in view pixels), so the
        /// field stands out from its neighbours.
        /// </summary>
        public static void DimOutside(Canvas canvas, View view, Path outline, int alpha = 120)
        {
            using (var outside = new Path())
            using (var dim = new Paint { Color = Color.Argb(alpha, 0, 0, 0) })
            {
                outside.AddRect(0, 0, view.Width, view.Height, Path.Direction.Cw);
                outside.AddPath(outline);
                outside.SetFillType(Path.FillType.EvenOdd);
                canvas.DrawPath(outside, dim);
            }
        }

        /// <summary>Redraws <paramref name="view"/> soon while its tiles load; gives up after about 20 s.</summary>
        public static void RetryLater(View view, ref int tries)
        {
            if (tries++ > 40) return;
            view.PostInvalidateDelayed(500);
        }
    }
}
