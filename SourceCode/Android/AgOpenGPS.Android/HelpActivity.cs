using System;
using System.IO;
using Android.App;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Text;
using Android.Text.Method;
using Android.Util;
using Android.Views;
using Android.Widget;
using AgOpenGPS.Mobile.Core;

namespace AgOpenGPS.Droid
{
    /// <summary>
    /// The user guide in English or Croatian: docs/user-guide.*.md and its pictures (docs/help-images),
    /// packed into the APK, so help works without internet. Its chapters are listed on the left,
    /// like the Settings sections. Starts in the app's language; the buttons switch.
    /// </summary>
    [Activity(Label = "Help", Theme = "@android:style/Theme.Material.Light.NoActionBar",
        ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout
            | ConfigChanges.SmallestScreenSize | ConfigChanges.KeyboardHidden | ConfigChanges.Keyboard)]
    public class HelpActivity : Activity
    {
        private TextView _text;
        private ScrollView _scroll;
        private Button _english, _croatian;
        private LinearLayout _menu;
        private string _language = "en";
        private int _chapter;
        private System.Collections.Generic.List<HelpText.Chapter> _chapters = new System.Collections.Generic.List<HelpText.Chapter>();
        private int _textWidth;

        protected override void OnCreate(Bundle savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            AppState.Init(this);
            SetContentView(Ui.KeepClearOfSystemBars(BuildLayout()));
            Show(Tr.IsCroatian ? "hr" : "en");
        }

        private void Show(string language)
        {
            string markdown;
            try
            {
                using (Stream s = Assets.Open("user-guide." + language + ".md"))
                using (var r = new StreamReader(s))
                    markdown = r.ReadToEnd();
            }
            catch (Exception ex)
            {
                markdown = "Help text missing: " + ex.Message;
            }

            _language = language;
            _chapters = HelpText.Chapters(markdown);
            _english.Alpha = language == "en" ? 1f : 0.5f;
            _croatian.Alpha = language == "hr" ? 1f : 0.5f;

            // The chapter list, like the Settings menu.
            _menu.RemoveAllViews();
            for (int i = 0; i < _chapters.Count; i++)
            {
                int index = i;
                Button b = Ui.Button(this, i == 0 ? (language == "hr" ? "Početak" : "Start") : _chapters[i].Title, () => ShowChapter(index), 48);
                b.Gravity = GravityFlags.CenterVertical | GravityFlags.Start;
                b.SetPadding(Ui.Dp(this, 16), b.PaddingTop, Ui.Dp(this, 10), b.PaddingBottom); // text away from the edge
                b.SetTextSize(ComplexUnitType.Sp, 15);
                _menu.AddView(b, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { BottomMargin = Ui.Dp(this, 4) });
            }
            ShowChapter(Math.Min(_chapter, Math.Max(0, _chapters.Count - 1)));
        }

        private void ShowChapter(int index)
        {
            if (_chapters.Count == 0) return;
            _chapter = index;
            for (int i = 0; i < _menu.ChildCount; i++)
            {
                var b = (Button)_menu.GetChildAt(i);
                bool on = i == index;
                b.SetBackgroundColor(Color.ParseColor(on ? "#1565C0" : "#E0E0E0"));
                b.SetTextColor(on ? Color.White : Color.ParseColor("#212121"));
            }
            string html = HelpText.MarkdownToHtml(_chapters[index].Markdown);
            _text.SetText(Html.FromHtml(html, FromHtmlOptions.ModeLegacy, new Pictures(this), null), TextView.BufferType.Spannable);
            _scroll.ScrollTo(0, 0);
        }

        /// <summary>The guide's pictures, from the APK, scaled to the width of the text.</summary>
        private sealed class Pictures : Java.Lang.Object, Html.IImageGetter
        {
            private readonly HelpActivity _a;
            public Pictures(HelpActivity a) { _a = a; }

            public global::Android.Graphics.Drawables.Drawable GetDrawable(string source)
            {
                try
                {
                    Bitmap bmp;
                    using (Stream s = _a.Assets.Open("help-images/" + source)) bmp = BitmapFactory.DecodeStream(s);
                    if (bmp == null) return null;
                    var d = new global::Android.Graphics.Drawables.BitmapDrawable(_a.Resources, bmp);
                    int w = Math.Max(1, _a._textWidth);
                    int h = (int)((long)bmp.Height * w / Math.Max(1, bmp.Width));
                    d.SetBounds(0, 0, w, h);
                    return d;
                }
                catch (Exception)
                {
                    return null; // a missing picture leaves a small gap, not a crash
                }
            }
        }

        private View BuildLayout()
        {
            var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
            root.SetBackgroundColor(Color.ParseColor("#37474F")); // shows behind the system bars

            var bar = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            bar.SetBackgroundColor(Color.ParseColor("#37474F"));
            bar.SetPadding(Ui.Dp(this, 8), Ui.Dp(this, 4), Ui.Dp(this, 8), Ui.Dp(this, 4));
            bar.SetGravity(GravityFlags.CenterVertical);
            bar.AddView(Ui.Button(this, Tr.T("< Back"), Finish, 48));
            TextView title = Ui.Text(this, 22, true, "#FFFFFF");
            title.Text = "  " + Tr.T("Help");
            bar.AddView(title, Ui.Weight(1));
            _english = Ui.Button(this, "English", () => Show("en"), 48);
            _croatian = Ui.Button(this, "Hrvatski", () => Show("hr"), 48);
            bar.AddView(_english);
            bar.AddView(_croatian);
            root.AddView(bar);

            _text = new TextView(this);
            _text.SetTextSize(ComplexUnitType.Sp, 17);
            _text.SetTextColor(Color.ParseColor("#212121"));
            _text.SetLineSpacing(Ui.Dp(this, 3), 1f);
            _text.SetTextIsSelectable(true);
            int pad = Ui.Dp(this, 24);
            _text.SetPadding(pad, Ui.Dp(this, 8), pad, pad);

            // A readable column on a wide tablet screen.
            var card = new LinearLayout(this) { Orientation = Orientation.Vertical };
            card.SetBackgroundColor(Color.White);
            card.AddView(_text);
            var centre = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            centre.SetGravity(GravityFlags.CenterHorizontal);
            centre.SetPadding(Ui.Dp(this, 12), Ui.Dp(this, 12), Ui.Dp(this, 12), Ui.Dp(this, 12));
            bool narrowScreen = Resources.DisplayMetrics.WidthPixels < Ui.Dp(this, 800);
            int menuWidth = Ui.Dp(this, narrowScreen ? 170 : 240);
            int width = Math.Min(Resources.DisplayMetrics.WidthPixels - menuWidth - Ui.Dp(this, 24), Ui.Dp(this, 860));
            _textWidth = width - 2 * pad;
            centre.AddView(card, new LinearLayout.LayoutParams(width, ViewGroup.LayoutParams.WrapContent));

            _scroll = new ScrollView(this);
            _scroll.SetBackgroundColor(Color.ParseColor("#F2F2F2"));
            _scroll.AddView(centre);

            // Chapters on the left (on a narrow, upright screen: above, scrolling sideways would be
            // awkward, so the list stays on the left but narrower).
            var body = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            body.SetBackgroundColor(Color.ParseColor("#F2F2F2"));
            _menu = new LinearLayout(this) { Orientation = Orientation.Vertical };
            _menu.SetPadding(Ui.Dp(this, 8), Ui.Dp(this, 12), Ui.Dp(this, 4), Ui.Dp(this, 12));
            var menuScroll = new ScrollView(this);
            menuScroll.AddView(_menu);
            bool narrow = Resources.DisplayMetrics.WidthPixels < Ui.Dp(this, 800);
            body.AddView(menuScroll, new LinearLayout.LayoutParams(Ui.Dp(this, narrow ? 170 : 240), ViewGroup.LayoutParams.MatchParent));
            body.AddView(_scroll, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.MatchParent, 1));
            root.AddView(body, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1));
            return root;
        }
    }
}
