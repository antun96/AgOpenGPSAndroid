using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace AgOpenGPS.Mobile.Core
{
    /// <summary>One setting the planter (SeedControl) lets the app change over Bluetooth LE.</summary>
    public sealed class PlanterSettingDef
    {
        public string Key = "";
        /// <summary>English label (translated where shown).</summary>
        public string Label = "";
        /// <summary>Unit as shown ("cm", "m", "%", ...); "" for on/off.</summary>
        public string Unit = "";
        /// <summary>Limits and step as the planter knows them (its own unit, e.g. metres).</summary>
        public double Min, Max, Step;
        /// <summary>Shown value = planter value × this (metres shown as cm: 100).</summary>
        public double Shown = 1;
        public bool OnOff;
        /// <summary>Rarely changed: shown under "Advanced".</summary>
        public bool Advanced;
        /// <summary>Belongs to the micro-granule doser.</summary>
        public bool Doser;
    }

    /// <summary>
    /// The settings a SeedControl planter lets the app read and change (firmware with the Settings
    /// and Command characteristics, ...3c13 and ...3c14): the list with limits, reading the Settings
    /// JSON, building "key=value;key=value" commands, and reading the planter's reply.
    /// </summary>
    public sealed class PlanterSettings
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        /// <summary>A command must stay under this many bytes (the planter cuts longer ones).</summary>
        public const int MaxCommandBytes = 120;

        public static readonly IReadOnlyList<PlanterSettingDef> All = new[]
        {
            new PlanterSettingDef { Key = "seedsp", Label = "Seed spacing in the row", Unit = "cm", Min = 0.05, Max = 2.0, Step = 0.01, Shown = 100 },
            new PlanterSettingDef { Key = "rowsp", Label = "Row spacing", Unit = "cm", Min = 0.20, Max = 1.50, Step = 0.01, Shown = 100 },
            new PlanterSettingDef { Key = "gap", Label = "No-seed alarm after", Unit = "m", Min = 0.5, Max = 10, Step = 0.1 },
            new PlanterSettingDef { Key = "warnpct", Label = "Misses / doubles warning above", Unit = "%", Min = 1, Max = 50, Step = 1 },
            new PlanterSettingDef { Key = "minspeed", Label = "Minimum speed (below = stopped)", Unit = "km/h", Min = 0.3, Max = 5, Step = 0.1 },
            new PlanterSettingDef { Key = "dose", Label = "Micro-granule dosing on", OnOff = true, Min = 0, Max = 1, Step = 1, Doser = true },
            new PlanterSettingDef { Key = "rate", Label = "Micro-granule rate", Unit = "kg/ha", Min = 0, Max = 100, Step = 0.5, Doser = true },
            new PlanterSettingDef { Key = "spot", Label = "Spot dosing (off = continuous)", OnOff = true, Min = 0, Max = 1, Step = 1, Doser = true },
            new PlanterSettingDef { Key = "spotb", Label = "Spot dosing: start before seed", Unit = "cm", Min = 0, Max = 30, Step = 1, Doser = true },
            new PlanterSettingDef { Key = "spota", Label = "Spot dosing: continue after seed", Unit = "cm", Min = 0, Max = 30, Step = 1, Doser = true },
            new PlanterSettingDef { Key = "spotofs", Label = "Spot dosing: fall time offset", Unit = "ms", Min = -300, Max = 300, Step = 5, Doser = true, Advanced = true },
            new PlanterSettingDef { Key = "en1", Label = "Doser row 1 on", OnOff = true, Min = 0, Max = 1, Step = 1, Doser = true },
            new PlanterSettingDef { Key = "en2", Label = "Doser row 2 on", OnOff = true, Min = 0, Max = 1, Step = 1, Doser = true },
            new PlanterSettingDef { Key = "en3", Label = "Doser row 3 on", OnOff = true, Min = 0, Max = 1, Step = 1, Doser = true },
            new PlanterSettingDef { Key = "en4", Label = "Doser row 4 on", OnOff = true, Min = 0, Max = 1, Step = 1, Doser = true },
        };

        public static PlanterSettingDef Def(string key) => All.FirstOrDefault(d => d.Key == key);

        /// <summary>Goes up whenever a value changes on the planter (app, web page or console).</summary>
        public int Version;
        /// <summary>Values as the planter sent them (its own units), only the keys it knows.</summary>
        public Dictionary<string, double> Values = new Dictionary<string, double>();

        public bool Has(string key) => Values.ContainsKey(key);
        public double Get(string key) => Values.TryGetValue(key, out double v) ? v : double.NaN;

        /// <summary>Target seeds per hectare from seed and row spacing; NaN without them.</summary>
        public double TargetSeedsPerHa
        {
            get
            {
                double s = Get("seedsp"), r = Get("rowsp");
                return s > 0 && r > 0 ? 10000.0 / (s * r) : double.NaN;
            }
        }

        /// <summary>Reads the Settings JSON; null when it is not a JSON object.</summary>
        public static PlanterSettings Parse(string json)
        {
            try
            {
                using (JsonDocument d = JsonDocument.Parse(json ?? ""))
                {
                    if (d.RootElement.ValueKind != JsonValueKind.Object) return null;
                    var s = new PlanterSettings();
                    foreach (JsonProperty p in d.RootElement.EnumerateObject())
                    {
                        if (p.Value.ValueKind != JsonValueKind.Number) continue;
                        if (p.Name == "ver") s.Version = p.Value.TryGetInt32(out int v) ? v : 0;
                        else s.Values[p.Name] = p.Value.GetDouble();
                    }
                    return s;
                }
            }
            catch (JsonException) { return null; }
        }

        /// <summary>A shown value (e.g. "65" cm, with ',' or '.') to the planter's value, rounded to the step; null with a reason when it is out of range.</summary>
        public static double? FromShown(PlanterSettingDef d, string text, out string error)
        {
            error = null;
            if (!double.TryParse((text ?? "").Trim().Replace(',', '.'), NumberStyles.Float, Inv, out double shown))
            {
                error = "not a number";
                return null;
            }
            double v = Math.Round(shown / d.Shown / d.Step, MidpointRounding.AwayFromZero) * d.Step;
            if (v < d.Min - 1e-9 || v > d.Max + 1e-9)
            {
                error = "out of range";
                return null;
            }
            return Math.Round(v, 6);
        }

        /// <summary>The planter's value as shown ("65" for 0.65 m in cm).</summary>
        public static string ToShown(PlanterSettingDef d, double v)
        {
            if (double.IsNaN(v)) return "";
            double shown = v * d.Shown, step = d.Step * d.Shown;
            int decimals = step >= 1 ? 0 : step >= 0.1 ? 1 : 2;
            return Math.Round(shown, decimals).ToString("0." + new string('#', Math.Max(decimals, 0)), Inv).TrimEnd('.');
        }

        /// <summary>The range as shown ("5–200 cm").</summary>
        public static string RangeText(PlanterSettingDef d) =>
            d.OnOff ? "" : ToShown(d, d.Min) + "–" + ToShown(d, d.Max) + (d.Unit.Length > 0 ? " " + d.Unit : "");

        /// <summary>
        /// Commands for these changes ("seedsp=0.65;rate=25"), each under <see cref="MaxCommandBytes"/>;
        /// values written with a '.' as the planter wants, whatever the tablet's language.
        /// </summary>
        public static List<string> Commands(IEnumerable<KeyValuePair<string, double>> changes)
        {
            var list = new List<string>();
            var sb = new StringBuilder();
            foreach (var kv in changes)
            {
                PlanterSettingDef d = Def(kv.Key);
                string value = d != null && d.OnOff ? (kv.Value != 0 ? "1" : "0") : kv.Value.ToString("0.######", Inv);
                string part = kv.Key + "=" + value;
                if (sb.Length > 0 && Encoding.UTF8.GetByteCount(sb + ";" + part) >= MaxCommandBytes)
                {
                    list.Add(sb.ToString());
                    sb.Clear();
                }
                if (sb.Length > 0) sb.Append(';');
                sb.Append(part);
            }
            if (sb.Length > 0) list.Add(sb.ToString());
            return list;
        }

        /// <summary>True for the planter's "ok ..." reply; the message after "ok"/"error" in <paramref name="message"/>.</summary>
        public static bool ReplyOk(string reply, out string message)
        {
            reply = (reply ?? "").Trim();
            if (reply.StartsWith("ok", StringComparison.Ordinal))
            {
                message = reply.Substring(2).Trim();
                return true;
            }
            message = reply.StartsWith("error", StringComparison.Ordinal) ? reply.Substring(5).Trim() : reply;
            return false;
        }
    }
}
