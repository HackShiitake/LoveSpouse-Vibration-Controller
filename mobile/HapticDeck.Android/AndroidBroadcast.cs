using System;
using Android.Bluetooth;
using Android.Bluetooth.LE;
using static HapticDeck.Lang;

namespace HapticDeck
{
    /// <summary>
    /// The Love Spouse "home" driver on Android: every command is a BLE advertisement that keeps going until
    /// the next one replaces it. Not every phone can transmit (advertise); when it cannot, this says so.
    /// </summary>
    public sealed class BroadcastDriver : IRealDriver
    {
        readonly object _gate = new object();
        BluetoothLeAdvertiser _advertiser;
        Callback _running;

        public void Show(byte command)
        {
            Clear();
            var adapter = BluetoothAdapter.DefaultAdapter;
            if (adapter == null || !adapter.IsEnabled)
                throw new InvalidOperationException(T("Bluetoothがオフです。端末の設定でオンにしてください"));
            if (!adapter.IsMultipleAdvertisementSupported)
                throw new InvalidOperationException(T("この端末はBluetooth送信（アドバタイズ）に対応していません"));
            var advertiser = adapter.BluetoothLeAdvertiser;
            if (advertiser == null)
                throw new InvalidOperationException(T("Bluetoothで送信できません"));

            var settings = new AdvertiseSettings.Builder()
                .SetAdvertiseMode(AdvertiseMode.LowLatency)
                .SetConnectable(false)
                .SetTxPowerLevel(AdvertiseTx.PowerHigh)
                .Build();
            var data = new AdvertiseData.Builder()
                .AddManufacturerData(Protocol.CompanyId, Protocol.Broadcast(command))
                .Build();

            var cb = new Callback();
            advertiser.StartAdvertising(settings, data, cb);
            if (!cb.Wait(2000) || cb.Error.HasValue)
            {
                try { advertiser.StopAdvertising(cb); } catch (Exception) { }
                throw new InvalidOperationException(cb.Error.HasValue
                    ? T("Bluetoothで送信できません（{error}）", "error", cb.Error.Value)
                    : T("Bluetoothで送信できません"));
            }
            lock (_gate) { _advertiser = advertiser; _running = cb; }
        }

        public void Clear()
        {
            BluetoothLeAdvertiser a; Callback c;
            lock (_gate) { a = _advertiser; c = _running; _advertiser = null; _running = null; }
            if (a != null && c != null) try { a.StopAdvertising(c); } catch (Exception e) { Log.Warn("Could not end the transmission: " + e.Message); }
        }

        public void Dispose() => Clear();

        sealed class Callback : AdvertiseCallback
        {
            readonly System.Threading.ManualResetEventSlim _settled = new System.Threading.ManualResetEventSlim();
            public AdvertiseFailure? Error { get; private set; }
            public bool Wait(int ms) => _settled.Wait(ms);

            public override void OnStartSuccess(AdvertiseSettings settingsInEffect) { Error = null; _settled.Set(); }
            public override void OnStartFailure(AdvertiseFailure errorCode) { Error = errorCode; _settled.Set(); }
        }
    }
}
