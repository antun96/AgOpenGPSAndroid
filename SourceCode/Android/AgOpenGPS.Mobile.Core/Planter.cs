using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace AgOpenGPS.Mobile.Core
{
    /// <summary>State of one planter row (or seed drill section), low 4 bits of its status byte.</summary>
    public enum RowState
    {
        Idle = 0,
        Ok = 1,
        Warn = 2,
        Alarm = 3,
    }

    /// <summary>Why a row warns or alarms, high 4 bits of its status byte.</summary>
    public enum RowReason
    {
        None = 0,
        NoSeed = 1,
        Blocked = 2,
        Misses = 3,
        Doubles = 4,
    }

    public sealed class PlanterRow
    {
        public RowState State;
        public RowReason Reason;
        /// <summary>Seeds counted since the previous message.</summary>
        public int Seeds;
        /// <summary>Average spacing in the row, cm; NaN when the planter does not know yet.</summary>
        public double SpacingCm = double.NaN;
        public int MissesPercent;
        public int DoublesPercent;
    }

    /// <summary>
    /// One status message from a SeedControl planter monitor (BLE characteristic ...3c11), little
    /// endian: 20 header bytes, then 5 bytes per row. Layout as in the SeedControl README, section
    /// "Bluetooth LE (for the navigation app)", protocol 1.
    /// </summary>
    public sealed class PlanterStatus
    {
        public const int HeaderBytes = 20;
        public const int RowBytes = 5;
        public const int MaxRows = 16;

        public int Protocol;
        /// <summary>1 = precision planter, 2 = seed drill.</summary>
        public int ImplementType;
        /// <summary>Lowered and moving.</summary>
        public bool Working;
        /// <summary>The planter runs its own simulation: not real seeding.</summary>
        public bool Simulation;
        public bool Dosing;
        public bool AnyAlarm;
        public bool AnyWarn;
        public int Sequence;
        public double DistanceMeters;
        public double SpeedKmh;
        public double TotalHectares;
        public double TripHectares;
        public List<PlanterRow> Rows = new List<PlanterRow>();
        public DateTime ReceivedUtc;

        /// <summary>
        /// Decodes a status message; null when it is too short, has no rows or more than 16, or is
        /// not protocol 1 or later. Later protocol versions may only add bytes at the end, so a
        /// longer message is read as far as this version knows it.
        /// </summary>
        public static PlanterStatus Parse(byte[] b, DateTime receivedUtc)
        {
            if (b == null || b.Length < HeaderBytes || b[0] < 1) return null;
            int n = b[3];
            if (n < 1 || n > MaxRows || b.Length < HeaderBytes + RowBytes * n) return null;

            var s = new PlanterStatus
            {
                Protocol = b[0],
                ImplementType = b[1],
                Working = (b[2] & 0x01) != 0,
                Simulation = (b[2] & 0x02) != 0,
                Dosing = (b[2] & 0x04) != 0,
                AnyAlarm = (b[2] & 0x08) != 0,
                AnyWarn = (b[2] & 0x10) != 0,
                Sequence = b[4] | (b[5] << 8),
                DistanceMeters = U32(b, 6) / 100.0,
                SpeedKmh = (b[10] | (b[11] << 8)) / 100.0,
                TotalHectares = U32(b, 12) / 10000.0,
                TripHectares = U32(b, 16) / 10000.0,
                ReceivedUtc = receivedUtc,
            };
            for (int i = 0; i < n; i++)
            {
                int at = HeaderBytes + RowBytes * i;
                int state = b[at] & 0x0F, reason = b[at] >> 4;
                s.Rows.Add(new PlanterRow
                {
                    // An unknown state from a newer planter is shown as a warning, never as OK.
                    State = state <= 3 ? (RowState)state : RowState.Warn,
                    Reason = reason <= 4 ? (RowReason)reason : RowReason.None,
                    Seeds = b[at + 1],
                    SpacingCm = b[at + 2] == 0 ? double.NaN : b[at + 2],
                    MissesPercent = b[at + 3],
                    DoublesPercent = b[at + 4],
                });
            }
            return s;
        }

        private static uint U32(byte[] b, int at) => (uint)(b[at] | (b[at + 1] << 8) | (b[at + 2] << 16) | (b[at + 3] << 24));
    }

    /// <summary>The planter's info characteristic (...3c12): JSON such as {"device":"SeedControl","rows":4,...}.</summary>
    public sealed class PlanterInfo
    {
        public string Device = "";
        public string Implement = "";
        public int Rows;
        public double RowSpacingMeters = double.NaN;
        public int Protocol;

        /// <summary>Reads the JSON; null when it is not JSON. Missing fields stay empty.</summary>
        public static PlanterInfo Parse(string json)
        {
            try
            {
                using (JsonDocument d = JsonDocument.Parse(json ?? ""))
                {
                    JsonElement r = d.RootElement;
                    if (r.ValueKind != JsonValueKind.Object) return null;
                    var i = new PlanterInfo();
                    if (r.TryGetProperty("device", out JsonElement e) && e.ValueKind == JsonValueKind.String) i.Device = e.GetString();
                    if (r.TryGetProperty("implement", out e) && e.ValueKind == JsonValueKind.String) i.Implement = e.GetString();
                    if (r.TryGetProperty("rows", out e) && e.ValueKind == JsonValueKind.Number) i.Rows = e.GetInt32();
                    if (r.TryGetProperty("row_spacing_m", out e) && e.ValueKind == JsonValueKind.Number) i.RowSpacingMeters = e.GetDouble();
                    if (r.TryGetProperty("protocol", out e) && e.ValueKind == JsonValueKind.Number) i.Protocol = e.GetInt32();
                    return i;
                }
            }
            catch (JsonException) { return null; }
        }
    }

    /// <summary>What one light on the driving screen shows.</summary>
    public enum RowLight
    {
        /// <summary>No connection, or no recent message: never to be mistaken for "OK".</summary>
        NoConnection,
        Idle,
        Ok,
        Warn,
        Alarm,
    }

    /// <summary>
    /// The planter lights: from the latest status message to one light per row, with the link's
    /// health folded in. A message older than <see cref="StaleSeconds"/> (the planter sends at least
    /// once a second) counts as no connection. Also says when a row has just turned to alarm, for
    /// the sound. Thread safe: messages come in on the Bluetooth thread, the screen reads.
    /// </summary>
    public sealed class PlanterMonitor
    {
        public const double StaleSeconds = 3.0;

        private readonly object _lock = new object();
        private PlanterStatus _last;
        private bool _connected;
        private readonly HashSet<int> _alarmed = new HashSet<int>();
        private readonly List<int> _newAlarms = new List<int>();

        /// <summary>Rows to show before the first message (from the info characteristic, or 4).</summary>
        public int ExpectedRows { get; set; } = 4;

        public bool Connected { get { lock (_lock) return _connected; } }

        /// <summary>Every status message that could be read (raised on the Bluetooth thread, outside the lock).</summary>
        public event Action<PlanterStatus> StatusReceived;

        /// <summary>Planting statistics, fed with every status message.</summary>
        public PlanterStats Stats { get; } = new PlanterStats();

        /// <summary>The link went up or down. Down forgets the last message.</summary>
        public void SetConnected(bool connected)
        {
            lock (_lock)
            {
                _connected = connected;
                if (!connected)
                {
                    _last = null;
                    _alarmed.Clear();
                    Stats.Clear();
                }
            }
        }

        /// <summary>A status message from the planter (raw bytes). False when it could not be read.</summary>
        public bool OnStatus(byte[] data, DateTime utc)
        {
            PlanterStatus s = PlanterStatus.Parse(data, utc);
            if (s == null) return false;
            Stats.Add(s);
            lock (_lock)
            {
                _last = s;
                _connected = true;
                // A row that turns red while really seeding: report it once, until it is no longer red.
                for (int i = 0; i < s.Rows.Count; i++)
                {
                    bool red = s.Rows[i].State == RowState.Alarm && s.Working && !s.Simulation;
                    if (red && _alarmed.Add(i)) _newAlarms.Add(i);
                    else if (!red) _alarmed.Remove(i);
                }
            }
            StatusReceived?.Invoke(s);
            return true;
        }

        /// <summary>The latest message, or null.</summary>
        public PlanterStatus Last { get { lock (_lock) return _last; } }

        /// <summary>True when the latest message is recent and the link is up.</summary>
        public bool Fresh(DateTime utc)
        {
            lock (_lock) return _connected && _last != null && (utc - _last.ReceivedUtc).TotalSeconds <= StaleSeconds;
        }

        /// <summary>One light per row: the number of rows from the latest message (else <see cref="ExpectedRows"/>).</summary>
        public List<(RowLight Light, RowReason Reason)> Lights(DateTime utc)
        {
            lock (_lock)
            {
                bool fresh = _connected && _last != null && (utc - _last.ReceivedUtc).TotalSeconds <= StaleSeconds;
                int n = _last?.Rows.Count ?? Math.Max(1, Math.Min(PlanterStatus.MaxRows, ExpectedRows));
                var list = new List<(RowLight, RowReason)>(n);
                for (int i = 0; i < n; i++)
                {
                    if (!fresh) { list.Add((RowLight.NoConnection, RowReason.None)); continue; }
                    PlanterRow r = _last.Rows[i];
                    RowLight l = r.State == RowState.Ok ? RowLight.Ok : r.State == RowState.Warn ? RowLight.Warn
                        : r.State == RowState.Alarm ? RowLight.Alarm : RowLight.Idle;
                    list.Add((l, r.Reason));
                }
                return list;
            }
        }

        /// <summary>Rows (0-based) that turned to alarm since the last call; each only once per alarm.</summary>
        public List<int> TakeNewAlarms()
        {
            lock (_lock)
            {
                var l = _newAlarms.ToList();
                _newAlarms.Clear();
                return l;
            }
        }

        /// <summary>The short English label for a reason (translated where shown); "" for none.</summary>
        public static string ReasonLabel(RowReason r)
        {
            switch (r)
            {
                case RowReason.NoSeed: return "no seed";
                case RowReason.Blocked: return "blocked";
                case RowReason.Misses: return "misses";
                case RowReason.Doubles: return "doubles";
                default: return "";
            }
        }
    }
}
