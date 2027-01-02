using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace HapticDeck
{
    /// <summary>One packet and which of the toy's write characteristics it goes to.</summary>
    public struct Cmd
    {
        public readonly byte[] Data; public readonly int Port;
        public Cmd(byte[] data, int port = 0) { Data = data; Port = port; }
    }

    /// <summary>Where a toy listens.</summary>
    public sealed class Link
    {
        public Guid Service; public Guid[] Ports;
        /// <summary>Read for the battery; the standard battery service is used when missing.</summary>
        public Guid? Battery, BatteryService; public int BatteryByte;
        /// <summary>Next to the battery: a characteristic whose first byte is the firmware version.</summary>
        public Guid? Version;
        /// <summary>Every write waits for the toy to confirm it.</summary>
        public bool Reply;

        /// <summary>A short id also matches the same number on a maker's own base.</summary>
        public static bool Same(Guid real, Guid wanted) => real == wanted || wanted.ToString().EndsWith("-0000-1000-8000-00805f9b34fb") && real.ToString().StartsWith(wanted.ToString().Substring(0, 8));

        public static Guid Id(string s) => new Guid(s.Length == 4 ? "0000" + s + "-0000-1000-8000-00805f9b34fb" : s);

        public static Link Parse(string s)
        {
            var p = s.Split(':'); var battery = (p.Length > 2 ? p[2] : "").Split('@');
            return new Link
            {
                Service = Id(p[0]), Ports = p[1].Split(',').Select(Id).ToArray(), Reply = p.Length > 3 && p[3] == "r",
                Battery = battery[0] == "" ? (Guid?)null : Id(battery[0]), BatteryByte = battery.Length > 1 ? int.Parse(battery[1]) : 0,
            };
        }
    }

    /// <summary>Toys described by toys/others.txt, toys/svakom.txt and toys/satisfyer.txt. The format is explained in the first of them.</summary>
    public sealed class TableModel : ToyModel
    {
        static readonly Dictionary<string, string[]> Protocols = new Dictionary<string, string[]>();
        /// <summary>Advertised name, or its start when it ends in *; title, protocol, functions, commands.</summary>
        static readonly List<KeyValuePair<string, string[]>> Models = new List<KeyValuePair<string, string[]>>();
        static readonly Dictionary<int, string[]> SvakomTable = Numbered("svakom"), SatisfyerTable = Numbered("satisfyer");

        static IEnumerable<string[]> Rows(string file) => Encoding.UTF8.GetString(Assets.Read("toys/" + file + ".txt")).Split('\n')
            .Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('|'));
        static Dictionary<int, string[]> Numbered(string file) => Rows(file).ToDictionary(r => int.Parse(r[0]), r => r);

        static TableModel()
        {
            foreach (var r in Rows("others"))
                if (r[0][0] == '@') Protocols.Add(r[0].Substring(1), r);
                else foreach (var name in r[0].Split(';')) Models.Add(new KeyValuePair<string, string[]>(name, r));
        }

        public static IEnumerable<string> Names => Models.Select(m => m.Key);
        public static IEnumerable<int> SvakomNumbers => SvakomTable.Keys;
        public static IEnumerable<int> SatisfyerNumbers => SatisfyerTable.Keys;

        static string[] Row(string name) => Exact(name.Trim());
        static string[] Exact(string name) =>
            Models.Where(m => m.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Select(m => m.Value).FirstOrDefault()
            ?? Models.Where(m => m.Key.EndsWith("*") && name.StartsWith(m.Key.TrimEnd('*'), StringComparison.OrdinalIgnoreCase)).Select(m => m.Value).FirstOrDefault();

        /// <summary>The maker of a toy with this advertised name, or null.</summary>
        public static Brand? BrandOf(string name) => name.Length > 0 && Row(name) is string[] r ? (Brand)Enum.Parse(typeof(Brand), Protocols[r[2]][1]) : (Brand?)null;

        // ---- steps that are not evenly spaced ----

        static readonly Dictionary<string, int[]> Steps = new Dictionary<string, int[]>
        {
            ["A"] = new[] { 0, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15 },
            ["B"] = new[] { 0, 1, 2, 3, 4, 5, 6, 8, 10, 12, 14, 16, 19, 22, 25 },
            ["W"] = new[] { 0, 1, 2, 3, 4, 5, 6, 8, 10, 12, 14, 16, 19, 22, 25, 28 },
            ["C"] = new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 10, 12, 14, 16, 19, 21, 24, 27, 30 },
            ["I"] = new[] { 0, 16, 21, 27, 32, 38, 44, 49, 55, 60, 66 },
            ["S"] = new[] { 0, 44, 49, 54, 59, 65, 70, 75, 80, 85, 90, 95, 100 }, // Sly does not turn below 44
        };
        const int Fine = 20; // a wider scale is shown in this many steps

        sealed class Scale { public int Top; public int[] List; }
        readonly Dictionary<string, Scale> _scales = new Dictionary<string, Scale>();

        int Native(string id, IReadOnlyDictionary<string, int> now)
        {
            int v = Get(now, id);
            if (v <= 0 || !_scales.TryGetValue(id, out var s)) return Math.Max(0, v);
            if (s.List != null) return s.List[Math.Min(v, s.List.Length - 1)];
            return s.Top <= Fine ? Math.Min(v, s.Top) : Math.Max(1, (int)Math.Round(s.Top * v / (double)Fine));
        }

        static readonly Dictionary<string, string> Labels = new Dictionary<string, string>
        {
            ["v"] = "振動", ["s"] = "吸引", ["t"] = "ピストン", ["o"] = "たたき", ["k"] = "なめる動き", ["b"] = "甘がみ", ["w"] = "首ふり", ["r"] = "回転", ["g"] = "動き", ["e"] = "電気刺激",
        };

        Func Make(string spec)
        {
            var p = spec.Split(':'); string id = p[0];
            switch (id)
            {
                case "stroke": return new Func { Id = id, Label = _stroke == "blow" ? "吸引" : "ストローク" };
                case "low": return new Func { Id = id, Label = "ストロークの下端", Max = 80, Free = true, Setting = true };
                case "high": return new Func { Id = id, Label = "ストロークの上端", Max = 100, Free = true, Setting = true };
                case "site": return new Func { Id = id, Label = "位置", Max = 100, Free = true, Setting = true };
                case "heat": return new Func { Id = id, Label = "加熱", Max = 1, Free = true };
                case "light": return new Func { Id = id, Label = "ライト", Max = 1, Free = true, Setting = true };
                case "bright": return new Func { Id = id, Label = "ライトの明るさ", Max = 10, Free = true, Setting = true };
                case "color": return new Func { Id = id, Label = "ライトの色", Max = Colors.Length - 1, Free = true, Setting = true };
                case "beat": return new Func { Id = id, Label = "本体のリズム", Max = 9, Free = true };
                case "beat2": return new Func { Id = id, Label = "機能2のリズム（電気刺激の場合あり）", Max = 9, Free = true, Electric = true };
                case "zap": return new Func { Id = id, Label = "電気刺激・たたき（機種による）", Max = 1, Free = true, Electric = true };
                case "voice": return new Func { Id = id, Label = "音声", Max = 1, Free = true, Setting = true };
                case "power": return new Func { Id = id, Label = "強弱の段階", Max = 5, Free = true, Setting = true };
                case "turn": return new Func { Id = id, Label = "回転の向き", Max = 1, Free = true, Setting = true };
            }
            var s = _scales[id] = p[1][0] == '@' ? new Scale { List = Steps[p[1].Substring(1)] } : new Scale { Top = int.Parse(p[1]) };
            return new Func { Id = id, Label = Labels[id.Substring(0, 1)], Vibe = id[0] == 'v', Max = s.List != null ? s.List.Length - 1 : Math.Min(Fine, s.Top) };
        }

        static readonly int[] Colors = { 0, 0xFF0000, 0xFF6000, 0xFFD000, 0x00FF00, 0x00C8FF, 0x0000FF, 0xC000FF, 0xFFFFFF };

        // ---- building ----

        readonly Link[] _links; readonly Cmd[] _hello, _wake; readonly string _stroke; readonly string[] _commands; readonly int _keep;
        readonly byte[] _ask;

        /// <summary>What can be tried on a Svakom toy that says it can do more than the table knows.</summary>
        static readonly string[] SvakomFuncs = "v:10 s:10 t:10 o:10 k:10 r:10 heat light".Split(' ');
        static readonly string[] SvakomCommands = {
            "55 03 00 00 v?01 v 00", "55 09 00 00 s?01 s 00", "55 08 00 00 t?01 t 00", "55 07 00 00 o?01 o 00", "55 14 00 00 k?01 k 00", "55 0D r?01 r 00 00 00",
            "55 05 heat?01 heat?37 00 00 00", "55 A0 light?01:02 00 00 00 00" };

        /// <param name="type">The advertised name. Svakom and Satisfyer toys put their product number behind it: "name|SVA2:313", "name|SVA1:247:32", "name|SF:10005".</param>
        public TableModel(Brand brand, string type, IEnumerable<string> added)
        {
            Brand = brand;
            int bar = type.IndexOf('|'); string name = bar < 0 ? type : type.Substring(0, bar), number = bar < 0 ? "" : type.Substring(bar + 1);
            var n = Regex.Matches(number, @"\d+").Cast<Match>().Select(m => int.Parse(m.Value)).ToArray(); // SVA2:313 gives 2 and 313
            string[] row = Row(name); string title = name, protocol, funcs = null, commands = null;
            bool second = number.StartsWith("SVA2:");
            if (brand == Brand.Satisfyer)
            {
                protocol = "sf"; Known = n.Length > 0 && SatisfyerTable.TryGetValue(n[0], out row); Key = number == "" ? name : number;
                if (Known) title = row[1];
                funcs = string.Join(" ", Enumerable.Range(1, Known ? int.Parse(row[2]) : 1).Select(i => "v" + i + ":100"));
            }
            else if (second && SvakomTable.TryGetValue(n[1], out var made))
            {
                protocol = "sv2"; Known = true; Key = number; title = row != null ? row[1] : made[1]; funcs = made[2]; commands = made[3];
            }
            else if (row != null && Protocols[row[2]][1] == brand.ToString())
            {
                Known = row[0] != "OhMiBod*"; Key = name; protocol = row[2]; title = Known ? row[1] : name;
                if (row.Length > 3) { funcs = row[3]; commands = row.Length > 4 ? row[4] : null; }
            }
            else
            {
                protocol = Protocols.Values.First(p => p[1] == brand.ToString())[0].Substring(1);
                if (brand == Brand.Svakom) protocol = "sv2";
                Key = number == "" ? name : number;
                if (number.StartsWith("SVA1:"))
                {
                    // The older kind lists its functions in the advertisement.
                    int bits = n[2]; var ids = new List<string> { "v:10" }; commands = "55 03 00 00 v?01 v";
                    void Has(int bit, string spec, string command) { if ((bits >> bit & 1) != 0) { ids.Add(spec); commands += ";" + command; } }
                    Has(1, "heat", "55 05 heat?01 heat?37 00 00"); Has(3, "o:5", "55 07 00 00 o o?FF"); Has(4, "t:5", "55 08 00 00 t t?FF"); Has(5, "s:5", "55 09 00 00 s 00");
                    funcs = string.Join(" ", ids);
                }
            }
            Title = title;
            var proto = Protocols[protocol];
            string At(int i) => proto.Length > i ? proto[i] : "";
            _links = At(2).Split(' ').Select(HapticDeck.Link.Parse).ToArray();
            _hello = Fixed(At(3)); _wake = Fixed(At(4)); _keep = At(5) == "" ? 0 : int.Parse(At(5)); _stroke = At(6);
            funcs = funcs ?? At(7); commands = commands ?? At(8);
            if (brand == Brand.Svakom && protocol != "sam" && protocol != "sam2") _ask = second ? new byte[] { 0x55, 2, 0, 0, 0, 0, 0 } : new byte[] { 0x55, 0 };

            var own = funcs.Split(' ').Where(f => f != "").ToList();
            if (own.Contains("stroke") && _stroke != "blow") own.AddRange(new[] { "low", "high", "site" });
            var list = commands.Split(';').Where(c => c != "").ToList();
            var made2 = own.Select(Make).ToList();
            if (added != null) // a hand-added function needs its command as well
                foreach (var c in Catalog.Where(f => added.Contains(f.Id) && made2.All(o => o.Id != f.Id))) { Make(Spec(c.Id)); list.Add(Generic(c.Id)); }
            _commands = list.ToArray();
            Finish(made2, added);
        }

        static string Spec(string id) => SvakomFuncs.First(f => f.Split(':')[0] == id);
        static string Generic(string id) => SvakomCommands[Array.FindIndex(SvakomFuncs, f => f.Split(':')[0] == id)];
        static Cmd[] Fixed(string s) => s.Split(';').Where(c => c != "").Select(c => { var p = Port(ref c); return new Cmd(c.Split(' ').Select(Hex).ToArray(), p); }).ToArray();
        static byte Hex(string s) => byte.Parse(s, NumberStyles.HexNumber);
        static int Port(ref string command) { int i = command.IndexOf('>'); if (i < 0) return 0; int p = int.Parse(command.Substring(0, i)); command = command.Substring(i + 1); return p; }

        public override IEnumerable<Func> Catalog
        {
            get
            {
                if (Brand != Brand.Svakom) return new Func[0];
                // Making a function also sets its scale, so ask a fresh description for the ones this toy has.
                return SvakomFuncs.Select(f => { var p = f.Split(':'); _scales.TryGetValue(p[0], out var mine); var made = Make(f); if (mine != null) _scales[p[0]] = mine; return made; }).ToArray();
            }
        }

        // ---- commands ----

        static readonly Regex Name = new Regex(@"^[a-z]+\d?");
        static readonly HashSet<string> Together = new HashSet<string> { "sel", "any", "max", "nib", "st", "all" };

        string[] Motors => Funcs.Where(f => Regex.IsMatch(f.Id, @"^v\d$")).Select(f => f.Id).ToArray();

        IEnumerable<string> Involved(string command)
        {
            foreach (var token in command.Split(' ', '/', '&', '>', '^'))
            {
                string name = Name.Match(token).Value;
                if (name == "") continue;
                if (Together.Contains(name) || Together.Contains(name.TrimEnd('4'))) foreach (var m in Motors) yield return m;
                else yield return name.StartsWith("color") ? "color" : name;
            }
        }

        public override IEnumerable<byte[]> Encode(IReadOnlyDictionary<string, int> now, IReadOnlyDictionary<string, int> sent, bool force) => Commands(now, sent, force).Select(c => c.Data);

        public override IEnumerable<Cmd> Commands(IReadOnlyDictionary<string, int> now, IReadOnlyDictionary<string, int> sent, bool force)
        {
            foreach (var line in _commands)
            {
                string command = line; int port = Port(ref command);
                var funcs = Involved(command).Distinct().Select(Find).Where(f => f != null).ToArray();
                bool differs = funcs.Any(f => Get(now, f.Id) != Get(sent, f.Id));
                // A setting that was never touched stays as the toy has it.
                if (funcs.All(f => f.Setting)) { if (!funcs.Any(f => now.ContainsKey(f.Id)) || !differs && funcs.All(f => sent.ContainsKey(f.Id))) continue; }
                else if (!force && !differs) continue;
                var ways = command.Split('/');
                string way = ways.Length > 1 && funcs.All(f => Get(now, f.Id) == 0) ? ways[1] : ways[0];
                foreach (var frame in way.Split('&')) yield return new Cmd(frame.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).SelectMany(t => Value(t, now)).ToArray(), port);
            }
        }

        IEnumerable<byte> Value(string token, IReadOnlyDictionary<string, int> now)
        {
            if (Regex.IsMatch(token, "^[0-9A-F]{2}$")) return new[] { Hex(token) };
            var v = Motors.Select(m => Native(m, now)).ToArray();
            int one = v.Length > 0 ? v[0] : 0, two = v.Length > 1 ? v[1] : one;
            int Named(string id) => id == "any" ? v.Max() : Native(id, now);
            switch (token)
            {
                case "all": return v.Select(x => (byte)x);
                case "all4": return v.SelectMany(x => Enumerable.Repeat((byte)x, 4));
                case "sel": return new[] { (byte)(one == 0 == (two == 0) ? 0 : one > 0 ? 1 : 2) };
                case "max": return new[] { (byte)v.Max() };
                case "nib": return new[] { (byte)(one << 4 | two) };
                case "st": return new[] { (byte)((one > 0 ? 1 : 0) | (two > 0 ? 2 : 0)) };
                case "colorR": return new[] { (byte)(Colors[Get(now, "color")] >> 16) };
                case "colorG": return new[] { (byte)(Colors[Get(now, "color")] >> 8) };
                case "colorB": return new[] { (byte)Colors[Get(now, "color")] };
            }
            int i = token.IndexOfAny(new[] { '?', '+', '^', '~', '=' });
            if (i < 0) return new[] { (byte)Named(token) };
            int value = Named(token.Substring(0, i)); string rest = token.Substring(i + 1);
            if (token[i] == '+') return new[] { (byte)(value + int.Parse(rest)) };
            if (token[i] == '^') return new[] { (byte)(value | (Get(now, rest) > 0 ? 0x80 : 0)) };
            if (token[i] == '~') return new[] { (byte)Math.Max(value, Hex(rest)) };
            if (token[i] == '=') { var list = rest.Split(','); return new[] { value > 0 ? Hex(list[Math.Min(value, list.Length) - 1]) : (byte)0 }; }
            var when = rest.Split(':');
            return new[] { value > 0 ? Hex(when[0]) : when.Length > 1 ? Hex(when[1]) : (byte)0 };
        }

        public override byte[] ActionCommand(string id) => null;
        public override byte[] BatteryQuery => _ask;
        public override int? ReadBattery(byte[] r)
        {
            if (_ask == null || r.Length < 6 || r[0] != 0x55) return null;
            if (r[1] == 0x80) return Math.Min(100, (int)r[5]);
            return r[1] == 2 && r.Length >= 7 ? Math.Min(100, (int)r[2]) : (int?)null;
        }
        public override Link[] Links => _links;
        public override Cmd[] Hello => _hello;
        public override int KeepMs => _keep;

        // ---- strokes ----

        public override bool Strokes => _stroke != "" && Find("stroke") != null;

        public override int FastestMs
        {
            get
            {
                switch (_stroke)
                {
                    case "onyx": return 220;
                    case "blow": return 500;
                    case "piston": return 250;
                    default: return 290;
                }
            }
        }

        // Speed byte and the full-length strokes per second it gives, as measured by the makers of Haptic Connect.
        static readonly double[,] Keon = { { 17, 1.05 }, { 20, 1.25 }, { 25, 1.43 }, { 30, 1.71 }, { 35, 1.9 }, { 40, 2.13 }, { 50, 2.44 }, { 60, 2.86 }, { 80, 3.23 }, { 100, 3.57 } };
        static readonly double[,] Onyx = { { 12.65, 1.17 }, { 13.8, 1.56 }, { 14.95, 1.81 }, { 16.1, 1.96 }, { 17.25, 2.22 }, { 28.75, 3.08 }, { 34.5, 3.45 }, { 46, 3.85 }, { 57.5, 4.17 }, { 80.5, 4.55 }, { 100, 5 } };

        static double Lookup(double[,] t, double perSecond)
        {
            int last = t.GetLength(0) - 1;
            if (perSecond <= t[0, 1]) return t[0, 0];
            for (int i = 1; i <= last; i++)
                if (perSecond <= t[i, 1]) return t[i - 1, 0] + (t[i, 0] - t[i - 1, 0]) * (perSecond - t[i - 1, 1]) / (t[i, 1] - t[i - 1, 1]);
            return t[last, 0];
        }

        static byte Scaled(double x, double top) => (byte)Math.Round(Math.Max(0, Math.Min(1, x)) * top);

        public override Cmd[] Wake => _stroke == "handy" && Linked == 1 ? new[] { new Cmd(Rpc(Bytes(0xEA, 0x2B, 2, 8, 2))) } : _wake; // Handy, newer firmware: direct position mode

        uint _rpc;
        static byte[] Bytes(params int[] b) => b.Select(x => (byte)x).ToArray();
        static byte[] Varint(uint n) { var b = new List<byte>(); while (n > 127) { b.Add((byte)(n | 128)); n >>= 7; } b.Add((byte)n); return b.ToArray(); }
        static byte[] Field(byte[] tag, byte[] body) => tag.Concat(Varint((uint)body.Length)).Concat(body).ToArray();
        byte[] Rpc(byte[] request) => Bytes(8, 1).Concat(Field(Bytes(0x12), Bytes(0x10).Concat(Varint(++_rpc)).Concat(request).ToArray())).ToArray();

        public override Cmd Move(double from, double to, int ms, double strength)
        {
            double way = Math.Max(0.01, Math.Abs(to - from)), perSecond = way * 1000 / Math.Max(1, ms);
            switch (_stroke)
            {
                case "keon": case "onyx": return new Cmd(new byte[] { 3, 0, (byte)Math.Round(Lookup(_stroke == "keon" ? Keon : Onyx, perSecond)), Scaled(to, 99) });
                case "launch": return new Cmd(new byte[] { Scaled(to, 99), Math.Max((byte)1, Scaled(250 * Math.Pow(ms * 90 / (way * 100), -1.05), 99)) });
                case "piston": return new Cmd(new byte[] { 3, Scaled(to, 200), (byte)Math.Max(2, Math.Min(100, Math.Round(10 * Math.Pow(perSecond / 0.8512, 1.15)))) });
                case "loob": { int p = Math.Max(1, (int)Math.Round(to * 1000)); return new Cmd(new[] { (byte)(p >> 8), (byte)p, (byte)(ms >> 8), (byte)ms }); }
                case "tcode": { int p = (int)Math.Round(to * 9999); return new Cmd(new[] { (byte)p, (byte)(p >> 8), (byte)ms, (byte)(ms >> 8) }); }
                case "blow": return to > from ? new Cmd(new[] { Scaled(0.3 + 0.7 * strength, 255), (byte)Math.Min(50, ms / 50) }) : new Cmd(new byte[] { 255, (byte)Math.Max(3, Math.Min(50, ms / 50)) }, 1);
                case "handy":
                    if (Linked == 1) return new Cmd(Rpc(Field(Bytes(0xC2, 0x2E), Bytes(0x0D).Concat(BitConverter.GetBytes((float)to)).Concat(Bytes(0x10)).Concat(Varint((uint)ms)).Concat(Bytes(0x18, 1)).ToArray())));
                    var vector = Bytes(0x10).Concat(Varint((uint)ms)).Concat(Bytes(0x19)).Concat(BitConverter.GetBytes(to)).ToArray();
                    return new Cmd(Field(Bytes(0x0A), Field(Bytes(0x9A, 0x19), Field(Bytes(0x1A), vector))));
                default: throw new InvalidOperationException(_stroke);
            }
        }

        /// <summary>Stopping makes sense even when this program started nothing: air may still be out, or an older target running.</summary>
        public override bool HaltsBlind => _stroke == "blow" || _stroke == "handy" && Linked == 1;

        public override Cmd Halt(double at) =>
            _stroke == "blow" ? new Cmd(new byte[] { 255, 10 }, 1) // let the air back in
            : _stroke == "handy" && Linked == 1 ? new Cmd(Rpc(Bytes(0xD2, 0x2E, 0)))
            : Move(Math.Max(0, at - 0.05), at, 150, 0);
    }
}
