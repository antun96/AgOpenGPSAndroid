using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Android.Bluetooth;
using Android.Bluetooth.LE;
using Android.Content;
using Android.OS;
using AgOpenGPS.Mobile.Core;
using Java.Util;
using Timer = System.Threading.Timer;

namespace AgOpenGPS.Droid
{
    /// <summary>
    /// Bluetooth LE link to a SeedControl planter monitor, next to the receiver's Classic Bluetooth
    /// link: connects to the chosen planter, raises the MTU (a status message is 20 + 5 per row
    /// bytes), subscribes to the status characteristic and reads the info once. Reconnects by itself
    /// after the link drops. Messages go to <see cref="PlanterMonitor"/>; the GATT callbacks arrive
    /// on a Bluetooth thread.
    /// </summary>
    public sealed class PlanterLink : BluetoothGattCallback
    {
        public static readonly UUID ServiceUuid = UUID.FromString("5ec0c0de-2a91-4f3c-9b1e-6d2f0a7b3c10");
        public static readonly UUID StatusUuid = UUID.FromString("5ec0c0de-2a91-4f3c-9b1e-6d2f0a7b3c11");
        public static readonly UUID InfoUuid = UUID.FromString("5ec0c0de-2a91-4f3c-9b1e-6d2f0a7b3c12");
        /// <summary>Newer firmware: the settings as JSON (read), and commands "key=value" (write; the reply is notified).</summary>
        public static readonly UUID SettingsUuid = UUID.FromString("5ec0c0de-2a91-4f3c-9b1e-6d2f0a7b3c13");
        public static readonly UUID CommandUuid = UUID.FromString("5ec0c0de-2a91-4f3c-9b1e-6d2f0a7b3c14");
        /// <summary>No reply to a command within this time counts as a failure.</summary>
        public const int ReplyTimeoutMs = 2000;
        private static readonly UUID ClientConfigUuid = UUID.FromString("00002902-0000-1000-8000-00805f9b34fb");
        private const int WantedMtu = 185;
        private const int RetryMs = 3000;

        private readonly Context _context;
        private readonly BluetoothAdapter _adapter;
        private readonly string _address;
        private readonly PlanterMonitor _monitor;
        private readonly Action<List<int>> _newAlarms;
        private readonly object _lock = new object();
        private BluetoothGatt _gatt;
        private Timer _retry;
        private bool _stopped;
        // Android runs one GATT operation at a time: the next starts when the previous one's callback came.
        private readonly Queue<Func<BluetoothGatt, bool>> _ops = new Queue<Func<BluetoothGatt, bool>>();
        private bool _busy;
        private TaskCompletionSource<string> _reply;

        /// <summary>The planter's settings, once read; null before, or with firmware that has none.</summary>
        public PlanterSettings Settings { get; private set; }

        /// <summary>The planter's firmware lets the app change settings (it has the Settings and Command characteristics).</summary>
        public bool SettingsSupported { get; private set; }

        /// <summary>"Connecting", "Connected", "No connection" (English; translated where shown).</summary>
        public string State { get; private set; } = "Connecting";

        /// <summary>From the info characteristic, once read.</summary>
        public PlanterInfo Info { get; private set; }

        public string Address => _address;

        public PlanterLink(Context context, BluetoothAdapter adapter, string address, PlanterMonitor monitor, Action<List<int>> newAlarms)
        {
            _context = context.ApplicationContext;
            _adapter = adapter;
            _address = address;
            _monitor = monitor;
            _newAlarms = newAlarms;
        }

        public void Start()
        {
            lock (_lock) _stopped = false;
            Connect();
        }

        public void Stop()
        {
            lock (_lock)
            {
                _stopped = true;
                _retry?.Dispose();
                _retry = null;
                CloseLocked();
            }
            _monitor.SetConnected(false);
            State = "No connection";
        }

        private void Connect()
        {
            lock (_lock)
            {
                if (_stopped) return;
                CloseLocked();
                try
                {
                    BluetoothDevice device = _adapter?.GetRemoteDevice(_address);
                    if (device == null) { ScheduleRetryLocked(); return; }
                    State = "Connecting";
                    _gatt = device.ConnectGatt(_context, false, this, BluetoothTransports.Le);
                    if (_gatt == null) ScheduleRetryLocked();
                }
                catch (Exception) // no permission, Bluetooth off, bad address
                {
                    State = "No connection";
                    ScheduleRetryLocked();
                }
            }
        }

        private void CloseLocked()
        {
            _ops.Clear();
            _busy = false;
            _reply?.TrySetResult("error no connection");
            _reply = null;
            try { _gatt?.Close(); } catch (Exception) { }
            _gatt = null;
        }

        private void ScheduleRetryLocked()
        {
            if (_stopped) return;
            _retry?.Dispose();
            _retry = new Timer(_ => Connect(), null, RetryMs, Timeout.Infinite);
        }

        // ---------------------------------------------------------------- GATT callbacks

        public override void OnConnectionStateChange(BluetoothGatt gatt, GattStatus status, ProfileState newState)
        {
            if (newState == ProfileState.Connected && status == GattStatus.Success)
            {
                State = "Connecting";
                // Larger packets first: the default 23-byte MTU cannot carry a 40-byte status message.
                if (!gatt.RequestMtu(WantedMtu)) gatt.DiscoverServices();
                return;
            }
            // Dropped, or the connect failed (often status 133): close and try again in a moment.
            _monitor.SetConnected(false);
            State = "No connection";
            lock (_lock)
            {
                if (gatt == _gatt) CloseLocked();
                else try { gatt.Close(); } catch (Exception) { }
                ScheduleRetryLocked();
            }
        }

        public override void OnMtuChanged(BluetoothGatt gatt, int mtu, GattStatus status) => gatt.DiscoverServices();

        public override void OnServicesDiscovered(BluetoothGatt gatt, GattStatus status)
        {
            BluetoothGattService svc = gatt.GetService(ServiceUuid);
            BluetoothGattCharacteristic ch = svc?.GetCharacteristic(StatusUuid);
            if (status != GattStatus.Success || ch == null)
            {
                // Not a SeedControl (or not ready): drop it and retry later.
                gatt.Disconnect();
                return;
            }
            bool settings = svc.GetCharacteristic(SettingsUuid) != null && svc.GetCharacteristic(CommandUuid) != null;
            SettingsSupported = settings;
            if (!settings) Settings = null;
            // Status first (the lights), then the info, then the settings with their replies.
            Enqueue(g => Subscribe(g, StatusUuid, connects: true));
            Enqueue(g => ReadChar(g, InfoUuid));
            if (settings)
            {
                Enqueue(g => Subscribe(g, CommandUuid, connects: false));
                Enqueue(g => ReadChar(g, SettingsUuid));
            }
        }

        private bool Subscribe(BluetoothGatt gatt, UUID uuid, bool connects)
        {
            BluetoothGattCharacteristic ch = gatt.GetService(ServiceUuid)?.GetCharacteristic(uuid);
            if (ch == null) return false;
            gatt.SetCharacteristicNotification(ch, true);
            BluetoothGattDescriptor cccd = ch.GetDescriptor(ClientConfigUuid);
            if (cccd == null)
            {
                if (connects) MarkConnected();
                return false;
            }
            var enable = new byte[] { 0x01, 0x00 };
            if (OperatingSystem.IsAndroidVersionAtLeast(33)) return gatt.WriteDescriptor(cccd, enable) == 0;
#pragma warning disable CA1422 // the old way, for Android 12 and older
            cccd.SetValue(enable);
            return gatt.WriteDescriptor(cccd);
#pragma warning restore CA1422
        }

        private static bool ReadChar(BluetoothGatt gatt, UUID uuid)
        {
            BluetoothGattCharacteristic ch = gatt.GetService(ServiceUuid)?.GetCharacteristic(uuid);
            return ch != null && gatt.ReadCharacteristic(ch);
        }

        private static bool WriteChar(BluetoothGatt gatt, UUID uuid, byte[] value)
        {
            BluetoothGattCharacteristic ch = gatt.GetService(ServiceUuid)?.GetCharacteristic(uuid);
            if (ch == null) return false;
            if (OperatingSystem.IsAndroidVersionAtLeast(33))
                return gatt.WriteCharacteristic(ch, value, (int)GattWriteType.Default) == 0;
#pragma warning disable CA1422
            ch.WriteType = GattWriteType.Default; // with response
            ch.SetValue(value);
            return gatt.WriteCharacteristic(ch);
#pragma warning restore CA1422
        }

        private void MarkConnected()
        {
            _monitor.SetConnected(true);
            State = "Connected";
        }

        private void Enqueue(Func<BluetoothGatt, bool> op)
        {
            lock (_lock)
            {
                _ops.Enqueue(op);
                if (!_busy) RunNextLocked();
            }
        }

        /// <summary>Starts the next operation; one that cannot start is skipped.</summary>
        private void RunNextLocked()
        {
            _busy = false;
            while (_ops.Count > 0)
            {
                Func<BluetoothGatt, bool> op = _ops.Dequeue();
                if (_gatt == null) { _ops.Clear(); return; }
                bool started;
                try { started = op(_gatt); }
                catch (Exception) { started = false; }
                if (started) { _busy = true; return; }
            }
        }

        private void OpDone()
        {
            lock (_lock) RunNextLocked();
        }

        public override void OnDescriptorWrite(BluetoothGatt gatt, BluetoothGattDescriptor descriptor, GattStatus status)
        {
            if (StatusUuid.Equals(descriptor?.Characteristic?.Uuid)) MarkConnected();
            OpDone();
        }

        public override void OnCharacteristicWrite(BluetoothGatt gatt, BluetoothGattCharacteristic characteristic, GattStatus status)
        {
            if (status != GattStatus.Success && CommandUuid.Equals(characteristic.Uuid))
                lock (_lock) { _reply?.TrySetResult("error not written"); _reply = null; }
            OpDone();
        }

        /// <summary>Reads the planter's settings again (e.g. when the settings open, to see changes made on the planter).</summary>
        public void RefreshSettings()
        {
            if (SettingsSupported) Enqueue(g => ReadChar(g, SettingsUuid));
        }

        /// <summary>
        /// Sends one command ("seedsp=0.65;rate=25") and waits for the planter's reply ("ok ..." or
        /// "error ..."); "error no reply" after <see cref="ReplyTimeoutMs"/>. Reads the settings and the
        /// info again afterwards.
        /// </summary>
        public async Task<string> SendCommandAsync(string command)
        {
            if (!SettingsSupported) return "error not supported";
            var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_lock)
            {
                if (_gatt == null) return "error no connection";
                if (_reply != null) return "error busy";
                _reply = tcs;
            }
            byte[] bytes = Encoding.UTF8.GetBytes(command);
            Enqueue(g => WriteChar(g, CommandUuid, bytes));
            Task done = await Task.WhenAny(tcs.Task, Task.Delay(ReplyTimeoutMs)).ConfigureAwait(false);
            string reply = done == tcs.Task ? tcs.Task.Result : "error no reply";
            lock (_lock) if (_reply == tcs) _reply = null;
            Enqueue(g => ReadChar(g, SettingsUuid));
            Enqueue(g => ReadChar(g, InfoUuid));
            return reply;
        }

        // Android 13 and newer call the overloads with the value; older ones the ones without.
        public override void OnCharacteristicChanged(BluetoothGatt gatt, BluetoothGattCharacteristic characteristic, byte[] value)
            => Changed(characteristic, value);

#pragma warning disable CA1422
        public override void OnCharacteristicChanged(BluetoothGatt gatt, BluetoothGattCharacteristic characteristic)
            => Changed(characteristic, characteristic.GetValue());

        public override void OnCharacteristicRead(BluetoothGatt gatt, BluetoothGattCharacteristic characteristic, GattStatus status)
            => Read(characteristic, characteristic.GetValue(), status);
#pragma warning restore CA1422

        public override void OnCharacteristicRead(BluetoothGatt gatt, BluetoothGattCharacteristic characteristic, byte[] value, GattStatus status)
            => Read(characteristic, value, status);

        private void Changed(BluetoothGattCharacteristic ch, byte[] value)
        {
            if (value == null) return;
            if (CommandUuid.Equals(ch.Uuid))
            {
                string text = Encoding.UTF8.GetString(value);
                lock (_lock) { _reply?.TrySetResult(text); _reply = null; }
                return;
            }
            if (!StatusUuid.Equals(ch.Uuid)) return;
            if (_monitor.OnStatus(value, DateTime.UtcNow))
            {
                State = "Connected";
                List<int> alarms = _monitor.TakeNewAlarms();
                if (alarms.Count > 0) _newAlarms?.Invoke(alarms);
            }
        }

        private void Read(BluetoothGattCharacteristic ch, byte[] value, GattStatus status)
        {
            try
            {
                if (status != GattStatus.Success || value == null) return;
                if (SettingsUuid.Equals(ch.Uuid))
                {
                    PlanterSettings st = PlanterSettings.Parse(Encoding.UTF8.GetString(value));
                    if (st != null) Settings = st;
                    return;
                }
                if (!InfoUuid.Equals(ch.Uuid)) return;
                PlanterInfo info = PlanterInfo.Parse(Encoding.UTF8.GetString(value));
                if (info == null) return;
                Info = info;
                if (info.Rows > 0) _monitor.ExpectedRows = info.Rows;
            }
            finally { OpDone(); }
        }
    }

    /// <summary>Scans for SeedControl planters (filtered on their service), for a few seconds.</summary>
    public sealed class PlanterScanner : ScanCallback
    {
        private readonly BluetoothLeScanner _scanner;
        private readonly Action<string, string, int> _found;

        /// <param name="found">Address, name and signal strength of each planter seen (may repeat).</param>
        public PlanterScanner(BluetoothAdapter adapter, Action<string, string, int> found)
        {
            _scanner = adapter?.BluetoothLeScanner;
            _found = found;
        }

        /// <summary>False when Bluetooth is off or scanning is not possible.</summary>
        public bool Start()
        {
            if (_scanner == null) return false;
            var filters = new List<ScanFilter> { new ScanFilter.Builder().SetServiceUuid(new ParcelUuid(PlanterLink.ServiceUuid)).Build() };
            var settings = new ScanSettings.Builder().SetScanMode(global::Android.Bluetooth.LE.ScanMode.LowLatency).Build();
            try { _scanner.StartScan(filters, settings, this); }
            catch (Exception) { return false; }
            return true;
        }

        public void Stop()
        {
            try { _scanner?.StopScan(this); } catch (Exception) { }
        }

        public override void OnScanResult(ScanCallbackType callbackType, ScanResult result)
        {
            BluetoothDevice d = result?.Device;
            if (d == null) return;
            string name = result.ScanRecord?.DeviceName;
            if (string.IsNullOrEmpty(name))
            {
                try { name = d.Name; } catch (Exception) { name = null; }
            }
            _found?.Invoke(d.Address, string.IsNullOrEmpty(name) ? "SeedControl" : name, result.Rssi);
        }
    }
}
