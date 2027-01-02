using System;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Radios;
using static HapticDeck.Lang;

namespace HapticDeck
{
    public sealed class BluetoothDriver : IRealDriver
    {
        BluetoothLEAdvertisementPublisher _current;

        /// <summary>Turns the radio on if possible. Returns a message for the user, or null when ready.</summary>
        public static async Task<string> PrepareRadio()
        {
            try
            {
                await Radio.RequestAccessAsync();
                foreach (var radio in await Radio.GetRadiosAsync())
                {
                    if (radio.Kind != RadioKind.Bluetooth) continue;
                    if (radio.State == RadioState.On) return null;
                    await radio.SetStateAsync(RadioState.On);
                    return radio.State == RadioState.On ? null : T("Bluetoothがオフです。Windowsの設定でオンにしてください");
                }
                return T("Bluetoothアダプターが見つかりません");
            }
            catch (Exception e)
            {
                Log.Warn("Could not check Bluetooth: " + e.Message);
                return null; // the first send will report a real problem
            }
        }

        public void Show(byte command)
        {
            Clear();
            var publisher = new BluetoothLEAdvertisementPublisher();
            publisher.Advertisement.ManufacturerData.Add(
                new BluetoothLEManufacturerData(Protocol.CompanyId, Protocol.Broadcast(command).AsBuffer()));

            var error = BluetoothError.Success;
            using (var settled = new ManualResetEventSlim())
            {
                void OnStatus(BluetoothLEAdvertisementPublisher s, BluetoothLEAdvertisementPublisherStatusChangedEventArgs e)
                {
                    if (e.Status != BluetoothLEAdvertisementPublisherStatus.Started &&
                        e.Status != BluetoothLEAdvertisementPublisherStatus.Aborted) return;
                    error = e.Error;
                    try { settled.Set(); } catch (ObjectDisposedException) { }
                }
                publisher.StatusChanged += OnStatus;
                try
                {
                    publisher.Start();
                    settled.Wait(2000);
                }
                finally { publisher.StatusChanged -= OnStatus; }
            }
            if (publisher.Status != BluetoothLEAdvertisementPublisherStatus.Started)
            {
                try { publisher.Stop(); } catch (Exception) { }
                throw new InvalidOperationException(error == BluetoothError.RadioNotAvailable
                    ? T("Bluetoothがオフです。Windowsの設定でオンにしてください")
                    : T("Bluetoothで送信できません（{error}）", "error", error));
            }
            _current = publisher;
        }

        public void Clear()
        {
            var p = _current;
            _current = null;
            if (p == null) return;
            try { p.Stop(); } catch (Exception e) { Log.Warn("Could not end the transmission: " + e.Message); }
        }

        public void Dispose() => Clear();
    }

    /// <summary>--dry-run: logs instead of transmitting.</summary>
    public sealed class DryRunDriver : IDriver
    {
        public void Show(byte command) => Log.Info("dry-run 0x" + command.ToString("X2"));
        public void Clear() { }
        public void Dispose() { }
    }
}
