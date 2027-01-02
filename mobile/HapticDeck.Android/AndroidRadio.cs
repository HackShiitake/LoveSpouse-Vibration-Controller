using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Android.Bluetooth;
using Android.Bluetooth.LE;
using Android.Content;
using Android.OS;
using Java.Util;
using static HapticDeck.Lang;

namespace HapticDeck
{
    /// <summary>Finds and connects toys over Bluetooth LE on Android. Recognition is shared with Windows (Radio.cs).</summary>
    public sealed class AndroidRadio : IRadio
    {
        readonly Context _context;
        readonly object _gate = new object();
        ScanCb _scan;

        public AndroidRadio(Context context) { _context = context; }

        static ulong AddrOf(string mac)
        {
            ulong v = 0;
            foreach (var part in (mac ?? "").Split(':')) { v <<= 8; v |= Convert.ToByte(part, 16); }
            return v;
        }
        static string MacOf(ulong a)
        {
            var b = new byte[6];
            for (int i = 5; i >= 0; i--) { b[i] = (byte)a; a >>= 8; }
            return string.Join(":", b.Select(x => x.ToString("X2")));
        }

        public void Scan(Action<Found> found)
        {
            StopScan();
            var scanner = BluetoothAdapter.DefaultAdapter?.BluetoothLeScanner;
            if (scanner == null) throw new InvalidOperationException(T("Bluetoothがオフです。端末の設定でオンにしてください"));
            var cb = new ScanCb(found);
            var settings = new ScanSettings.Builder().SetScanMode(Android.Bluetooth.LE.ScanMode.LowLatency).Build();
            scanner.StartScan(null, settings, cb);
            lock (_gate) _scan = cb;
        }

        public void StopScan()
        {
            ScanCb cb;
            lock (_gate) { cb = _scan; _scan = null; }
            if (cb == null) return;
            try { BluetoothAdapter.DefaultAdapter?.BluetoothLeScanner?.StopScan(cb); } catch (Exception e) { Log.Warn("scan: " + e.Message); }
        }

        sealed class ScanCb : ScanCallback
        {
            readonly Action<Found> _found;
            public ScanCb(Action<Found> found) { _found = found; }

            public override void OnScanResult(ScanCallbackType callbackType, ScanResult result)
            {
                try
                {
                    var rec = result.ScanRecord;
                    string name = rec?.DeviceName ?? result.Device?.Name;
                    var services = rec?.ServiceUuids?.Select(p => Guid.Parse(p.Uuid.ToString())).ToArray() ?? new Guid[0];
                    var maker = new List<KeyValuePair<int, byte[]>>();
                    var msd = rec?.ManufacturerSpecificData;
                    if (msd != null)
                        for (int i = 0; i < msd.Size(); i++)
                        {
                            var data = (byte[])msd.ValueAt(i);
                            if (data != null) maker.Add(new KeyValuePair<int, byte[]>(msd.KeyAt(i), data));
                        }
                    var toy = GattRadio.Recognise(AddrOf(result.Device?.Address), name, services, result.Rssi, maker);
                    if (toy != null) _found(toy);
                }
                catch (Exception e) { Log.Warn("scan: " + e.Message); }
            }

            public override void OnScanFailed(ScanFailure errorCode) => Log.Warn("scan failed: " + errorCode);
        }

        public IWire Open(Found toy)
        {
            var device = BluetoothAdapter.DefaultAdapter?.GetRemoteDevice(MacOf(toy.Address));
            if (device == null) throw new InvalidOperationException(T("接続できませんでした。玩具の電源と、ほかのアプリが接続していないかを確認してください"));
            var wire = new AndroidWire(device);
            try
            {
                wire.Connect(_context, ToyModel.For(toy.Brand, toy.Kind), toy.Brand);
                return wire;
            }
            catch { wire.Dispose(); throw; }
        }
    }

    /// <summary>One open GATT connection, shaped to the same contract the Windows wire offers the driver.</summary>
    public sealed class AndroidWire : BluetoothGattCallback, IWire
    {
        static readonly UUID Cccd = UUID.FromString("00002902-0000-1000-8000-00805f9b34fb");
        const int StepMs = 6000;

        readonly BluetoothDevice _device;
        readonly object _gate = new object();
        BluetoothGatt _gatt;
        BluetoothGattCharacteristic[] _ports;
        BluetoothGattCharacteristic _write, _battery;
        int _batteryByte;
        bool _reply;
        volatile bool _gone;

        // One GATT operation at a time: each completes on a callback.
        readonly SemaphoreSlim _op = new SemaphoreSlim(1, 1);
        readonly ManualResetEventSlim _ready = new ManualResetEventSlim();
        readonly ManualResetEventSlim _discovered = new ManualResetEventSlim();
        readonly ManualResetEventSlim _wrote = new ManualResetEventSlim();
        readonly ManualResetEventSlim _read = new ManualResetEventSlim();
        GattStatus _writeStatus, _readStatus;
        byte[] _readValue;

        public int Link { get; private set; }
        public int Version { get; private set; }
        public event Action<byte[]> Received;
        public event Action Closed;

        public AndroidWire(BluetoothDevice device) { _device = device; }

        public void Connect(Context context, ToyModel model, Brand brand)
        {
            _gatt = _device.ConnectGatt(context, false, this, BluetoothTransports.Le);
            if (_gatt == null || !_ready.Wait(15000) || _gone)
                throw new InvalidOperationException(T("接続できませんてした。玩具の電源と、ほかのアプリが接続していないかを確認してください"));
            _gatt.DiscoverServices();
            if (!_discovered.Wait(10000) || _gone)
                throw new InvalidOperationException(T("接続できませんでした。玩具の電源と、ほかのアプリが接続していないかを確認してください"));

            if (model.Links is Link[] links)
            {
                for (int i = 0; i < links.Length; i++)
                {
                    var service = _gatt.Services?.FirstOrDefault(s => HapticDeck.Link.Same(Guid.Parse(s.Uuid.ToString()), links[i].Service));
                    if (service == null) continue;
                    var ports = links[i].Ports.Select(p => service.Characteristics?.FirstOrDefault(c => HapticDeck.Link.Same(Guid.Parse(c.Uuid.ToString()), p) && Writable(c))).ToArray();
                    if (ports[0] == null) continue;
                    _ports = ports; _reply = links[i].Reply; Link = i; _write = ports[0];
                    Subscribe(service);
                    FindBattery(links[i]);
                    return;
                }
                throw new InvalidOperationException(T("この玩具は操作用の通信に対応していません"));
            }

            // Joyhub and Lovense: the service is found by its shape, then the first writable characteristic is used.
            foreach (var service in _gatt.Services ?? new List<BluetoothGattService>())
            {
                string id = service.Uuid.ToString();
                bool a0 = brand == Brand.Joyhub || brand == Brand.Sohimi;
                bool mine = a0 ? Guid.Parse(id) == GattRadio.JoyhubService : GattRadio.LovenseId.IsMatch(id) || GattRadio.LovenseOld.Contains(id);
                if (!mine) continue;
                var chars = service.Characteristics ?? new List<BluetoothGattCharacteristic>();
                var want = a0 ? chars.FirstOrDefault(c => Guid.Parse(c.Uuid.ToString()) == GattRadio.JoyhubWrite && Writable(c)) : null;
                _write = want ?? chars.FirstOrDefault(c => QuickWritable(c)) ?? chars.FirstOrDefault(c => Writable(c));
                if (_write == null) continue;
                Subscribe(service);
                return;
            }
            throw new InvalidOperationException(T("この玩具は操作用の通信に対応していません"));
        }

        static bool Writable(BluetoothGattCharacteristic c) =>
            (c.Properties & (GattProperty.Write | GattProperty.WriteNoResponse)) != 0;
        static bool QuickWritable(BluetoothGattCharacteristic c) =>
            (c.Properties & GattProperty.WriteNoResponse) != 0;

        void Subscribe(BluetoothGattService service)
        {
            foreach (var c in service.Characteristics ?? new List<BluetoothGattCharacteristic>())
            {
                if ((c.Properties & (GattProperty.Notify | GattProperty.Indicate)) == 0) continue;
                try
                {
                    _gatt.SetCharacteristicNotification(c, true);
                    var cccd = c.GetDescriptor(Cccd);
                    if (cccd != null)
                    {
                        var on = (c.Properties & GattProperty.Notify) != 0 ? BluetoothGattDescriptor.EnableNotificationValue : BluetoothGattDescriptor.EnableIndicationValue;
                        WriteDescriptor(cccd, on.ToArray());
                    }
                }
                catch (Exception e) { Log.Warn("toy: no replies: " + e.Message); }
            }
        }

        void FindBattery(Link link)
        {
            try
            {
                var wantService = link.Battery != null && link.Battery != HapticDeck.Link.Id("2a19") ? (link.BatteryService ?? link.Service) : HapticDeck.Link.Id("180f");
                var wantChar = link.Battery ?? HapticDeck.Link.Id("2a19");
                var s = _gatt.Services?.FirstOrDefault(x => Guid.Parse(x.Uuid.ToString()) == wantService);
                _battery = s?.Characteristics?.FirstOrDefault(c => Guid.Parse(c.Uuid.ToString()) == wantChar && (c.Properties & GattProperty.Read) != 0);
                _batteryByte = link.BatteryByte;
                if (link.Version is Guid vguid && s?.Characteristics?.FirstOrDefault(c => Guid.Parse(c.Uuid.ToString()) == vguid) is BluetoothGattCharacteristic about)
                {
                    var v = ReadRaw(about);
                    if (v != null && v.Length > 0) Version = v[0];
                }
            }
            catch (Exception e) { Log.Info("toy battery: " + e.Message); }
        }

        // ---- IWire ----

        public void Write(byte[] data, int port = 0)
        {
            if (_gone) throw new InvalidOperationException(T("玩具とつながっていません"));
            var to = _write;
            bool quick;
            if (_ports != null)
            {
                to = port < _ports.Length ? _ports[port] : null;
                if (to == null) { Log.Warn("toy: no port " + port); return; }
                quick = QuickWritable(to) && !(_reply && (to.Properties & GattProperty.Write) != 0);
            }
            else quick = QuickWritable(to);

            if (!_op.Wait(2000)) throw new TimeoutException(T("玩具が応答しません"));
            try
            {
                _wrote.Reset();
                bool started;
                if ((int)Build.VERSION.SdkInt >= 33)
                {
                    int type = quick ? (int)GattWriteType.NoResponse : (int)GattWriteType.Default;
                    started = _gatt.WriteCharacteristic(to, data, type) == (int)GattStatus.Success;
                }
                else
                {
#pragma warning disable CS0618
                    to.WriteType = quick ? GattWriteType.NoResponse : GattWriteType.Default;
                    to.SetValue(data);
                    started = _gatt.WriteCharacteristic(to);
#pragma warning restore CS0618
                }
                if (!started) throw new InvalidOperationException(T("玩具が応答しません"));
                if (!_wrote.Wait(1500)) throw new TimeoutException(T("玩具が応答しません"));
                if (_writeStatus != GattStatus.Success) throw new InvalidOperationException(T("玩具が応答しません"));
            }
            finally { _op.Release(); }
        }

        public int? ReadBattery()
        {
            if (_battery == null || _gone) return null;
            var data = ReadRaw(_battery);
            return data != null && data.Length > _batteryByte && data[_batteryByte] <= 100 ? data[_batteryByte] : (int?)null;
        }

        byte[] ReadRaw(BluetoothGattCharacteristic c)
        {
            if (!_op.Wait(2000)) return null;
            try
            {
                _read.Reset();
                if (!_gatt.ReadCharacteristic(c)) return null;
                if (!_read.Wait(1500) || _readStatus != GattStatus.Success) return null;
                return _readValue;
            }
            finally { _op.Release(); }
        }

        void WriteDescriptor(BluetoothGattDescriptor cccd, byte[] value)
        {
            if ((int)Build.VERSION.SdkInt >= 33) _gatt.WriteDescriptor(cccd, value);
            else
            {
#pragma warning disable CS0618
                cccd.SetValue(value);
                _gatt.WriteDescriptor(cccd);
#pragma warning restore CS0618
            }
        }

        // ---- GATT callbacks ----

        public override void OnConnectionStateChange(BluetoothGatt gatt, GattStatus status, ProfileState newState)
        {
            if (newState == ProfileState.Connected) _ready.Set();
            else if (newState == ProfileState.Disconnected) { if (!_gone) { _gone = true; _ready.Set(); _discovered.Set(); Closed?.Invoke(); } }
        }

        public override void OnServicesDiscovered(BluetoothGatt gatt, GattStatus status) => _discovered.Set();

        public override void OnCharacteristicWrite(BluetoothGatt gatt, BluetoothGattCharacteristic characteristic, GattStatus status)
        { _writeStatus = status; _wrote.Set(); }

        // Android 13+ delivers the value with the callback; older versions leave it on the characteristic.
        public override void OnCharacteristicRead(BluetoothGatt gatt, BluetoothGattCharacteristic characteristic, byte[] value, GattStatus status)
        { _readStatus = status; _readValue = value; _read.Set(); }
        public override void OnCharacteristicRead(BluetoothGatt gatt, BluetoothGattCharacteristic characteristic, GattStatus status)
        {
#pragma warning disable CS0618
            _readStatus = status; _readValue = characteristic?.GetValue(); _read.Set();
#pragma warning restore CS0618
        }

        public override void OnCharacteristicChanged(BluetoothGatt gatt, BluetoothGattCharacteristic characteristic, byte[] value)
        { if (!_gone && value != null) Received?.Invoke(value); }
        public override void OnCharacteristicChanged(BluetoothGatt gatt, BluetoothGattCharacteristic characteristic)
        {
#pragma warning disable CS0618
            var v = characteristic?.GetValue(); if (!_gone && v != null) Received?.Invoke(v);
#pragma warning restore CS0618
        }

        public void Dispose()
        {
            _gone = true;
            try { _gatt?.Disconnect(); } catch (Exception) { }
            try { _gatt?.Close(); } catch (Exception) { }
            _gatt = null;
        }
    }
}
