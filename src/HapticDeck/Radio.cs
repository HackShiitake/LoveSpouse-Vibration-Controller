using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace HapticDeck
{
    /// <summary>A toy that answered the search.</summary>
    public sealed class Found
    {
        public ulong Address;
        public string Name;
        public Brand Brand;
        public int Rssi;
        /// <summary>The name with the product number from the advertisement behind it, when there is one.</summary>
        public string Type;
        public string Kind => Type ?? Name;
    }

    public interface IRadio
    {
        void Scan(Action<Found> found);
        void StopScan();
        /// <summary>Connects. Blocks for some seconds; throws with a message for the user.</summary>
        IWire Open(Found toy);
    }

    /// <summary>
    /// Deciding which toy an advertisement belongs to is the same on every platform, so it lives here and the
    /// platform's radio (Windows <see cref="GattRadio"/>, or the Android one) only has to find and connect.
    /// </summary>
    public partial class GattRadio
    {
        internal static readonly Guid JoyhubService = new Guid("0000ffa0-0000-1000-8000-00805f9b34fb"), JoyhubWrite = new Guid("0000ffa1-0000-1000-8000-00805f9b34fb");
        /// <summary>The first two bytes of a Lovense service id are the model letters in ASCII.</summary>
        internal static readonly Regex LovenseId = new Regex("^([0-9a-f]{2})([0-9a-f]{2})00[01]1-002[34]-4bd4-bbd5-a6920e4c5653$");
        internal static readonly string[] LovenseOld = { "6e400001-b5a3-f393-e0a9-e50e24dcca9e", "0000fff0-0000-1000-8000-00805f9b34fb" };

        static readonly Guid LoveSpouseService = Link.Id("aaa0"), LoveSpouseSecond = Link.Id("8ac0");
        static readonly Guid OhMiBodService = new Guid("a0d70001-4c16-4ba7-977a-d394920e13a3");

        /// <summary>Which toy an advertisement belongs to, or null.</summary>
        /// <param name="maker">Manufacturer data: company number and contents</param>
        public static Found Recognise(ulong address, string name, IEnumerable<Guid> services, int rssi, IEnumerable<KeyValuePair<int, byte[]>> maker = null)
        {
            name = (name ?? "").Trim('\0', ' ');
            var f = new Found { Address = address, Name = name, Rssi = rssi };
            if (name.StartsWith("J-", StringComparison.OrdinalIgnoreCase) || name.StartsWith("JOYHUB-", StringComparison.OrdinalIgnoreCase)) { f.Brand = Brand.Joyhub; return f; }
            f.Brand = Brand.Lovense;
            if (name.StartsWith("LVS-") || name.StartsWith("LOVE-")) return f;
            foreach (var m in services.Select(s => LovenseId.Match(s.ToString())).Where(m => m.Success))
            {
                string letters = new string(new[] { 1, 2 }.Select(i => (char)Convert.ToInt32(m.Groups[i].Value, 16)).Where(char.IsLetter).ToArray());
                f.Name = "LVS-" + letters;
                return f;
            }
            return Others(f, services, maker ?? new KeyValuePair<int, byte[]>[0]) ? f : null;
        }

        static bool Others(Found f, IEnumerable<Guid> services, IEnumerable<KeyValuePair<int, byte[]>> maker)
        {
            foreach (var m in maker)
            {
                var d = m.Value;
                // Svakom and its sister brands: "SVA", version, then the product number (2) or the number and the functions (1).
                if (d.Length >= 12 && d[0] == 'S' && d[1] == 'V' && d[2] == 'A')
                {
                    f.Brand = Brand.Svakom;
                    string number = d[3] == 2 && d.Length >= 16 ? "SVA2:" + (d[13] << 16 | d[14] << 8 | d[15]) : "SVA1:" + d[4] + ":" + d[11];
                    if (f.Name == "") f.Name = "Svakom";
                    f.Type = f.Name + "|" + number;
                    return true;
                }
                if (m.Key == 93 && d.Length == 4 && (d[0] << 24 | d[1] << 16 | d[2] << 8 | d[3]) is int n && TableModel.SatisfyerNumbers.Contains(n))
                {
                    f.Brand = Brand.Satisfyer;
                    if (f.Name == "") f.Name = "Satisfyer";
                    f.Type = f.Name + "|SF:" + n;
                    return true;
                }
            }
            if (TableModel.BrandOf(f.Name) is Brand known) { f.Brand = known; return true; }
            if (services.Any(s => Link.Same(s, LoveSpouseService) || Link.Same(s, LoveSpouseSecond)))
            {
                f.Brand = Brand.LoveSpouseLink; if (f.Name == "") f.Name = "Love Spouse";
                if (services.Any(s => Link.Same(s, LoveSpouseSecond))) f.Type = "omysky01"; // speaks like this one
                return true;
            }
            if (f.Name.StartsWith("47L121000") || f.Name == ShockModel.Coyote2) { f.Brand = Brand.Coyote; return true; }
            if (SensorModel.Knows(f.Name)) { f.Brand = Brand.Sensor; return true; }
            if (DgLabModel.Knows(f.Name)) { f.Brand = Brand.DgLab; return true; }
            if (Regex.IsMatch(f.Name, @"^Linx ?\d{2}$")) { f.Brand = Brand.Linx; return true; }
            if (f.Name.StartsWith("SF ")) { f.Brand = Brand.Satisfyer; return true; }
            if (Regex.IsMatch(f.Name, "KGL|^WB|^ls")) { f.Brand = Brand.LoveSpouseLink; return true; } // last: these are short
            if (services.Contains(OhMiBodService)) { f.Brand = Brand.OhMiBod; if (f.Name == "") f.Name = "OhMiBod"; return true; }
            // Last: an otherwise-unknown toy on the A0 family's service (FFA0). SOHIMI toys live here; so would a
            // Joyhub model whose name is missing from the table, but both speak this service, so it is a safe default.
            if (services.Any(s => Link.Same(s, JoyhubService))) { f.Brand = Brand.Sohimi; if (f.Name == "") f.Name = "SOHIMI"; return true; }
            return false;
        }
    }
}
