using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AgOpenGPS.Mobile.Core
{
    /// <summary>When to make an automatic backup, its file name, and which old ones to delete.</summary>
    public static class AutoBackupPolicy
    {
        public const int Keep = 10;
        public const string Prefix = "Centriranje auto ";

        /// <summary>
        /// Back up when the last one is older than a day, or a job has ended since then (but not more
        /// often than every 10 minutes).
        /// </summary>
        public static bool Due(DateTime lastUtc, DateTime nowUtc, DateTime lastJobEndUtc)
        {
            if (lastUtc == DateTime.MinValue) return true;
            double since = (nowUtc - lastUtc).TotalMinutes;
            if (since >= 24 * 60) return true;
            return since >= 10 && lastJobEndUtc > lastUtc;
        }

        /// <summary>"Centriranje auto 2026-12-30 18-05.json" (local time, sorts by date).</summary>
        public static string FileName(DateTime local) => Prefix + local.ToString("yyyy-MM-dd HH-mm", CultureInfo.InvariantCulture) + ".json";

        /// <summary>The automatic backups to delete so that the newest <see cref="Keep"/> remain; other files are never touched.</summary>
        public static List<string> ToDelete(IEnumerable<string> names)
        {
            return names.Where(n => n != null && n.StartsWith(Prefix, StringComparison.Ordinal) && n.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(n => n, StringComparer.Ordinal)
                .Skip(Keep)
                .ToList();
        }
    }
}
