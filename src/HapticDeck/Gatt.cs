using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using static HapticDeck.Lang;

namespace HapticDeck
{
    /// <summary>Finds and connects toys over Bluetooth LE. Which toy an advertisement is, is shared; see Radio.cs.</summary>
    public sealed partial class GattRadio : IRadio
    {
        readonly object _gate = new object();
        BluetoothLEAdvertisementWatcher _watcher;

        public void Scan(Action<Found> found)
        {
            StopScan();
            // The name and the product number often come in separate packets, so remember both per toy.
            var names = new Dictionary<ulong, string>(); var makers = new Dictionary<ulong, KeyValuePair<int, byte[]>[]>();
            var w = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Active };
            w.Received += (s, e) =>
            {
                try
                {
                    string name = e.Advertisement.LocalName; KeyValuePair<int, byte[]>[] maker;
                    lock (names)
                    {
                        if (!string.IsNullOrEmpty(name)) names[e.BluetoothAddress] = name; else names.TryGetValue(e.BluetoothAddress, out name);
                        if (e.Advertisement.ManufacturerData.Count > 0)
                            makers[e.BluetoothAddress] = e.Advertisement.ManufacturerData.Where(m => m.Data.Length > 0).Select(m => new KeyValuePair<int, byte[]>(m.CompanyId, m.Data.ToArray())).ToArray();
                        makers.TryGetValue(e.BluetoothAddress, out maker);
                    }
                    var toy = Recognise(e.BluetoothAddress, name, e.Advertisement.ServiceUuids, e.RawSignalStrengthInDBm, maker);
                    if (toy != null) found(toy);
                }
                catch (Exception x) { Log.Warn("scan: " + x.Message); }
            };
            w.Start();
            lock (_gate) _watcher = w;
        }

        public void StopScan()
        {
            BluetoothLEAdvertisementWatcher w;
            lock (_gate) { w = _watcher; _watcher = null; }
            if (w == null) return;
            try { w.Stop(); } catch (Exception e) { Log.Warn("scan: " + e.Message); }
        }

        public IWire Open(Found toy)
        {
            var open = Connect(toy);
            if (!open.Wait(20000))
            {
                open.ContinueWith(t => { if (t.Status == TaskStatus.RanToCompletion) t.Result.Dispose(); else { var ignored = t.Exception; } });
                throw new TimeoutException(T("接続できませんでした。玩具の電源と、ほかのアプリが接続していないかを確認してください"));
            }
            return open.Result;
        }

        static async Task<IWire> Connect(Found toy)
        {
            var device = await BluetoothLEDevice.FromBluetoothAddressAsync(toy.Address).AsTask().ConfigureAwait(false);
            if (device == null) throw new InvalidOperationException(T("接続できませんでした。玩具の電源と、ほかのアプリが接続していないかを確認してください"));
            var wire = new Wire(device);
            try
            {
                var services = await device.GetGattServicesAsync(BluetoothCacheMode.Uncached).AsTask().ConfigureAwait(false);
                if (services.Status != GattCommunicationStatus.Success)
                    throw new InvalidOperationException(T("接続できませんでした。玩具の電源と、ほかのアプリが接続していないかを確認してください"));
                wire.Hold(services.Services);
                if (ToyModel.For(toy.Brand, toy.Kind).Links is Link[] links)
                {
                    for (int i = 0; i < links.Length; i++)
                        foreach (var service in services.Services.Where(s => HapticDeck.Link.Same(s.Uuid, links[i].Service)))
                        {
                            var all = await service.GetCharacteristicsAsync(BluetoothCacheMode.Uncached).AsTask().ConfigureAwait(false);
                            if (all.Status != GattCommunicationStatus.Success) continue;
                            await wire.Attach(all.Characteristics, null, links[i], i).ConfigureAwait(false);
                            if (wire.Ready) { await wire.FindBattery(services.Services, links[i]).ConfigureAwait(false); return wire; }
                        }
                    throw new InvalidOperationException(T("この玩具は操作用の通信に対応していません"));
                }
                foreach (var service in services.Services)
                {
                    string id = service.Uuid.ToString();
                    bool a0 = toy.Brand == Brand.Joyhub || toy.Brand == Brand.Sohimi;
                    bool mine = a0 ? service.Uuid == JoyhubService : LovenseId.IsMatch(id) || LovenseOld.Contains(id);
                    if (!mine) continue;
                    var all = await service.GetCharacteristicsAsync(BluetoothCacheMode.Uncached).AsTask().ConfigureAwait(false);
                    if (all.Status != GattCommunicationStatus.Success) continue;
                    await wire.Attach(all.Characteristics, a0 ? JoyhubWrite : (Guid?)null).ConfigureAwait(false);
                    if (wire.Ready) return wire;
                }
                throw new InvalidOperationException(T("この玩具は操作用の通信に対応していません"));
            }
            catch { wire.Dispose(); throw; }
        }

        sealed class Wire : IWire
        {
            readonly BluetoothLEDevice _device;
            readonly List<GattDeviceService> _services = new List<GattDeviceService>();
            GattCharacteristic _write; GattWriteOption _option;
            GattCharacteristic[] _ports; GattCharacteristic _battery; int _batteryByte; bool _reply;
            public int Link { get; private set; }
            public int Version { get; private set; }
            volatile bool _gone;

            public event Action<byte[]> Received;
            public event Action Closed;
            public bool Ready => _write != null;

            public Wire(BluetoothLEDevice device) { _device = device; _device.ConnectionStatusChanged += OnStatus; }
            public void Hold(IEnumerable<GattDeviceService> services) => _services.AddRange(services);

            void OnStatus(BluetoothLEDevice d, object _)
            {
                if (d.ConnectionStatus != BluetoothConnectionStatus.Disconnected || !Ready || _gone) return;
                _gone = true;
                Closed?.Invoke();
            }

            public async Task FindBattery(IEnumerable<GattDeviceService> services, Link link)
            {
                try
                {
                    var wanted = link.Battery ?? HapticDeck.Link.Id("2a19");
                    foreach (var s in services.Where(s => link.Battery != null && link.Battery != HapticDeck.Link.Id("2a19") ? s.Uuid == (link.BatteryService ?? link.Service) : s.Uuid == HapticDeck.Link.Id("180f")))
                    {
                        var all = await s.GetCharacteristicsAsync(BluetoothCacheMode.Uncached).AsTask().ConfigureAwait(false);
                        if (all.Status != GattCommunicationStatus.Success) continue;
                        _battery = all.Characteristics.FirstOrDefault(c => c.Uuid == wanted && (c.CharacteristicProperties & GattCharacteristicProperties.Read) != 0);
                        _batteryByte = link.BatteryByte;
                        if (all.Characteristics.FirstOrDefault(c => c.Uuid == link.Version) is GattCharacteristic about)
                        {
                            var said = await about.ReadValueAsync(BluetoothCacheMode.Uncached).AsTask().ConfigureAwait(false);
                            if (said.Status == GattCommunicationStatus.Success && said.Value.Length > 0) Version = said.Value.ToArray()[0];
                        }
                        if (_battery != null) return;
                    }
                }
                catch (Exception e) { Log.Info("toy battery: " + e.Message); }
            }

            public int? ReadBattery()
            {
                if (_battery == null || _gone) return null;
                var reading = _battery.ReadValueAsync(BluetoothCacheMode.Uncached).AsTask();
                if (!reading.Wait(1200) || reading.Result.Status != GattCommunicationStatus.Success) return null;
                var data = reading.Result.Value.ToArray();
                return data.Length > _batteryByte && data[_batteryByte] <= 100 ? data[_batteryByte] : (int?)null;
            }

            public async Task Attach(IReadOnlyList<GattCharacteristic> all, Guid? preferred, Link link = null, int index = 0)
            {
                bool Has(GattCharacteristic c, GattCharacteristicProperties p) => (c.CharacteristicProperties & p) != 0;
                const GattCharacteristicProperties Quick = GattCharacteristicProperties.WriteWithoutResponse, Slow = GattCharacteristicProperties.Write;
                if (link != null)
                {
                    // Only the exact characteristics: these services hold others that do something else.
                    var ports = link.Ports.Select(p => all.FirstOrDefault(c => HapticDeck.Link.Same(c.Uuid, p) && Has(c, Quick | Slow))).ToArray();
                    if (ports[0] == null) return;
                    _ports = ports; _reply = link.Reply; Link = index;
                }
                foreach (var c in all.Where(c => Has(c, GattCharacteristicProperties.Notify | GattCharacteristicProperties.Indicate)))
                {
                    c.ValueChanged += (s, e) => { if (!_gone) Received?.Invoke(e.CharacteristicValue.ToArray()); };
                    try
                    {
                        await c.WriteClientCharacteristicConfigurationDescriptorAsync(Has(c, GattCharacteristicProperties.Notify)
                            ? GattClientCharacteristicConfigurationDescriptorValue.Notify : GattClientCharacteristicConfigurationDescriptorValue.Indicate).AsTask().ConfigureAwait(false);
                    }
                    catch (Exception e) { Log.Warn("toy: no replies: " + e.Message); } // it can still be driven
                }
                if (link != null) { _write = _ports[0]; return; }
                var write = all.FirstOrDefault(c => c.Uuid == preferred && Has(c, Quick | Slow)) ?? all.FirstOrDefault(c => Has(c, Quick)) ?? all.FirstOrDefault(c => Has(c, Slow));
                if (write == null) return;
                _option = Has(write, Quick) ? GattWriteOption.WriteWithoutResponse : GattWriteOption.WriteWithResponse;
                _write = write;
            }

            public void Write(byte[] data, int port)
            {
                if (_gone) throw new InvalidOperationException(T("玩具とつながっていません"));
                var to = _write; var option = _option;
                if (_ports != null)
                {
                    to = port < _ports.Length ? _ports[port] : null;
                    if (to == null) { Log.Warn("toy: no port " + port); return; } // an older version without this function
                    bool quick = (to.CharacteristicProperties & GattCharacteristicProperties.WriteWithoutResponse) != 0, slow = (to.CharacteristicProperties & GattCharacteristicProperties.Write) != 0;
                    option = quick && !(_reply && slow) ? GattWriteOption.WriteWithoutResponse : GattWriteOption.WriteWithResponse;
                }
                var sending = to.WriteValueAsync(data.AsBuffer(), option).AsTask();
                if (!sending.Wait(1200)) throw new TimeoutException(T("玩具が応答しません"));
                if (sending.Result != GattCommunicationStatus.Success) throw new InvalidOperationException(T("玩具が応答しません"));
            }

            public void Dispose()
            {
                _gone = true;
                _device.ConnectionStatusChanged -= OnStatus;
                // Windows only hangs up once every service is released.
                foreach (var s in _services) try { s.Dispose(); } catch (Exception) { }
                try { _device.Dispose(); } catch (Exception) { }
            }
        }
    }
}
