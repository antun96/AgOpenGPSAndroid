using System;
using System.IO;
using Android.App;
using Android.Content;
using Android.Runtime;

namespace AgOpenGPS.Droid
{
    /// <summary>
    /// Keeps the last crash (and data files that could not be read) in a small text file, so the
    /// next start can show it and the driver can copy it, instead of the app only closing.
    /// </summary>
    public static class CrashLog
    {
        private static string _path;
        private static string _version = "";

        public static void Install(Context context)
        {
            _path = Path.Combine(context.FilesDir.AbsolutePath, "last-crash.txt");
            try { _version = context.PackageManager.GetPackageInfo(context.PackageName, 0).VersionName; } catch (Exception) { }
            AndroidEnvironment.UnhandledExceptionRaiser += (s, e) => Record(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Record(e.ExceptionObject as Exception);
        }

        /// <summary>Writes the error (with the time and version) to the crash file. Never throws.</summary>
        public static void Record(Exception ex, string what = "Crash")
        {
            if (ex == null || _path == null) return;
            try
            {
                File.AppendAllText(_path, string.Format("{0} at {1:yyyy-MM-dd HH:mm:ss} UTC, version {2}, Android {3}\n{4}\n\n",
                    what, DateTime.UtcNow, _version, global::Android.OS.Build.VERSION.Release, ex));
            }
            catch (Exception) { /* nothing more to do */ }
        }

        /// <summary>The report since the last start, or null; it is removed once taken.</summary>
        public static string Take()
        {
            try
            {
                if (_path == null || !File.Exists(_path)) return null;
                string text = File.ReadAllText(_path);
                File.Delete(_path);
                return string.IsNullOrWhiteSpace(text) ? null : text;
            }
            catch (Exception) { return null; }
        }
    }

    /// <summary>The app process: installs the crash log before any screen starts.</summary>
    [Application]
    public class CentriranjeApp : Application
    {
        public CentriranjeApp(IntPtr handle, JniHandleOwnership transfer) : base(handle, transfer) { }

        public override void OnCreate()
        {
            base.OnCreate();
            CrashLog.Install(this);
        }
    }
}
