using System;
using System.Collections.Generic;
using System.Linq;
using Android.Content;
using Android.Graphics;
using Android.Views;
using AgOpenGPS.Mobile.Core.Guidance;

namespace AgOpenGPS.Droid
{
    /// <summary>
    /// Driving view, heading up (or north up / turned by hand), flat or tilted to see far ahead:
    /// the vehicle sits low in the middle, the current pass is bold, neighbouring passes thin, and
    /// a line being recorded is drawn in orange.
    /// </summary>
    public sealed partial class GuidanceView : View
    {
        private readonly Paint _current = Stroke(Palette.CurrentPass, 5);
        private readonly Paint _other = Stroke(Palette.OtherPass, 2);
        private readonly Paint _refLine = Stroke(Palette.RefLine, 3);
        private readonly Paint _recording = Stroke(Palette.Recording, 4);
        private readonly Paint _boundary = Stroke(Palette.Boundary, 3);
        private readonly Paint _boundaryRec = Stroke(Palette.BoundaryRecording, 4);
        private readonly Paint _tram = Stroke("#FF9800", 2.5f);
        private readonly Paint _holeFill = new Paint(PaintFlags.AntiAlias) { Color = Color.Argb(110, 69, 39, 160) };
        private readonly Paint _vehicle = Fill(Palette.Vehicle);
        private readonly Paint _vehicleEdge = Stroke(Palette.VehicleEdge, 2);
        private readonly Paint _pointA = Fill("#FF7043");
        private readonly Paint _cornerDot = Fill("#4DD0E1");
        private readonly Paint _headland = Stroke(Palette.Headland, 2.5f);
        // The headland turn: dashed while planned, solid while followed, red when it does not fit.
        private readonly Paint _uturn = new Paint { Color = Color.ParseColor("#FFD600"), StrokeWidth = 3, AntiAlias = true };
        private readonly Paint _uturnBlocked = new Paint { Color = Color.ParseColor("#E53935"), StrokeWidth = 3, AntiAlias = true };
        private readonly Paint _abDot = Fill(Palette.RefLine);
        private readonly Paint _abText = new Paint(PaintFlags.AntiAlias) { Color = Color.White, TextAlign = Paint.Align.Center, FakeBoldText = true };
        private readonly Paint _goal = Fill(Palette.Goal);
        private readonly Paint _goalLine = Stroke(Palette.Goal, 1.5f);
        private readonly Paint _hint = new Paint(PaintFlags.AntiAlias) { Color = Color.ParseColor(Palette.Hint), TextAlign = Paint.Align.Center };
        private GuidanceSnapshot _snap;
        /// <summary>Satellite map source, or null for no map.</summary>
        public MapTileProvider Map { get; set; }
        public string MapAttribution { get; set; } = "";
        /// <summary>Most detailed zoom level requested from the map source; closer views enlarge it.</summary>
        public int MapMaxZoom { get; set; } = MapTiles.MaxZoom;
        private readonly Paint _mapPaint = new Paint { FilterBitmap = true };
        private readonly Paint _scaleText = new Paint(PaintFlags.AntiAlias) { Color = Color.ParseColor("#CFD8DC") };
        private readonly Paint _attribution = new Paint(PaintFlags.AntiAlias) { Color = Color.ParseColor("#CFD8DC"), TextAlign = Paint.Align.Right };

        /// <summary>Field markers to show (stones, wet spots...), or null.</summary>
        public IReadOnlyList<AgOpenGPS.Mobile.Core.FieldMarker> Markers { get; set; }
        /// <summary>A marker was tapped on the map.</summary>
        public event Action<AgOpenGPS.Mobile.Core.FieldMarker> MarkerTapped;
        private readonly List<(AgOpenGPS.Mobile.Core.FieldMarker Marker, float X, float Y)> _markerSpots = new List<(AgOpenGPS.Mobile.Core.FieldMarker, float, float)>();
        private readonly Paint _markerText = new Paint(PaintFlags.AntiAlias) { Color = Color.White, TextAlign = Paint.Align.Center, FakeBoldText = true };
        private readonly Paint _markerEdge = new Paint(PaintFlags.AntiAlias) { Color = Color.White };

        private static string MarkerColour(AgOpenGPS.Mobile.Core.MarkerKind k)
        {
            switch (k)
            {
                case AgOpenGPS.Mobile.Core.MarkerKind.Stone: return "#8D6E63";
                case AgOpenGPS.Mobile.Core.MarkerKind.WetSpot: return "#1E88E5";
                case AgOpenGPS.Mobile.Core.MarkerKind.Pole: return "#E53935";
                case AgOpenGPS.Mobile.Core.MarkerKind.Drain: return "#00897B";
                default: return "#8E24AA";
            }
        }

        /// <summary>A tap on the map: the marker under the finger (within 32 dp), if any.</summary>
        private bool TapAt(float x, float y)
        {
            float best = 32 * _density;
            AgOpenGPS.Mobile.Core.FieldMarker hit = null;
            foreach (var (m, mx, my) in _markerSpots)
            {
                float d = (float)Math.Sqrt((mx - x) * (mx - x) + (my - y) * (my - y));
                if (d < best) { best = d; hit = m; }
            }
            if (hit == null) return false;
            MarkerTapped?.Invoke(hit);
            return true;
        }

        /// <summary>The vehicle picture, and the implement's width and place for the pictures that show it (Settings).</summary>
        public VehiclePicture Picture { get; set; } = VehiclePicture.Arrow;
        public double ToolWidth { get; set; } = 6;
        public double ToolBehind { get; set; }
        public double ToolRight { get; set; }

        /// <summary>Draw the worked area (Settings).</summary>
        public bool ShowCoverage { get; set; } = true;
        private readonly Dictionary<long, (int Version, Bitmap Bitmap)> _tileCache = new Dictionary<long, (int, Bitmap)>();
        private CoverageMap _cachedMap;
        // Smoothed: the 25 cm cells are blended on screen, so edges at a slight angle to the grid look
        // soft instead of like a saw (each step of the grid is a long tooth at a small angle).
        private readonly Paint _tilePaint = new Paint(PaintFlags.FilterBitmap) { FilterBitmap = true };
        private static readonly int Worked = Color.Argb(110, 102, 187, 106).ToArgb();
        private static readonly int Twice = Color.Argb(140, 239, 83, 80).ToArgb();
        /// <summary>Planter row colours on the worked area: warning yellow, alarm a strong red (stronger than overlap).</summary>
        internal static readonly int RowWarn = Color.Argb(190, 253, 216, 53).ToArgb();
        internal static readonly int RowAlarm = Color.Argb(215, 213, 0, 0).ToArgb();
        private float _density;

        public GuidanceView(Context context) : base(context)
        {
            _density = context.Resources.DisplayMetrics.Density;
            _attribution.TextSize = global::Android.Util.TypedValue.ApplyDimension(global::Android.Util.ComplexUnitType.Sp, 10, context.Resources.DisplayMetrics);
            _attribution.SetShadowLayer(2, 0, 0, Color.Black);
            _scaleText.TextSize = _attribution.TextSize * 1.2f;
            _scaleText.SetShadowLayer(2, 0, 0, Color.Black);
            SetUpGestures(context);
            _headland.SetPathEffect(new DashPathEffect(new[] { 14 * _density, 9 * _density }, 0));
            _uturnBlocked.SetPathEffect(new DashPathEffect(new[] { 10 * _density, 6 * _density }, 0));
            foreach (Paint p in new[] { _uturn, _uturnBlocked })
            {
                p.SetStyle(Paint.Style.Stroke);
                p.StrokeWidth *= _density;
            }
            _abText.TextSize = 13 * _density;
            _hint.TextSize = global::Android.Util.TypedValue.ApplyDimension(global::Android.Util.ComplexUnitType.Sp, 18, context.Resources.DisplayMetrics);
            foreach (Paint p in new[] { _current, _other, _refLine, _recording, _boundary, _boundaryRec, _vehicleEdge, _goalLine, _headland, _tram }) p.StrokeWidth *= _density;
        }

        public void Show(GuidanceSnapshot snap)
        {
            _snap = snap;
            Invalidate();
        }

        // ---------------------------------------------------------------- camera

        public const double MinViewMeters = 5, MaxViewMeters = 5000;

        private bool _follow = true;
        private double _zoom = 1.0;                       // multiplies the default width of the view
        private double _camLat = double.NaN, _camLon;     // free camera centre
        private double _camRotation;                      // direction shown as "up" when not heading up
        // Kept across screen rebuilds (language or colour change): the driver's chosen view.
        /// <summary>Pixels at the bottom of the map covered by an overlay (the planter strip); the followed tractor is drawn above them. 0 for none.</summary>
        public float BottomReserved { get; set; }

        private static double _tilt;                      // 0 = flat; see MapPerspective
        private static bool _rotationLocked;              // true: "up" is _camRotation also while following
        private static double _lockedRotation;
        /// <summary>Tilt steps of the 3D button, degrees.</summary>
        public static readonly double[] TiltSteps = { 0, 40, 60 };
        private MapPerspective _lastPersp;

        /// <summary>Map tilt in degrees (0 = flat, top-down).</summary>
        public double Tilt => _tilt;

        /// <summary>Direction shown as "up" in the last frame, degrees true (0 = north up).</summary>
        public double ShownRotation => _lastRotation;

        /// <summary>The map is fixed with north up (not turning with the tractor).</summary>
        public bool NorthUp => (!_follow || _rotationLocked) && Math.Abs(LocalPlane.AngleDiff(_follow ? _lockedRotation : _camRotation, 0)) < 0.5;

        /// <summary>3D button: flat, tilted, far ahead, flat again.</summary>
        public void CycleTilt()
        {
            int i = 0;
            while (i < TiltSteps.Length && TiltSteps[i] <= _tilt + 0.5) i++;
            _tilt = i < TiltSteps.Length ? TiltSteps[i] : 0;
            Invalidate();
        }

        /// <summary>Compass: north up; tapped again while following, back to the driving direction up.</summary>
        public void ToggleNorthUp()
        {
            if (!_follow) _camRotation = 0;               // a map moved by hand: just turn it north up
            else if (NorthUp) _rotationLocked = false;    // following: back to heading up
            else
            {
                _rotationLocked = true;
                _lockedRotation = 0;
            }
            Invalidate();
        }

        /// <summary>Two-finger twist. While following heading up, the map stops turning with the tractor.</summary>
        private void RotateBy(double degrees)
        {
            if (_follow)
            {
                if (!_rotationLocked)
                {
                    _rotationLocked = true;
                    _lockedRotation = _lastRotation;
                }
                _lockedRotation = LocalPlane.Wrap360(_lockedRotation + degrees);
            }
            else _camRotation = LocalPlane.Wrap360(_camRotation + degrees);
            Invalidate();
        }

        private void TiltBy(double degrees)
        {
            _tilt = Math.Max(0, Math.Min(MapPerspective.MaxTiltDegrees, _tilt + degrees));
            Invalidate();
        }
        private GestureDetector _gestures;

        // The camera of the last frame, for turning finger movements into metres.
        private float _lastScale = 1;
        private double _lastRotation;
        private GeoPoint _lastCentre;
        private LocalPlane _lastPlane;

        /// <summary>True while the view follows the tractor (heading up); false after moving the map by hand.</summary>
        public bool Following => _follow;

        /// <summary>Back to following the tractor, at the default zoom.</summary>
        public void Follow()
        {
            _follow = true;
            _zoom = 1.0;
            _rotationLocked = false;
            Invalidate();
        }

        /// <summary>Zooms in (factor above 1) or out (below 1), in either mode.</summary>
        public void ZoomBy(double factor)
        {
            _zoom /= factor;
            Invalidate();
        }

        /// <summary>Shows the whole field (or the line), north up, and stops following.</summary>
        public bool ShowWholeField()
        {
            GuidanceSnapshot s = _snap;
            if (s?.DrawPlane == null || !FitAll(s, out GeoPoint centre, out double meters)) return false;
            s.DrawPlane.ToWgs84(centre, out _camLat, out _camLon);
            _camRotation = 0;
            _zoom = meters / BaseViewMeters(s);
            _follow = false;
            Invalidate();
            return true;
        }

        private static double BaseViewMeters(GuidanceSnapshot s) => Math.Max(15.0, 3.2 * Math.Max(0.5, s.PassWidth));

        /// <summary>Centre and width (metres) that show the boundary, else the passes, else the path being recorded.</summary>
        private bool FitAll(GuidanceSnapshot s, out GeoPoint centre, out double meters)
        {
            double minN = double.MaxValue, maxN = double.MinValue, minE = double.MaxValue, maxE = double.MinValue;
            void Add(IEnumerable<GeoPoint> pts)
            {
                if (pts == null) return;
                foreach (GeoPoint p in pts)
                {
                    minN = Math.Min(minN, p.Northing); maxN = Math.Max(maxN, p.Northing);
                    minE = Math.Min(minE, p.Easting); maxE = Math.Max(maxE, p.Easting);
                }
            }
            if (s.Boundary.Count >= 3) Add(s.Boundary);
            else if (s.Recording || s.RecordingBoundary) { Add(s.RecordingPath); Add(s.BoundaryPath); }
            else if (s.ActiveLine != null && s.DrawPlane != null)
                Add(s.ActiveLine.ToLocal(s.DrawPlane)); // the line itself, not its long extensions
            // The tractor only counts without a boundary: it may be far away (another field, the simulator).
            if (s.Vehicle.HasValue && s.Boundary.Count < 3) Add(new[] { s.Vehicle.Value });

            centre = new GeoPoint((minN + maxN) / 2, (minE + maxE) / 2);
            if (minN > maxN) { meters = 0; return false; }
            double w = maxE - minE, h = maxN - minN;
            double aspect = Height > 0 ? (double)Width / Height : 1.5;
            meters = Math.Max(30, Math.Max(w, h * aspect) * 1.15);
            return true;
        }

        private void SetUpGestures(Context context)
        {
            _gestures = new GestureDetector(context, new PanListener(this));
        }

        private enum TwoFinger { Undecided, Tilt, Free }
        private TwoFinger _twoFinger;
        private double _startAngle, _lastAngle, _startSpan, _lastSpan;
        private float _startMidY, _lastMidX, _lastMidY;
        private bool _rotating, _rebase;

        // A second finger touched during this gesture: the map does not pan with one finger again until
        // all fingers are up, so lifting the fingers one after the other does not throw the map sideways.
        private bool _multiTouch;

        public override bool OnTouchEvent(MotionEvent e)
        {
            if (EditorTouch(e)) return true;
            MotionEventActions action = e.ActionMasked;
            if (action == MotionEventActions.Down)
            {
                _multiTouch = false;
                _flingId++; // a touch stops a gliding map
            }
            if (action == MotionEventActions.PointerDown && !_multiTouch)
            {
                _multiTouch = true;
                // End the one-finger gesture (pan, long press, tap) that the first finger began.
                MotionEvent cancel = MotionEvent.Obtain(e);
                cancel.Action = MotionEventActions.Cancel;
                _gestures.OnTouchEvent(cancel);
                cancel.Recycle();
            }
            if (e.PointerCount >= 2) TwoFingers(e);
            else if (!_multiTouch) _gestures.OnTouchEvent(e);
            if (action == MotionEventActions.Up || action == MotionEventActions.Cancel) _multiTouch = false;
            return true;
        }

        /// <summary>
        /// Two fingers, like a phone map: pinch zooms around the point between the fingers, moving
        /// them pans, a clear twist (20 degrees) turns the map while zoom goes on. Sliding both fingers
        /// up or down without pinching tilts it.
        /// </summary>
        private void TwoFingers(MotionEvent e)
        {
            MotionEventActions action = e.ActionMasked;
            float x0 = e.GetX(0), y0 = e.GetY(0), x1 = e.GetX(1), y1 = e.GetY(1);
            double angle = Math.Atan2(y1 - y0, x1 - x0) * 180.0 / Math.PI;
            double span = Math.Max(1, Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0)));
            float midX = (x0 + x1) / 2, midY = (y0 + y1) / 2;
            if (action == MotionEventActions.PointerDown)
            {
                _twoFinger = TwoFinger.Undecided;
                _rotating = false;
                _startAngle = angle;
                _startSpan = span;
                _startMidY = midY;
                _rebase = true;
            }
            // A finger joined or left: carry on from where the fingers are now, without a jump.
            if (action == MotionEventActions.PointerUp || action == MotionEventActions.PointerDown || _rebase)
            {
                _rebase = action == MotionEventActions.PointerUp; // the next move has other fingers
                _lastAngle = angle;
                _lastSpan = span;
                _lastMidX = midX;
                _lastMidY = midY;
                return;
            }
            if (action != MotionEventActions.Move) return;

            if (_twoFinger == TwoFinger.Undecided)
            {
                double turned = Math.Abs(LocalPlane.AngleDiff(angle, _startAngle));
                double stretched = Math.Abs(span / _startSpan - 1);
                float slid = Math.Abs(midY - _startMidY);
                if (slid > 20 * _density && turned < 8 && stretched < 0.08)
                {
                    _twoFinger = TwoFinger.Tilt;
                    _lastMidY = _startMidY; // the slide so far counts too: no dead start
                }
                else if (stretched > 0.04 || turned > 6 || Math.Abs(midX - _lastMidX) > 12 * _density)
                {
                    _twoFinger = TwoFinger.Free;
                    _lastSpan = _startSpan; // the pinch so far counts too
                }
            }

            if (_twoFinger == TwoFinger.Tilt)
            {
                TiltBy((_lastMidY - midY) / _density * 0.25); // slide up = lean back
            }
            else if (_twoFinger == TwoFinger.Free)
            {
                ZoomAt(midX, midY, span / _lastSpan);
                if (!_rotating && Math.Abs(LocalPlane.AngleDiff(angle, _startAngle)) > 20) _rotating = true;
                if (_rotating) RotateAt(midX, midY, -LocalPlane.AngleDiff(angle, _lastAngle));
                // Moving both fingers moves the map (not while it follows the tractor: that keeps the tractor).
                if (!_follow) Pan(midX, midY, _lastMidX - midX, _lastMidY - midY);
            }
            _lastAngle = angle;
            _lastSpan = span;
            _lastMidX = midX;
            _lastMidY = midY;
        }

        /// <summary>Zooms keeping the ground under (sx, sy) where it is (around the tractor while following).</summary>
        private void ZoomAt(float sx, float sy, double factor)
        {
            if (factor <= 0 || Math.Abs(factor - 1) < 1e-4) return;
            if (_follow || _lastPlane == null || double.IsNaN(_camLat) || !ScreenToGround(sx, sy, out GeoPoint g))
            {
                ZoomBy(factor);
                return;
            }
            // Keep within the zoom limits, so the point under the fingers really stays put.
            double before = _zoom;
            ZoomBy(factor);
            if (_snap != null) _zoom = Math.Max(MinViewMeters / BaseViewMeters(_snap), Math.Min(MaxViewMeters / BaseViewMeters(_snap), _zoom));
            double k = before / _zoom; // the real factor
            GeoPoint c = _lastPlane.ToLocal(_camLat, _camLon);
            var moved = new GeoPoint(g.Northing + (c.Northing - g.Northing) / k, g.Easting + (c.Easting - g.Easting) / k);
            _lastPlane.ToWgs84(moved, out _camLat, out _camLon);
            _lastCentre = moved;
            _lastScale = (float)(_lastScale * k);
        }

        /// <summary>Turns the map by <paramref name="degrees"/> around the point (sx, sy) (around the tractor while following).</summary>
        private void RotateAt(float sx, float sy, double degrees)
        {
            if (Math.Abs(degrees) < 1e-6) return;
            if (_follow || _lastPlane == null || double.IsNaN(_camLat) || !ScreenToGround(sx, sy, out GeoPoint g))
            {
                RotateBy(degrees);
                return;
            }
            GeoPoint c = _lastPlane.ToLocal(_camLat, _camLon);
            // "Up" turns by the angle; the ground point keeps its place on the screen when the centre's
            // offset from it turns the same way (a bearing turned clockwise by the angle).
            double a = degrees * Math.PI / 180;
            double de = c.Easting - g.Easting, dn = c.Northing - g.Northing;
            var moved = new GeoPoint(g.Northing - de * Math.Sin(a) + dn * Math.Cos(a), g.Easting + de * Math.Cos(a) + dn * Math.Sin(a));
            _lastPlane.ToWgs84(moved, out _camLat, out _camLon);
            _lastCentre = moved;
            RotateBy(degrees);
            // Until the next frame is drawn, further finger moves use the new rotation.
            double h = _camRotation * Math.PI / 180;
            _frameSin = Math.Sin(h);
            _frameCos = Math.Cos(h);
        }

        // ---------------------------------------------------------------- fling: the map glides on

        private int _flingId;

        private void StartFling(float x, float y, float vx, float vy)
        {
            if (_follow || Editor != null) return;
            int id = ++_flingId;
            long last = Java.Lang.JavaSystem.NanoTime();
            void Step()
            {
                if (id != _flingId) return;
                long now = Java.Lang.JavaSystem.NanoTime();
                float dt = Math.Min(0.05f, (now - last) / 1e9f);
                last = now;
                Pan(x, y, -vx * dt, -vy * dt);
                float decay = (float)Math.Exp(-4.0 * dt); // about a second to stop
                vx *= decay;
                vy *= decay;
                if (vx * vx + vy * vy > 40 * 40 * _density * _density) PostOnAnimation(new Java.Lang.Runnable(Step));
            }
            PostOnAnimation(new Java.Lang.Runnable(Step));
        }

        /// <summary>Moves the map with the finger. Leaves "follow" and keeps the current rotation, so it holds still.</summary>
        private void Pan(float x, float y, float distanceX, float distanceY)
        {
            if (_lastPlane == null) return;
            // On a tilted map a finger far up the screen moves a lot of ground: go through the perspective.
            float dx = distanceX, dy = distanceY;
            MapPerspective persp = _lastPersp;
            if (persp != null && !persp.IsFlat
                && persp.ToFlat(x, y, out double fx1, out double fy1) && persp.ToFlat(x + distanceX, y + distanceY, out double fx0, out double fy0))
            {
                dx = (float)(fx0 - fx1);
                dy = (float)(fy0 - fy1);
            }
            GeoPoint c = _lastCentre;
            if (_follow)
            {
                _follow = false;
                _camRotation = _lastRotation;
                _rotationLocked = false;
            }
            else if (!double.IsNaN(_camLat))
            {
                c = _lastPlane.ToLocal(_camLat, _camLon);
            }

            double h = _camRotation * Math.PI / 180.0;
            double right = dx / _lastScale, forward = -dy / _lastScale;
            double de = right * Math.Cos(h) + forward * Math.Sin(h);
            double dn = -right * Math.Sin(h) + forward * Math.Cos(h);
            _lastPlane.ToWgs84(new GeoPoint(c.Northing + dn, c.Easting + de), out _camLat, out _camLon);
            Invalidate();
        }

        private sealed class PanListener : GestureDetector.SimpleOnGestureListener
        {
            private readonly GuidanceView _v;
            public PanListener(GuidanceView v) { _v = v; }
            public override bool OnDown(MotionEvent e) => true;
            public override bool OnFling(MotionEvent e1, MotionEvent e2, float velocityX, float velocityY)
            {
                _v.StartFling(e2.GetX(), e2.GetY(), velocityX, velocityY);
                return true;
            }

            public override bool OnScroll(MotionEvent e1, MotionEvent e2, float distanceX, float distanceY)
            {
                _v.Pan(e2.GetX(), e2.GetY(), distanceX, distanceY);
                return true;
            }
            // While a boundary is edited every tap counts at once (quick taps add corners); no double-tap zoom.
            public override bool OnSingleTapUp(MotionEvent e) => _v.Editor != null && _v.EditorTap(e.GetX(), e.GetY());
            public override bool OnSingleTapConfirmed(MotionEvent e) => _v.Editor == null && _v.TapAt(e.GetX(), e.GetY());

            public override bool OnDoubleTap(MotionEvent e)
            {
                if (_v.Editor == null) _v.ZoomBy(2);
                return true;
            }
        }

        // ---------------------------------------------------------------- drawing

        protected override void OnDraw(Canvas canvas)
        {
            base.OnDraw(canvas);
            canvas.DrawColor(Color.ParseColor(Palette.MapBackground));
            GuidanceSnapshot s = _snap;
            // Drawing a boundary with no position and no field yet: the editor's plane places the map.
            if (s != null && s.DrawPlane == null && Editor != null) s.DrawPlane = Editor.Plane;

            if (s?.DrawPlane == null)
            {
                canvas.DrawText(s == null || s.Fix == null ? Tr.T("Waiting for position") : Tr.T("No position fix"), Width / 2f, Height / 2f, _hint);
                return;
            }

            double vehicleHeading = !double.IsNaN(s.VehicleHeading) ? s.VehicleHeading
                : s.Result != null ? s.Result.TravelLineHeading : 0;
            _zoom = Math.Max(MinViewMeters / BaseViewMeters(s), Math.Min(MaxViewMeters / BaseViewMeters(s), _zoom));
            double viewMeters = BaseViewMeters(s) * _zoom;
            float scale = (float)(Width / viewMeters);

            // Camera: follow the tractor (heading up, tractor low in the view), or free (centre and rotation set by hand).
            GeoPoint v;
            double heading;
            float cx = Width / 2f, cy;
            // Tilted, the tractor sits lower, so the far view ahead gets the room.
            float tiltShare = (float)(_tilt / MapPerspective.MaxTiltDegrees);
            if (_follow && s.Vehicle.HasValue)
            {
                v = s.Vehicle.Value;
                heading = _rotationLocked ? _lockedRotation : vehicleHeading;
                cy = Height * (0.68f + 0.14f * tiltShare);
                // Something lies over the bottom of the map (the planter strip): the tractor moves up
                // so it stays above it, with room for its own picture behind the antenna.
                if (BottomReserved > 0)
                {
                    float room = Math.Max(48 * _density, Height * 0.07f);
                    cy = Math.Max(Height * 0.42f, Math.Min(cy, Height - BottomReserved - room));
                }
            }
            else if (!_follow && !double.IsNaN(_camLat))
            {
                v = s.DrawPlane.ToLocal(_camLat, _camLon);
                heading = _camRotation;
                cy = Height * (0.5f + 0.25f * tiltShare);
            }
            else if (FitAll(s, out GeoPoint centre, out double meters))
            {
                // No position yet: show the field (or line) until there is one.
                v = centre;
                heading = 0;
                scale = (float)(Width / Math.Max(meters, viewMeters));
                cy = Height / 2f;
            }
            else
            {
                canvas.DrawText(Tr.T("Waiting for position"), Width / 2f, Height / 2f, _hint);
                return;
            }
            _lastScale = scale;
            _lastRotation = heading;
            _lastCentre = v;
            _lastPlane = s.DrawPlane;

            double h = heading * Math.PI / 180.0;
            double sin = Math.Sin(h), cos = Math.Cos(h);
            _frameSin = sin; _frameCos = cos; _frameCx = cx; _frameCy = cy;

            // The tilt is one matrix over the whole flat drawing; text on top is drawn after it.
            var persp = new MapPerspective(_tilt, cx, cy, 1.5 * Math.Max(1, Height));
            _lastPersp = persp;
            GroundBounds(persp, v, sin, cos, scale, cx, cy, viewMeters, out double minN, out double maxN, out double minE, out double maxE);
            canvas.Save();
            if (!persp.IsFlat)
            {
                var m = new Matrix();
                m.SetValues(persp.MatrixValues());
                canvas.Concat(m);
            }

            void ToScreen(GeoPoint p, out float x, out float y)
            {
                double de = p.Easting - v.Easting, dn = p.Northing - v.Northing;
                double forward = de * sin + dn * cos;
                double right = de * cos - dn * sin;
                x = cx + (float)(right * scale);
                y = cy - (float)(forward * scale);
            }

            void DrawLine(List<GeoPoint> pts, Paint paint, bool closed = false)
            {
                if (pts == null || pts.Count < 2) return;
                using (var path = new Path())
                {
                    ToScreen(pts[0], out float x, out float y);
                    path.MoveTo(x, y);
                    for (int i = 1; i < pts.Count; i++)
                    {
                        ToScreen(pts[i], out x, out y);
                        path.LineTo(x, y);
                    }
                    if (closed) path.Close();
                    canvas.DrawPath(path, paint);
                }
            }

            // Back to front: satellite map, worked area, boundary, lines, tractor.
            DrawMap(canvas, s, v, heading, scale, cx, cy, minN, maxN, minE, maxE);
            DrawCoverage(canvas, s, v, heading, scale, cx, cy, minN, maxN, minE, maxE);

            DrawLine(s.Boundary, _boundary, closed: true);
            DrawLine(s.HeadlandLine, _headland, closed: true);
            // Obstacles: shaded, edged like the boundary, with their own headland ring.
            foreach (List<GeoPoint> hole in s.Holes)
            {
                if (hole.Count < 3) continue;
                using (var path = new Path())
                {
                    ToScreen(hole[0], out float hx, out float hy);
                    path.MoveTo(hx, hy);
                    for (int i = 1; i < hole.Count; i++) { ToScreen(hole[i], out hx, out hy); path.LineTo(hx, hy); }
                    path.Close();
                    canvas.DrawPath(path, _holeFill);
                }
                DrawLine(hole, _boundary, closed: true);
            }
            foreach (List<GeoPoint> ring in s.HoleHeadlands) DrawLine(ring, _headland, closed: true);
            if (s.UTurnPath.Count >= 2)
            {
                _uturn.SetPathEffect(s.UTurnActive ? null : new DashPathEffect(new[] { 10 * _density, 6 * _density }, 0));
                DrawLine(s.UTurnPath, s.UTurnBlocked ? _uturnBlocked : _uturn);
            }
            if (s.RecordingBoundary)
            {
                DrawLine(s.BoundaryPath, _boundaryRec);
                // Corner mode: the first BoundaryCorners points are the marked corners.
                for (int i = 0; i < s.BoundaryCorners && i < s.BoundaryPath.Count; i++)
                {
                    ToScreen(s.BoundaryPath[i], out float kx, out float ky);
                    canvas.DrawCircle(kx, ky, 7 * _density, _cornerDot);
                }
            }

            // Tramlines: the sprayer's two wheel tracks.
            foreach (TramlineShape t in s.Tramlines)
            {
                DrawLine(t.Left, _tram);
                DrawLine(t.Right, _tram);
            }

            int current = s.Result?.Pass ?? 0;
            foreach (PassShape pass in s.Passes)
            {
                if (pass.Pass == current) continue;
                DrawLine(pass.Points, pass.Pass == 0 ? _refLine : _other);
            }
            foreach (PassShape pass in s.Passes)
            {
                if (pass.Pass == current) DrawLine(pass.Points, _current);
            }

            if (s.Recording && s.RecordingPath.Count > 0)
            {
                DrawLine(s.RecordingPath, _recording);
                ToScreen(s.RecordingPath[0], out float ax, out float ay);
                canvas.DrawCircle(ax, ay, 8 * _density, _pointA);
            }

            // A and B of the active line: where it was recorded.
            void Marker(GeoPoint? p, string letter)
            {
                if (!p.HasValue) return;
                ToScreen(p.Value, out float mx, out float my);
                canvas.DrawCircle(mx, my, 11 * _density, _abDot);
                canvas.DrawText(letter, mx, my + 4.5f * _density, _abText);
            }
            Marker(s.LineA, "A");
            Marker(s.LineB, "B");

            if (s.Vehicle.HasValue)
            {
                ToScreen(s.Vehicle.Value, out float tx, out float ty);

                // Goal point ahead on the pass: where the lightbar steers to.
                if (s.Steer != null)
                {
                    ToScreen(s.Steer.GoalPoint, out float gx, out float gy);
                    canvas.DrawLine(tx, ty, gx, gy, _goalLine);
                    canvas.DrawCircle(gx, gy, 6 * _density, _goal);
                }

                // The vehicle, pointing the way it drives (the picture chosen in Settings).
                canvas.Save();
                canvas.Translate(tx, ty);
                canvas.Rotate((float)(vehicleHeading - heading));
                VehicleDrawer.Draw(canvas, Picture, _density, scale, ToolWidth, ToolBehind, ToolRight, _vehicle, _vehicleEdge);
                canvas.Restore();
            }

            canvas.Restore(); // end of the tilted drawing
            if (Editor != null) DrawEditor(canvas, s, persp);

            // Field markers: round pins with a letter, drawn upright also on a tilted map.
            _markerSpots.Clear();
            IReadOnlyList<AgOpenGPS.Mobile.Core.FieldMarker> markers = Markers;
            if (markers != null && markers.Count > 0 && Editor == null)
            {
                float r = 11 * _density;
                _markerText.TextSize = 12 * _density;
                foreach (AgOpenGPS.Mobile.Core.FieldMarker m in markers)
                {
                    ToScreen(s.DrawPlane.ToLocal(m.Latitude, m.Longitude), out float fx, out float fy);
                    if (!persp.IsFlat && fy < cy - persp.HorizonAbovePivot * 0.95) continue; // beyond the horizon
                    persp.ToScreen(fx, fy, out double sx, out double sy);
                    float px = (float)sx, py = (float)sy;
                    if (px < -r || py < -r || px > Width + r || py > Height + r) continue;
                    using (var fill = new Paint(PaintFlags.AntiAlias) { Color = Color.ParseColor(MarkerColour(m.Kind)) })
                    {
                        canvas.DrawCircle(px, py, r + 2 * _density, _markerEdge);
                        canvas.DrawCircle(px, py, r, fill);
                    }
                    string letter = Tr.T(AgOpenGPS.Mobile.Core.FieldMarker.KindName(m.Kind)).Substring(0, 1).ToUpperInvariant();
                    canvas.DrawText(letter, px, py + 4.5f * _density, _markerText);
                    _markerSpots.Add((m, px, py));
                }
            }

            if (!persp.IsFlat)
            {
                // Haze towards the top: far away fades out instead of ending in a hard edge.
                using (var haze = new Paint())
                {
                    int bg = Color.ParseColor(Palette.MapBackground).ToArgb() & 0x00FFFFFF;
                    haze.SetShader(new LinearGradient(0, 0, 0, Height * 0.18f,
                        new Color(bg | unchecked((int)0xFF000000)), new Color(bg), Shader.TileMode.Clamp));
                    canvas.DrawRect(0, 0, Width, Height * 0.18f, haze);
                }
            }
            if (Map != null && !string.IsNullOrEmpty(MapAttribution))
                canvas.DrawText(MapAttribution, Width - 6 * _density, Height - 6 * _density, _attribution);

            if (s.ActiveLine == null && !s.ContourGuidance && !s.Recording && !s.RecordingBoundary && s.Boundary.Count < 3 && Editor == null)
                canvas.DrawText(Tr.T("No line: press A, drive, press B"), Width / 2f, Height * 0.2f, _hint);

            // Scale: the width of the view in metres.
            canvas.DrawText(viewMeters >= 1000 ? Tr.F("{0:0.0} km wide", viewMeters / 1000) : Tr.F("{0:0} m wide", viewMeters),
                10 * _density, Height - 8 * _density, _scaleText);
        }

        /// <summary>
        /// The ground the screen shows (draw plane, metres), from its four corners. Tilted, the top
        /// corners reach far ahead; that is limited to 30 view widths.
        /// </summary>
        private void GroundBounds(MapPerspective persp, GeoPoint v, double sin, double cos, float scale, float cx, float cy,
            double viewMeters, out double minN, out double maxN, out double minE, out double maxE)
        {
            minN = minE = double.MaxValue;
            maxN = maxE = double.MinValue;
            double far = 30 * viewMeters * scale; // in flat pixels
            foreach (var (sx, sy) in new[] { (0f, 0f), ((float)Width, 0f), (0f, (float)Height), ((float)Width, (float)Height) })
            {
                persp.ToFlat(sx, sy, out double fx, out double fy);
                double dx = fx - cx, dy = cy - fy;
                double len = Math.Sqrt(dx * dx + dy * dy);
                if (len > far) { dx *= far / len; dy *= far / len; }
                double right = dx / scale, forward = dy / scale;
                double n = v.Northing - right * sin + forward * cos;
                double e = v.Easting + right * cos + forward * sin;
                minN = Math.Min(minN, n); maxN = Math.Max(maxN, n);
                minE = Math.Min(minE, e); maxE = Math.Max(maxE, e);
            }
        }

        /// <summary>Satellite map tiles under everything else; tiles not loaded yet are simply left out.</summary>
        /// <summary>At most this many satellite tiles at once (fewer than the memory keeps, see MapTileProvider).</summary>
        internal const int MaxMapTiles = 120;

        private void DrawMap(Canvas canvas, GuidanceSnapshot s, GeoPoint v, double heading, float scale, float cx, float cy,
            double minN, double maxN, double minE, double maxE)
        {
            MapTileProvider map = Map;
            if (map == null || s.DrawPlane == null) return;

            s.DrawPlane.ToWgs84(v, out double lat, out double lon); // the camera centre
            int zoom = MapTiles.ZoomFor(1.0 / scale, lat, MapMaxZoom);
            s.DrawPlane.ToWgs84(new GeoPoint(minN, minE), out double sLat0, out double wLon0);
            s.DrawPlane.ToWgs84(new GeoPoint(maxN, maxE), out double nLat0, out double eLon0);
            List<TileId> tiles = MapTiles.TilesFor(sLat0, wLon0, nLat0, eLon0, zoom);
            // Far ahead on a tilted map, or far zoomed out: coarser tiles, so the count stays sensible.
            while (tiles.Count > MaxMapTiles && zoom > MapTiles.MinZoom)
                tiles = MapTiles.TilesFor(sLat0, wLon0, nLat0, eLon0, --zoom);
            if (tiles.Count > MaxMapTiles) return;

            canvas.Save();
            canvas.Translate(cx, cy);
            canvas.Rotate((float)-heading);
            foreach (TileId t in tiles)
            {
                // The tile itself, or (missing at this zoom, or still loading) the matching part of a
                // coarser one, enlarged: blurry is better than a hole.
                Bitmap bmp = map.Get(t);
                Rect src = null;
                for (int up = 1; bmp == null && up <= 6 && t.Z - up >= MapTiles.MinZoom; up++)
                {
                    TileId parent = MapTiles.Parent(t, up, out int sx, out int sy, out int part);
                    bmp = map.Get(parent);
                    if (bmp == null) continue;
                    // Bitmaps may come in at another size than 256: scale the source rectangle.
                    float k = (float)bmp.Width / MapTiles.TileSize;
                    src = new Rect((int)(sx * k), (int)(sy * k), (int)((sx + part) * k), (int)((sy + part) * k));
                }
                if (bmp == null) continue;
                MapTiles.ToLatLon(t.X, t.Y, t.Z, out double nLat, out double wLon);
                MapTiles.ToLatLon(t.X + 1, t.Y + 1, t.Z, out double sLat, out double eLon);
                GeoPoint nw = s.DrawPlane.ToLocal(nLat, wLon), se = s.DrawPlane.ToLocal(sLat, eLon);
                var dst = new RectF(
                    (float)((nw.Easting - v.Easting) * scale), (float)(-(nw.Northing - v.Northing) * scale),
                    (float)((se.Easting - v.Easting) * scale) + 0.5f, (float)(-(se.Northing - v.Northing) * scale) + 0.5f);
                canvas.DrawBitmap(bmp, src, dst, _mapPaint);
            }
            canvas.Restore();
        }

        /// <summary>Worked ground: green, worked twice or more: red. Drawn under the lines.</summary>
        private void DrawCoverage(Canvas canvas, GuidanceSnapshot s, GeoPoint v, double heading, float scale, float cx, float cy,
            double minN, double maxN, double minE, double maxE)
        {
            CoverageMap map = s.Coverage;
            if (!ShowCoverage || map == null || s.DrawPlane == null)
            {
                if (_tileCache.Count > 0) ClearTileCache(); // give the memory back
                return;
            }
            if (!ReferenceEquals(map, _cachedMap))
            {
                ClearTileCache();
                _cachedMap = map;
            }

            // The map has its own plane; over a field the planes differ only by a shift.
            GeoPoint o = s.DrawPlane.ToLocal(map.Plane.OriginLatitude, map.Plane.OriginLongitude);
            double vn = v.Northing - o.Northing, ve = v.Easting - o.Easting;
            List<CoverageTileInfo> tiles = map.TilesIn(minN - o.Northing, maxN - o.Northing, minE - o.Easting, maxE - o.Easting);
            if (_tileCache.Count > 600) ClearTileCache();

            // Zoomed in, the worked strips are drawn as smooth shapes (the grid's 25 cm steps would
            // show); the grid then only adds the overlap. Zoomed out, a cell is under a pixel: grid only.
            bool shapes = false;
            if (scale >= SwathMinScale && map.HasSwaths)
            {
                _swathWorked.Clear();
                _swathRows.Clear();
                map.SwathsInView(minN - o.Northing, maxN - o.Northing, minE - o.Easting, maxE - o.Easting, _swathWorked, _swathRows);
                shapes = _swathWorked.Count <= MaxSwathQuads; // a very wide tilted view: the grid is quicker
            }

            canvas.Save();
            canvas.Translate(cx, cy);
            canvas.Rotate((float)-heading);
            if (shapes) DrawSwaths(canvas, ve, vn, scale);
            float size = (float)(CoverageMap.TileMeters * scale);
            foreach (CoverageTileInfo t in tiles)
            {
                Bitmap bmp = TileBitmap(map, t, overlapOnly: shapes);
                if (bmp == null) continue;
                float left = (float)((t.TileX * CoverageMap.TileMeters - ve) * scale);
                float bottom = (float)(-(t.TileY * CoverageMap.TileMeters - vn) * scale);
                // Slightly larger so neighbouring tiles leave no hairline gaps.
                canvas.DrawBitmap(bmp, null, new RectF(left, bottom - size, left + size + 0.5f, bottom + 0.5f), _tilePaint);
            }
            if (shapes) DrawSwathRows(canvas, ve, vn, scale);
            canvas.Restore();
        }

        /// <summary>From this many pixels per metre the worked area is drawn as shapes.</summary>
        private const float SwathMinScale = 8f;
        /// <summary>More quads than this in view (a far tilted view): the grid instead.</summary>
        private const int MaxSwathQuads = 6000;
        private readonly List<GeoPoint[]> _swathWorked = new List<GeoPoint[]>();
        private readonly List<(GeoPoint[] Quad, byte Quality)> _swathRows = new List<(GeoPoint[], byte)>();
        private readonly Path _swathPath = new Path();
        private readonly Paint _swathWorkedPaint = new Paint(PaintFlags.AntiAlias) { Color = new Color(Worked) };
        private readonly Paint _swathWarnPaint = new Paint(PaintFlags.AntiAlias) { Color = new Color(RowWarn) };
        private readonly Paint _swathAlarmPaint = new Paint(PaintFlags.AntiAlias) { Color = new Color(RowAlarm) };

        /// <summary>The quads joined into one shape (they all turn the same way), so overlapping strips are not darker and show no seams.</summary>
        private void FillQuads(Canvas canvas, IEnumerable<GeoPoint[]> quads, double ve, double vn, float scale, Paint paint)
        {
            _swathPath.Reset();
            _swathPath.SetFillType(Path.FillType.Winding);
            bool any = false;
            foreach (GeoPoint[] q in quads)
            {
                for (int i = 0; i < 4; i++)
                {
                    float x = (float)((q[i].Easting - ve) * scale), y = (float)(-(q[i].Northing - vn) * scale);
                    if (i == 0) _swathPath.MoveTo(x, y);
                    else _swathPath.LineTo(x, y);
                }
                _swathPath.Close();
                any = true;
            }
            if (any) canvas.DrawPath(_swathPath, paint);
        }

        private void DrawSwaths(Canvas canvas, double ve, double vn, float scale) =>
            FillQuads(canvas, _swathWorked, ve, vn, scale, _swathWorkedPaint);

        private void DrawSwathRows(Canvas canvas, double ve, double vn, float scale)
        {
            if (_swathRows.Count == 0) return;
            FillQuads(canvas, _swathRows.Where(r => r.Quality == CoverageMap.QualityWarn).Select(r => r.Quad), ve, vn, scale, _swathWarnPaint);
            FillQuads(canvas, _swathRows.Where(r => r.Quality == CoverageMap.QualityAlarm).Select(r => r.Quad), ve, vn, scale, _swathAlarmPaint);
        }

        private Bitmap TileBitmap(CoverageMap map, CoverageTileInfo t, bool overlapOnly = false)
        {
            long key = (((long)t.TileX << 32) | (uint)t.TileY) ^ (overlapOnly ? 0x4000_0000_0000_0000L : 0);
            if (_tileCache.TryGetValue(key, out var cached) && cached.Version == t.Version) return cached.Bitmap;

            byte[] counts = map.CopyTile(t.TileX, t.TileY);
            if (counts == null) return null;
            byte[] quality = map.CopyQuality(t.TileX, t.TileY); // planter rows, where sown with a planter monitor
            int n = CoverageMap.TileCells;
            var pixels = new int[n * n];
            for (int row = 0; row < n; row++)          // row 0 of the tile is its south edge,
                for (int col = 0; col < n; col++)      // row 0 of a bitmap is its top: flip
                {
                    byte c = counts[row * n + col];
                    byte q = quality == null ? (byte)0 : quality[row * n + col];
                    pixels[(n - 1 - row) * n + col] = overlapOnly ? (c > 1 ? Twice : 0)
                        : q == CoverageMap.QualityAlarm ? RowAlarm : q == CoverageMap.QualityWarn ? RowWarn
                        : c == 0 ? 0 : c == 1 ? Worked : Twice;
                }
            Bitmap bmp = Bitmap.CreateBitmap(pixels, n, n, Bitmap.Config.Argb8888);
            cached.Bitmap?.Recycle();
            _tileCache[key] = (t.Version, bmp);
            return bmp;
        }

        private void ClearTileCache()
        {
            foreach (var entry in _tileCache.Values) entry.Bitmap?.Recycle();
            _tileCache.Clear();
        }

        private static Paint Stroke(string color, float width)
        {
            return new Paint(PaintFlags.AntiAlias)
            {
                Color = Color.ParseColor(color),
                StrokeWidth = width,
                StrokeJoin = Paint.Join.Round,
                StrokeCap = Paint.Cap.Round,
            }.Also(p => p.SetStyle(Paint.Style.Stroke));
        }

        private static Paint Fill(string color)
        {
            return new Paint(PaintFlags.AntiAlias) { Color = Color.ParseColor(color) }.Also(p => p.SetStyle(Paint.Style.Fill));
        }
    }

    internal static class PaintExtensions
    {
        public static Paint Also(this Paint p, Action<Paint> a)
        {
            a(p);
            return p;
        }
    }
}
