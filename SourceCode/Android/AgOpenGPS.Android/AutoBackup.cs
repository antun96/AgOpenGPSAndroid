using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Android.Content;
using Android.Database;
using Android.Provider;
using AgOpenGPS.Mobile.Core;

namespace AgOpenGPS.Droid
{
    /// <summary>
    /// Automatic backups into a folder the driver picked once (Android keeps the permission): every
    /// day, and after a job ends. The newest 10 are kept. The folder lies outside the app, so the
    /// backups survive uninstalling it.
    /// </summary>
    public static class AutoBackup
    {
        public const int PickFolderRequest = 51;
        private static int _running;
        private static DateTime _lastCheck = DateTime.MinValue;

        /// <summary>The picked folder, for the status line: e.g. "Documents/Centriranje".</summary>
        public static string FolderName(string treeUri)
        {
            if (string.IsNullOrEmpty(treeUri)) return "";
            string id = DocumentsContract.GetTreeDocumentId(Android.Net.Uri.Parse(treeUri)) ?? "";
            int colon = id.IndexOf(':');
            return colon >= 0 ? id.Substring(colon + 1) : id;
        }

        /// <summary>After the folder picker: keeps the permission and remembers the folder.</summary>
        public static bool HandleResult(Context c, int requestCode, Android.App.Result result, Intent data)
        {
            if (requestCode != PickFolderRequest) return false;
            if (result != Android.App.Result.Ok || data?.Data == null) return true;
            c.ContentResolver.TakePersistableUriPermission(data.Data, ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission);
            AppState.Settings.AutoBackupFolder = data.Data.ToString();
            AppState.Settings.AutoBackupEnabled = true;
            AppState.Settings.Save();
            Run(c, force: true);
            return true;
        }

        /// <summary>Called regularly: makes a backup in the background when one is due.</summary>
        public static void Tick(Context c)
        {
            if ((DateTime.UtcNow - _lastCheck).TotalMinutes < 2) return;
            _lastCheck = DateTime.UtcNow;
            Run(c, force: false);
        }

        public static void Run(Context c, bool force)
        {
            AppSettings s = AppState.Settings;
            if (c == null || s == null || !s.AutoBackupEnabled || string.IsNullOrEmpty(s.AutoBackupFolder)) return;
            DateTime last = s.AutoBackupLastUtc;
            DateTime lastJobEnd = AppState.Jobs?.Jobs.Where(j => AppState.Jobs.Current == null || j.Id != AppState.Jobs.Current.Id)
                .Select(j => j.EndUtc).DefaultIfEmpty(DateTime.MinValue).Max() ?? DateTime.MinValue;
            if (!force && !AutoBackupPolicy.Due(last, DateTime.UtcNow, lastJobEnd)) return;
            if (System.Threading.Interlocked.Exchange(ref _running, 1) == 1) return;

            // The data is collected here (it saves what is in memory), the writing runs in the background.
            Dictionary<string, byte[]> files = AppState.CollectData();
            string text = Backup.WriteFull(s.ExportAll(), files, DateTime.UtcNow);
            string folder = s.AutoBackupFolder;
            Context app = c.ApplicationContext;
            Task.Run(() =>
            {
                try
                {
                    Write(app, folder, text);
                    AppState.Settings.AutoBackupLastUtc = DateTime.UtcNow;
                    AppState.Settings.AutoBackupError = "";
                }
                catch (Exception ex)
                {
                    AppState.Settings.AutoBackupError = ex.Message;
                    CrashLog.Record(ex, "Automatic backup failed");
                }
                finally
                {
                    AppState.Settings.SaveAutoBackupState();
                    System.Threading.Interlocked.Exchange(ref _running, 0);
                }
            });
        }

        private static void Write(Context c, string treeUri, string text)
        {
            ContentResolver r = c.ContentResolver;
            Android.Net.Uri tree = Android.Net.Uri.Parse(treeUri);
            Android.Net.Uri parent = DocumentsContract.BuildDocumentUriUsingTree(tree, DocumentsContract.GetTreeDocumentId(tree));
            Android.Net.Uri doc = DocumentsContract.CreateDocument(r, parent, "application/json", AutoBackupPolicy.FileName(DateTime.Now))
                ?? throw new InvalidOperationException("Cannot write in the backup folder");
            using (var o = r.OpenOutputStream(doc, "w"))
            {
                byte[] b = new System.Text.UTF8Encoding(false).GetBytes(text);
                o.Write(b, 0, b.Length);
            }

            // Only the newest automatic backups stay; the driver's own files are never touched.
            var children = new Dictionary<string, string>(); // name -> document id
            Android.Net.Uri list = DocumentsContract.BuildChildDocumentsUriUsingTree(tree, DocumentsContract.GetTreeDocumentId(tree));
            using (ICursor cur = r.Query(list, new[] { DocumentsContract.Document.ColumnDocumentId, DocumentsContract.Document.ColumnDisplayName }, null, null, null))
            {
                while (cur != null && cur.MoveToNext()) children[cur.GetString(1) ?? ""] = cur.GetString(0);
            }
            foreach (string name in AutoBackupPolicy.ToDelete(children.Keys))
            {
                try { DocumentsContract.DeleteDocument(r, DocumentsContract.BuildDocumentUriUsingTree(tree, children[name])); }
                catch (Exception) { /* leave it */ }
            }
        }
    }
}
