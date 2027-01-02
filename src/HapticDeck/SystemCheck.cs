using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Win32;
using Windows.Devices.Bluetooth;
using Windows.Devices.Radios;

namespace HapticDeck
{
    /// <summary>Whether the user has accepted the disclaimer. Raise the number when its meaning changes.</summary>
    public static class Consent
    {
        static string Saved => Path.Combine(Assets.DataDir, "agreed-1");
        static volatile bool _given = File.Exists(Saved);
        public static bool Given => _given;

        public static void Give()
        {
            _given = true;
            try { Directory.CreateDirectory(Assets.DataDir); File.WriteAllText(Saved, ""); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Log.Warn(e.Message); }
        }
    }

    /// <summary>Checks whether this PC can drive a toy. Texts are i18n keys; the page translates them.</summary>
    public sealed class SystemCheck
    {
        public sealed class Item
        {
            public string name, text, state; // state: ok, warn, bad
            public Dictionary<string, object> values;
        }

        public int Build;
        public string Windows = "", Cpu = "";
        public double MemoryGb;
        public bool BluetoothKnown = true, Adapter, LowEnergy, RadioOn;
        /// <summary>null when not tried, "" when it worked, otherwise the reason.</summary>
        public string SendError;

        /// <param name="send">Tries a real transmission; null to skip it.</param>
        public static async Task<SystemCheck> Run(Action send)
        {
            var c = new SystemCheck();
            using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
            {
                int.TryParse(key?.GetValue("CurrentBuildNumber") as string, out c.Build);
                c.Windows = $"Windows {(c.Build >= 22000 ? "11" : c.Build >= 10240 ? "10" : key?.GetValue("CurrentVersion"))} {key?.GetValue("DisplayVersion")}".Trim();
            }
            using (var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                c.Cpu = (key?.GetValue("ProcessorNameString") as string ?? "?").Trim();
            if (GetPhysicallyInstalledSystemMemory(out long kb)) c.MemoryGb = kb / 1048576.0;

            try
            {
                var adapter = await BluetoothAdapter.GetDefaultAsync();
                c.Adapter = adapter != null;
                if (adapter == null) return c;
                c.LowEnergy = adapter.IsLowEnergySupported;
                await Radio.RequestAccessAsync();
                var radio = await adapter.GetRadioAsync();
                if (radio != null && radio.State != RadioState.On) await radio.SetStateAsync(RadioState.On);
                c.RadioOn = radio?.State == RadioState.On;
            }
            catch (Exception e) { Log.Warn("Could not check Bluetooth: " + e.Message); c.BluetoothKnown = false; }

            if (send != null && c.LowEnergy && c.RadioOn)
                try { await Task.Run(send); c.SendError = ""; }
                catch (Exception e) { c.SendError = e.Message; }
            return c;
        }

        public Item[] Judge()
        {
            var list = new List<Item>
            {
                Row("Windows", Build >= 17763 ? "ok" : Build >= 10240 ? "warn" : "bad",
                    Build >= 17763 ? "{value}" : "{value}：Windows 10（1809）以降が必要です", Windows),
                Row("CPU", "ok", "{value}", Cpu),
                Row("メモリ", MemoryGb >= 3.5 ? "ok" : "warn", MemoryGb >= 3.5 ? "{value} GB" : "{value} GB：動作が重くなることがあります", Math.Round(MemoryGb, 1)),
            };
            list.Add(
                !BluetoothKnown ? Row("Bluetooth", "warn", "状態を確認できませんでした") :
                !Adapter ? Row("Bluetooth", "bad", "アダプターが見つかりません。Bluetooth 4.0以降のUSBアダプターを付けてください") :
                !LowEnergy ? Row("Bluetooth", "bad", "このアダプターはBLE（Bluetooth 4.0以降）に対応していません") :
                !RadioOn ? Row("Bluetooth", "bad", "オフになっています。Windowsの設定でオンにしてください") :
                Row("Bluetooth", "ok", "使えます（BLE対応）"));
            list.Add(
                SendError == "" ? Row("玩具への送信", "ok", "送信できます") :
                SendError != null ? Row("玩具への送信", "bad", "送信できませんでした：{value}", SendError) :
                Row("玩具への送信", "warn", "まだ試していません"));
            return list.ToArray();
        }

        static Item Row(string name, string state, string text, object value = null) =>
            new Item { name = name, state = state, text = text, values = new Dictionary<string, object> { ["value"] = value } };

        [DllImport("kernel32.dll")] static extern bool GetPhysicallyInstalledSystemMemory(out long kilobytes);
    }
}
