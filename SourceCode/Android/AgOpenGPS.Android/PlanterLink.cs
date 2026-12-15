using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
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
            BluetoothGattCharacteristic ch = gatt.GetService(ServiceUuid)?.GetCharacteristic(StatusUuid);
            if (status != GattStatus.Success || ch == null)
            {
                // Not a SeedControl (or not ready): drop it and retry later.
                gatt.Disconnect();
                return;
            }
            gatt.SetCharacteristicNotification(ch, true);
            BluetoothGattDescriptor cccd = ch.GetDescriptor(ClientConfigUuid);
            if (cccd == null) { ReadInfo(gatt); return; }
            var enable = new byte[] { 0x01, 0x00 };
            if (OperatingSystem.IsAndroidVersionAtLeast(33)) gatt.WriteDescriptor(cccd, enable);
            else
            {
#pragma warning disable CA1422 // the old way, for Android 12 and older
                cccd.SetValue(enable);
                gatt.WriteDescriptor(cccd);
#pragma warning restore CA1422
            }
        }

        public override void OnDescriptorWrite(BluetoothGatt gatt, BluetoothGattDescriptor descriptor, GattStatus status)
        {
            _monitor.SetConnected(true);
            State = "Connected";
            ReadInfo(gatt);
        }

        private static void ReadInfo(BluetoothGatt gatt)
        {
            BluetoothGattCharacteristic info = gatt.GetService(ServiceUuid)?.GetCharacteristic(InfoUuid);
            if (info != null) gatt.ReadCharacteristic(info);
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
            if (value == null || !StatusUuid.Equals(ch.Uuid)) return;
            if (_monitor.OnStatus(value, DateTime.UtcNow))
            {
                State = "Connected";
                List<int> alarms = _monitor.TakeNewAlarms();
                if (alarms.Count > 0) _newAlarms?.Invoke(alarms);
            }
        }

        private void Read(BluetoothGattCharacteristic ch, byte[] value, GattStatus status)
        {
            if (status != GattStatus.Success || value == null || !InfoUuid.Equals(ch.Uuid)) return;
            PlanterInfo info = PlanterInfo.Parse(Encoding.UTF8.GetString(value));
            if (info == null) return;
            Info = info;
            if (info.Rows > 0) _monitor.ExpectedRows = info.Rows;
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
