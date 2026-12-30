using Android.Content;
using Android.Graphics;
using Android.Views;

namespace AgOpenGPS.Droid
{
    /// <summary>A vehicle picture on a dark tile, for choosing it in Settings (drawn as on the map).</summary>
    public sealed class VehiclePictureView : View
    {
        private VehiclePicture _picture;
        private readonly Paint _bg = new Paint(PaintFlags.AntiAlias) { Color = Color.ParseColor("#263238") };
        private readonly Paint _arrow = new Paint(PaintFlags.AntiAlias) { Color = Color.White };
        private readonly Paint _arrowEdge = new Paint(PaintFlags.AntiAlias) { Color = Color.ParseColor("#263238") };

        public VehiclePictureView(Context c, VehiclePicture picture) : base(c)
        {
            _picture = picture;
            _arrowEdge.SetStyle(Paint.Style.Stroke);
            _arrowEdge.StrokeWidth = 2 * c.Resources.DisplayMetrics.Density;
        }

        public VehiclePicture Picture
        {
            get => _picture;
            set { _picture = value; Invalidate(); }
        }

        protected override void OnDraw(Canvas canvas)
        {
            float d = Resources.DisplayMetrics.Density, w = Width, h = Height, size = System.Math.Min(w, h);
            canvas.DrawRoundRect(0, 0, w, h, 8 * d, 8 * d, _bg);
            // Sized for a tile 120 dp across; smaller tiles scale everything down.
            float k = size / (120 * d);
            canvas.Save();
            bool tractor = _picture == VehiclePicture.Tractor || _picture == VehiclePicture.TractorImplement || _picture == VehiclePicture.Classic;
            canvas.Translate(w / 2, h / 2 + (tractor ? size * 0.12f : 0));
            if (_picture == VehiclePicture.TractorImplement) canvas.Translate(0, -size * 0.1f);
            canvas.Scale(k, k);
            // About 17 dp per metre on a full tile: a 4 m tractor and a 5 m implement fit.
            VehicleDrawer.Draw(canvas, _picture, d * 1.4f, 17 * d, 5.0, 2.0, 0, _arrow, _arrowEdge);
            canvas.Restore();
        }
    }
}
