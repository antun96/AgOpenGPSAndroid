using System;
using System.Collections.Generic;
using Android.Graphics;
using Android.Views;
using AgOpenGPS.Mobile.Core.Guidance;

namespace AgOpenGPS.Droid
{
    /// <summary>
    /// Drawing and editing a boundary by hand on the map: tap to add a corner (drawing), drag a
    /// corner to move it, tap a "+" in the middle of an edge to add one there, hold a corner to delete it.
    /// </summary>
    public sealed partial class GuidanceView
    {
        private BoundaryEditor _editor;

        /// <summary>The boundary being drawn or edited, or null for the normal map.</summary>
        public BoundaryEditor Editor
        {
            get => _editor;
            set
            {
                _editor = value;
                _drag = -1;
                Invalidate();
            }
        }

        /// <summary>The editor's corners changed (to update the area and buttons).</summary>
        public event Action EditorChanged;

        /// <summary>A corner could not be deleted (the boundary needs at least 3).</summary>
        public event Action EditorRefused;

        private double _frameSin, _frameCos = 1;
        private float _frameCx, _frameCy;
        private readonly List<(float X, float Y)> _cornerSpots = new List<(float, float)>();
        private readonly List<(int Edge, float X, float Y)> _middleSpots = new List<(int, float, float)>();
        private int _drag = -1;
        private bool _dragMoved;
        private float _downX, _downY;
        private int _pressId;

        private readonly Paint _edLine = new Paint(PaintFlags.AntiAlias) { Color = Color.ParseColor("#A5D6A7") };
        private readonly Paint _edDrawLine = new Paint(PaintFlags.AntiAlias) { Color = Color.ParseColor("#4DD0E1") };
        private readonly Paint _edClosing = new Paint(PaintFlags.AntiAlias) { Color = Color.ParseColor("#4DD0E1") };
        private readonly Paint _edFill = new Paint(PaintFlags.AntiAlias) { Color = Color.Argb(46, 165, 214, 167) };
        private readonly Paint _edHandle = new Paint(PaintFlags.AntiAlias) { Color = Color.ParseColor("#FFEB3B") };
        private readonly Paint _edHandleDrag = new Paint(PaintFlags.AntiAlias) { Color = Color.ParseColor("#FF7043") };
        private readonly Paint _edHandleEdge = new Paint(PaintFlags.AntiAlias) { Color = Color.ParseColor("#212121") };
        private readonly Paint _edPlus = new Paint(PaintFlags.AntiAlias) { Color = Color.White, Alpha = 220 };
        private readonly Paint _edPlusText = new Paint(PaintFlags.AntiAlias) { Color = Color.ParseColor("#212121"), TextAlign = Paint.Align.Center, FakeBoldText = true };
        private bool _edPaintsReady;

        /// <summary>Moves the camera (not following) to a place, showing about <paramref name="meters"/> across.</summary>
        public void LookAt(double latitude, double longitude, double meters)
        {
            _follow = false;
            _camLat = latitude;
            _camLon = longitude;
            _zoom = meters / (_snap != null ? BaseViewMeters(_snap) : 15.0);
            Invalidate();
        }

        // ---------------------------------------------------------------- touch

        /// <summary>One finger on a corner drags it; true when the event was used here.</summary>
        private bool EditorTouch(MotionEvent e)
        {
            BoundaryEditor ed = _editor;
            if (ed == null) return false;
            if (e.PointerCount >= 2)
            {
                if (_drag >= 0) EndDrag();
                return false;
            }
            switch (e.ActionMasked)
            {
                case MotionEventActions.Down:
                    int hit = HitCorner(e.GetX(), e.GetY());
                    if (hit < 0) return false;
                    _drag = hit;
                    _dragMoved = false;
                    _downX = e.GetX();
                    _downY = e.GetY();
                    int id = ++_pressId;
                    // Held still on a corner: delete it.
                    PostDelayed(() =>
                    {
                        if (id != _pressId || _drag < 0 || _dragMoved || _editor != ed) return;
                        int index = _drag;
                        _drag = -1;
                        PerformHapticFeedback(FeedbackConstants.LongPress);
                        if (ed.Delete(index)) EditorChanged?.Invoke();
                        else EditorRefused?.Invoke();
                        Invalidate();
                    }, 650);
                    Invalidate();
                    return true;

                case MotionEventActions.Move:
                    if (_drag < 0) return false;
                    float dx = e.GetX() - _downX, dy = e.GetY() - _downY;
                    if (!_dragMoved && dx * dx + dy * dy < (10 * _density) * (10 * _density)) return true;
                    if (!_dragMoved)
                    {
                        _dragMoved = true;
                        ed.BeginMove(_drag);
                    }
                    if (ScreenToEditor(e.GetX(), e.GetY(), out GeoPoint p)) ed.MoveTo(_drag, p);
                    Invalidate();
                    return true;

                case MotionEventActions.Up:
                case MotionEventActions.Cancel:
                    if (_drag < 0) return false;
                    EndDrag();
                    return true;
            }
            return _drag >= 0;
        }

        private void EndDrag()
        {
            bool moved = _dragMoved;
            _drag = -1;
            _pressId++;
            if (moved) EditorChanged?.Invoke();
            Invalidate();
        }

        /// <summary>A tap while editing: on a "+" inserts a corner there; elsewhere, while drawing, adds the next corner.</summary>
        private bool EditorTap(float x, float y)
        {
            BoundaryEditor ed = _editor;
            if (ed == null || !ScreenToEditor(x, y, out GeoPoint p)) return false;
            float reach = 24 * _density;
            int edge = -1;
            foreach (var (e, mx, my) in _middleSpots)
            {
                float d = (float)Math.Sqrt((mx - x) * (mx - x) + (my - y) * (my - y));
                if (d < reach) { reach = d; edge = e; }
            }
            bool changed = edge >= 0 ? ed.InsertOnEdge(edge, p) >= 0
                : ed.Drawing && HitCorner(x, y) < 0 && ed.Add(p);
            if (changed)
            {
                EditorChanged?.Invoke();
                Invalidate();
            }
            return true;
        }

        private int HitCorner(float x, float y)
        {
            int best = -1;
            float bestD = 28 * _density;
            for (int i = 0; i < _cornerSpots.Count; i++)
            {
                var (cx, cy) = _cornerSpots[i];
                float d = (float)Math.Sqrt((cx - x) * (cx - x) + (cy - y) * (cy - y));
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        /// <summary>A screen point to the editor's plane, through the tilt and rotation of the last frame.</summary>
        private bool ScreenToEditor(float sx, float sy, out GeoPoint p)
        {
            p = default;
            if (_editor == null || !ScreenToGround(sx, sy, out GeoPoint g)) return false;
            _lastPlane.ToWgs84(g, out double lat, out double lon);
            p = _editor.Plane.ToLocal(lat, lon);
            return true;
        }

        /// <summary>A screen point to the draw plane (metres), through the tilt and rotation of the last frame.</summary>
        private bool ScreenToGround(float sx, float sy, out GeoPoint p)
        {
            p = default;
            if (_lastPlane == null || _lastScale <= 0) return false;
            double fx = sx, fy = sy;
            MapPerspective persp = _lastPersp;
            if (persp != null && !persp.IsFlat && !persp.ToFlat(sx, sy, out fx, out fy)) return false;
            double right = (fx - _frameCx) / _lastScale, forward = (_frameCy - fy) / _lastScale;
            double de = right * _frameCos + forward * _frameSin;
            double dn = forward * _frameCos - right * _frameSin;
            p = new GeoPoint(_lastCentre.Northing + dn, _lastCentre.Easting + de);
            return true;
        }

        // ---------------------------------------------------------------- drawing

        /// <summary>Editor corner to screen, or false beyond the horizon of a tilted map.</summary>
        private bool EditorToScreen(GeoPoint c, LocalPlane draw, MapPerspective persp, out float x, out float y)
        {
            _editor.Plane.ToWgs84(c, out double lat, out double lon);
            GeoPoint p = draw.ToLocal(lat, lon);
            double de = p.Easting - _lastCentre.Easting, dn = p.Northing - _lastCentre.Northing;
            double forward = de * _frameSin + dn * _frameCos;
            double right = de * _frameCos - dn * _frameSin;
            double fx = _frameCx + right * _lastScale, fy = _frameCy - forward * _lastScale;
            x = (float)fx;
            y = (float)fy;
            if (persp.IsFlat) return true;
            if (fy < _frameCy - persp.HorizonAbovePivot * 0.95) return false;
            persp.ToScreen(fx, fy, out double sx, out double sy);
            x = (float)sx;
            y = (float)sy;
            return true;
        }

        private void DrawEditor(Canvas canvas, GuidanceSnapshot s, MapPerspective persp)
        {
            BoundaryEditor ed = _editor;
            if (!_edPaintsReady)
            {
                _edPaintsReady = true;
                foreach (Paint p in new[] { _edLine, _edDrawLine, _edClosing }) { p.SetStyle(Paint.Style.Stroke); p.StrokeWidth = 4 * _density; }
                _edClosing.SetPathEffect(new DashPathEffect(new[] { 10 * _density, 8 * _density }, 0));
                _edHandleEdge.SetStyle(Paint.Style.Stroke);
                _edHandleEdge.StrokeWidth = 3 * _density;
                _edPlusText.TextSize = 16 * _density;
            }
            // Snapping to the field edge reaches about a fingertip on the screen, whatever the zoom.
            if (_lastScale > 0) ed.SnapMeters = 18 * _density / _lastScale;
            _cornerSpots.Clear();
            _middleSpots.Clear();
            List<GeoPoint> corners = ed.Corners;
            int n = corners.Count;
            if (n == 0) return;

            var pts = new (float X, float Y, bool Ok)[n];
            for (int i = 0; i < n; i++)
            {
                bool ok = EditorToScreen(corners[i], s.DrawPlane, persp, out float x, out float y);
                pts[i] = (x, y, ok);
            }

            // Outline: closed while editing; while drawing open, with a dashed line back to the first corner.
            using (var path = new Path())
            {
                bool started = false;
                for (int i = 0; i < n; i++)
                {
                    if (!pts[i].Ok) { started = false; continue; }
                    if (!started) path.MoveTo(pts[i].X, pts[i].Y);
                    else path.LineTo(pts[i].X, pts[i].Y);
                    started = true;
                }
                if (!ed.Drawing && n >= 3 && pts[0].Ok && pts[n - 1].Ok)
                {
                    path.Close();
                    canvas.DrawPath(path, _edFill);
                }
                canvas.DrawPath(path, ed.Drawing ? _edDrawLine : _edLine);
            }
            if (ed.Drawing && n >= 3 && pts[0].Ok && pts[n - 1].Ok)
                canvas.DrawLine(pts[n - 1].X, pts[n - 1].Y, pts[0].X, pts[0].Y, _edClosing);

            // "+" in the middle of each edge: tap to add a corner there.
            int edges = ed.Drawing ? n - 1 : n;
            float pr = 10 * _density;
            for (int i = 0; i < edges && n >= 2; i++)
            {
                var a = pts[i];
                var b = pts[(i + 1) % n];
                if (!a.Ok || !b.Ok) continue;
                float mx = (a.X + b.X) / 2, my = (a.Y + b.Y) / 2;
                // Only where the edge is long enough on screen to tell the "+" from the corners.
                if ((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) < (70 * _density) * (70 * _density)) continue;
                canvas.DrawCircle(mx, my, pr, _edPlus);
                canvas.DrawCircle(mx, my, pr, _edHandleEdge);
                canvas.DrawText("+", mx, my + 5.5f * _density, _edPlusText);
                _middleSpots.Add((i, mx, my));
            }

            // Corners: big round handles to drag.
            float r = 12 * _density;
            for (int i = 0; i < n; i++)
            {
                _cornerSpots.Add(pts[i].Ok ? (pts[i].X, pts[i].Y) : (float.NaN, float.NaN));
                if (!pts[i].Ok) continue;
                canvas.DrawCircle(pts[i].X, pts[i].Y, i == _drag ? r * 1.3f : r, i == _drag ? _edHandleDrag : _edHandle);
                canvas.DrawCircle(pts[i].X, pts[i].Y, i == _drag ? r * 1.3f : r, _edHandleEdge);
            }
        }
    }
}
