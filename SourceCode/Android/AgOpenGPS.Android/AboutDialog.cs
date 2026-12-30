using System;
using System.IO;
using Android.App;
using Android.Graphics;
using Android.Widget;

namespace AgOpenGPS.Droid
{
    /// <summary>About Centriranje: version, the free licence, credits for code and map imagery.</summary>
    public static class AboutDialog
    {
        public static void Show(Activity a)
        {
            string version = "";
            try { version = a.PackageManager.GetPackageInfo(a.PackageName, 0).VersionName; } catch (Exception) { }

            var box = new LinearLayout(a) { Orientation = Orientation.Vertical };
            box.SetPadding(Ui.Dp(a, 8), 0, Ui.Dp(a, 8), Ui.Dp(a, 8));
            void Para(string text, bool bold = false)
            {
                var t = new TextView(a) { Text = text };
                t.SetTextColor(Color.ParseColor(bold ? "#212121" : "#37474F"));
                t.SetTextSize(global::Android.Util.ComplexUnitType.Sp, bold ? 17 : 15);
                if (bold) t.SetTypeface(null, TypefaceStyle.Bold);
                t.SetPadding(0, Ui.Dp(a, bold ? 12 : 4), 0, 0);
                t.SetLineSpacing(0, 1.15f);
                box.AddView(t);
            }
            Para(Tr.T("GPS guidance for tractors on an Android tablet. Centring the tractor on the line is what it does: hence the name."));
            Para(Tr.T("Free and open source"), true);
            Para(Tr.T("Apache License 2.0: anyone may use, copy, change and share it, also for money, free of charge. Keep the licence and the credits below with it."));
            Para(Tr.T("Credits"), true);
            Para(Tr.T("Inspired by the AgOpenGPS project (agopengps-official/AgOpenGPS), and compatible with its modules and AgIO. The NTRIP client (AgLibrary.Ntrip) is from AgOpenGPS, by its contributors, under the Apache License 2.0."));
            Para(Tr.F("Map imagery: {0}", string.IsNullOrWhiteSpace(AppState.Settings.MapAttribution) ? "-" : AppState.Settings.MapAttribution));
            Para(Tr.T("Source code: github.com/antun96/AgOpenGPSAndroid"));

            new Sheet(a, "Centriranje", Tr.F("Version {0}", version)).Content(box)
                .Button(Tr.T("Licence text"), () => ShowLicence(a), left: true)
                .Button(Tr.T("Close"), null, Sheet.Kind.Quiet)
                .Show();
        }

        private static void ShowLicence(Activity a)
        {
            string text;
            try
            {
                using (Stream s = a.Assets.Open("LICENSE.txt"))
                using (var r = new StreamReader(s)) text = r.ReadToEnd();
            }
            catch (Exception ex) { text = "LICENSE: " + ex.Message; }
            var t = new TextView(a) { Text = text };
            t.SetTextColor(Color.ParseColor("#37474F"));
            t.SetTextSize(global::Android.Util.ComplexUnitType.Sp, 12);
            t.Typeface = Typeface.Monospace;
            t.SetTextIsSelectable(true);
            t.SetPadding(Ui.Dp(a, 8), 0, Ui.Dp(a, 8), Ui.Dp(a, 8));
            new Sheet(a, "Apache License 2.0").Wide().Content(t)
                .Button(Tr.T("Close"), null, Sheet.Kind.Quiet)
                .Show();
        }
    }
}
