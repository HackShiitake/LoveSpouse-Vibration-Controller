using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace HapticDeck
{
    public enum Brand { LoveSpouse, Joyhub, Lovense, Kiiroo, Loob, Handy, TCode, Melody, Vorze, OhMiBod, WeVibe, MagicMotion, MysteryVibe, Satisfyer, Svakom, Coyote, Linx, DgLab, Sensor, LoveSpouseLink, Sohimi }

    /// <summary>One thing a connected toy can do. Values run from 0 to <see cref="Max"/>.</summary>
    public sealed class Func
    {
        public string Id, Label;
        /// <summary>Number shown after the label when a toy has several of the same kind; 0 for none.</summary>
        public int No;
        public int Max = 20;
        /// <summary>Joyhub: the lowest byte that moves this motor.</summary>
        public int Floor;
        /// <summary>Joyhub: position in the strength frame, or -1.</summary>
        public int Channel = -1;
        public bool Vibe;
        /// <summary>Follows the strength slider, patterns, rhythms and the API.</summary>
        public bool Main;
        /// <summary>Kept when the toy is stopped (light, stroke range, position).</summary>
        public bool Setting;
        /// <summary>A button that sends one command.</summary>
        public bool Action;
        /// <summary>The strength limit means nothing here (on/off, built-in rhythm number, settings).</summary>
        public bool Free;
        /// <summary>Electric stimulation: needs its own unlocking, whatever else is allowed.</summary>
        public bool Electric;
        /// <summary>Shown until it is set.</summary>
        public int Initial;
        /// <summary>Switches itself off after this long.</summary>
        public int AutoOffMs => Safety.AutoOffMs(Id);

        public Func Copy() => (Func)MemberwiseClone();

        /// <summary>Strength 0-10 on this function's own scale. Any strength above 0 moves it.</summary>
        public int FromLevel(int level) => level <= 0 ? 0 : Math.Max(1, (int)Math.Round(level * Max / 10.0, MidpointRounding.AwayFromZero));
    }

    /// <summary>What a toy can do and how to say it. No radio in here.</summary>
    public abstract class ToyModel
    {
        public Brand Brand;
        public string Key, Title;
        /// <summary>false when the functions are a guess.</summary>
        public bool Known;
        public Func[] Funcs;

        public Func Find(string id) => Funcs.FirstOrDefault(f => f.Id == id);

        /// <summary>Everything of this brand that can be added by hand.</summary>
        public abstract IEnumerable<Func> Catalog { get; }

        /// <summary>Commands that bring the toy from <paramref name="sent"/> to <paramref name="now"/>; everything when forced.</summary>
        public abstract IEnumerable<byte[]> Encode(IReadOnlyDictionary<string, int> now, IReadOnlyDictionary<string, int> sent, bool force);
        public abstract byte[] ActionCommand(string id);
        public abstract byte[] BatteryQuery { get; }
        public abstract int? ReadBattery(byte[] reply);
        /// <summary>Asked once after connecting; the answer goes to <see cref="Learn"/>.</summary>
        public virtual byte[] Question => null;
        public virtual void Learn(byte[] reply) { }
        /// <summary>What it reports by itself, for programs.</summary>
        public virtual Sense[] Senses => new Sense[0];

        // ---- for toys that need more than one plain write characteristic ----

        /// <summary>null: found by the radio itself (Joyhub, Lovense).</summary>
        public virtual Link[] Links => null;
        /// <summary>Which of <see cref="Links"/> the toy turned out to have.</summary>
        public int Linked;
        /// <summary>Of the firmware, when <see cref="Link.Version"/> names a place to read it; otherwise 0.</summary>
        public int Version;
        /// <summary>Like <see cref="Encode"/>, with the characteristic to write to.</summary>
        public virtual IEnumerable<Cmd> Commands(IReadOnlyDictionary<string, int> now, IReadOnlyDictionary<string, int> sent, bool force) => Encode(now, sent, force).Select(b => new Cmd(b));
        /// <summary>Sent once after connecting. Must not move anything.</summary>
        public virtual Cmd[] Hello => new Cmd[0];
        /// <summary>The toy stops unless it is told again this often; 0 when it keeps going.</summary>
        public virtual int KeepMs => 0;

        // ---- strokers: told where to go, over and over ----

        /// <summary>"stroke" is the speed of an up and down movement that the driver makes out of single moves.</summary>
        public virtual bool Strokes => false;
        /// <summary>The quickest move from one end to the other.</summary>
        public virtual int FastestMs => 300;
        /// <summary>Sent once, before the very first move. Leaves the toy at its lower end.</summary>
        public virtual Cmd[] Wake => new Cmd[0];
        /// <param name="strength">0-1</param>
        public virtual Cmd Move(double from, double to, int ms, double strength) => throw new NotSupportedException();
        public virtual Cmd Halt(double at) => throw new NotSupportedException();
        public virtual bool HaltsBlind => false;

        // ---- electro-stimulators: told again and again what the next moment is like ----

        /// <summary>How often <see cref="Tick"/> is due; 0 for toys without it.</summary>
        public virtual int TickMs => 0;
        /// <returns>whether it needs to be called again without a change</returns>
        public virtual bool Tick(IReadOnlyDictionary<string, int> target, bool stopping, bool force, List<Cmd> commands) => false;
        /// <summary>null: no serial number needed. Otherwise "ask", "wait", "no" (wrong) or "ok".</summary>
        public string SerialState { get; protected set; }
        /// <summary>The command that opens the device, or null when this cannot be its number.</summary>
        public virtual byte[] Serial(string digits) => null;

        public static string BrandName(Brand b)
        {
            switch (b)
            {
                case Brand.LoveSpouse: case Brand.LoveSpouseLink: return "Love Spouse"; case Brand.Loob: return "LOOB"; case Brand.Handy: return "The Handy"; case Brand.TCode: return "T-code";
                case Brand.WeVibe: return "We-Vibe"; case Brand.MagicMotion: return "Magic Motion"; case Brand.Coyote: case Brand.DgLab: case Brand.Sensor: return "DG-Lab"; case Brand.Linx: return "ElectraStim"; case Brand.Sohimi: return "SOHIMI"; default: return b.ToString();
            }
        }

        protected static int Get(IReadOnlyDictionary<string, int> d, string id, int missing = 0) => d.TryGetValue(id, out int v) ? v : missing;

        /// <summary>Vibration is the main function. A toy without any uses its first motor.</summary>
        protected void Finish(IEnumerable<Func> own, IEnumerable<string> added)
        {
            var all = own.ToList();
            foreach (var id in added ?? new string[0])
                if (all.All(f => f.Id != id) && Catalog.FirstOrDefault(f => f.Id == id) is Func extra) all.Add(extra.Copy());
            foreach (var group in all.GroupBy(f => f.Label).Where(g => g.Count() > 1))
            {
                int n = 0;
                foreach (var f in group) f.No = ++n;
            }
            foreach (var f in all.Where(f => f.Label == "電気刺激")) f.Electric = true;
            var known = all.Where(f => added == null || !added.Contains(f.Id) || own.Any(o => o.Id == f.Id)).ToList();
            var mains = known.Where(f => f.Vibe).ToList();
            if (mains.Count == 0) mains = known.Where(f => !f.Free && !f.Setting && !f.Action && !f.Electric).Take(1).ToList();
            foreach (var f in mains) f.Main = true;
            Funcs = all.ToArray();
        }

        public static ToyModel For(Brand brand, string name, IEnumerable<string> added = null) =>
            brand == Brand.Joyhub ? new JoyhubModel(name, added) : brand == Brand.Lovense ? new LovenseModel(name, added) : brand == Brand.Coyote || brand == Brand.Linx ? new ShockModel(brand, name) : brand == Brand.DgLab ? new DgLabModel(name) : brand == Brand.Sensor ? new SensorModel(name) : brand == Brand.Sohimi ? new SohimiModel(name, added) : (ToyModel)new TableModel(brand, name, added);
    }

    public sealed class JoyhubModel : ToyModel
    {
        static readonly Dictionary<string, string[]> Table = Encoding.UTF8.GetString(Assets.Read("toys/joyhub.txt")).Split('\n')
            .Where(l => l.Length > 0 && l[0] != '#').Select(l => l.TrimEnd('\r').Split('|')).ToDictionary(r => r[0], StringComparer.OrdinalIgnoreCase);

        static readonly Dictionary<string, string> Motors = new Dictionary<string, string>
        {
            ["01"] = "振動", ["06"] = "振動", ["02"] = "吸引", ["14"] = "吸引", ["03"] = "ピストン", ["04"] = "電気刺激", ["05"] = "回転",
            ["07"] = "たたき", ["13"] = "たたき", ["08"] = "締めつけ", ["10"] = "なめる動き", ["11"] = "首ふり", ["18"] = "首ふり",
            ["12"] = "指の動き", ["19"] = "甘がみ", ["21"] = "うねる動き",
        };

        bool _air29; // newer firmware answers A029 and wants it for the air pump

        public static IEnumerable<string> Names => Table.Keys;

        public JoyhubModel(string name, IEnumerable<string> added)
        {
            Brand = Brand.Joyhub; Key = name;
            var own = new List<Func>();
            if (Table.TryGetValue(name, out var row))
            {
                Known = true; Title = row[1];
                for (int i = 0; i < 4; i++)
                {
                    string code = row[2].Substring(i * 2, 2);
                    if (code == "00") continue;
                    own.Add(Motor(i, Motors.TryGetValue(code, out var label) ? label : "動き", int.Parse(row[3].Substring(i * 3, 3)), code == "01" || code == "06"));
                }
                // Levelled switches come as code + number of steps, on/off extras as code + 00.
                if (row[4].Length == 4 && Switch(row[4].Substring(0, 2), int.Parse(row[4].Substring(2))) is Func s) own.Add(s);
                for (int i = 0; i + 1 < row[5].Length; i += 4) if (Switch(row[5].Substring(i, 2), 1) is Func x) own.Add(x);
                if (own.Any(f => f.Id == "inflate")) own.Add(Deflate);
            }
            else
            {
                Title = name;
                own.Add(Motor(0, "振動", 0, true));
            }
            Finish(own, added);
        }

        static Func Motor(int channel, string label, int floor, bool vibe) =>
            new Func { Id = "c" + (channel + 1), Label = label, Channel = channel, Floor = floor, Vibe = vibe };

        static Func Deflate => new Func { Id = "deflate", Label = "空気を抜く", Max = 1, Free = true };

        static Func Switch(string code, int steps)
        {
            switch (code)
            {
                case "02": case "14": return new Func { Id = "suck", Label = "吸引ポンプ", Max = steps, Free = steps == 1 };
                case "08": return new Func { Id = "squeeze", Label = "締めつけポンプ", Max = steps, Free = steps == 1 };
                case "21": return new Func { Id = "ripple", Label = "うねる動き", Max = steps, Free = steps == 1 };
                case "22": return new Func { Id = "depth", Label = "ピストンの深さ", Max = steps, Free = steps == 1 };
                case "15": return new Func { Id = "heat", Label = "加熱", Max = 1, Free = true };
                case "16": return new Func { Id = "light", Label = "ライト", Max = 1, Free = true, Setting = true };
                case "20": return new Func { Id = "squirt", Label = "噴射", Max = 1, Free = true };
                case "23": return new Func { Id = "inflate", Label = "ふくらませる", Max = 1, Free = true };
                default: return null;
            }
        }

        public override IEnumerable<Func> Catalog
        {
            get
            {
                for (int i = 0; i < 4; i++) yield return Motor(i, "動き", 0, false);
                foreach (var code in new[] { "02", "08", "21", "22" }) yield return Switch(code, 9);
                foreach (var code in new[] { "15", "16", "20", "23" }) yield return Switch(code, 1);
                yield return Deflate;
            }
        }

        public override IEnumerable<byte[]> Encode(IReadOnlyDictionary<string, int> now, IReadOnlyDictionary<string, int> sent, bool force)
        {
            bool Differs(Func f) => force || Get(now, f.Id) != Get(sent, f.Id);
            if (Funcs.Any(f => f.Channel >= 0 && Differs(f)))
            {
                var frame = new byte[] { 0xA0, 0x03, 0, 0, 0, 0, 0xAA };
                foreach (var f in Funcs.Where(f => f.Channel >= 0))
                {
                    int v = Get(now, f.Id);
                    if (v > 0) frame[2 + f.Channel] = (byte)(f.Floor + (int)Math.Round((255 - f.Floor) * v / (double)f.Max));
                }
                yield return frame;
            }
            foreach (var f in Funcs.Where(f => f.Channel < 0 && !f.Action && Differs(f)))
            {
                int v = Get(now, f.Id);
                if (f.Setting && !now.ContainsKey(f.Id)) continue; // never touched: leave it as the toy has it
                // The two air directions share one command, so an unchanged "off" must not cancel the other one.
                if (v == 0 && (f.Id == "inflate" && Get(now, "deflate") > 0 || f.Id == "deflate" && Get(now, "inflate") > 0)) continue;
                yield return SwitchCommand(f.Id, v);
            }
        }

        byte[] SwitchCommand(string id, int v)
        {
            byte on = (byte)(v > 0 ? 1 : 0), level = (byte)v, end = (byte)(v > 0 ? 0xFF : 0);
            switch (id)
            {
                case "suck": return new byte[] { 0xA0, 0x07, on, 0, level, end };
                case "squeeze": return new byte[] { 0xA0, 0x0D, 0, 0, level, end };
                case "ripple": return new byte[] { 0xA0, 0x25, 0, 0, level, end };
                case "depth": return new byte[] { 0xA0, 0x26, on, 0, level, end };
                case "heat": return new byte[] { 0xA0, 0x04, on, 0, on, end };
                case "light": return new byte[] { 0xA0, 0x14, on, 0, on, end };
                case "squirt": return new byte[] { 0xA0, 0x24, on, 0, on, end };
                default: return new byte[] { 0xA0, (byte)(_air29 ? 0x29 : 0x28), on, (byte)(v == 0 ? 0 : id == "inflate" ? 1 : 2), 0, 0 };
            }
        }

        public override byte[] ActionCommand(string id) => null;
        public override byte[] BatteryQuery => new byte[] { 0xA0, 0x00 };
        public override int? ReadBattery(byte[] r) => r.Length >= 6 && r[0] == 0xA0 && r[1] == 0 && r[5] <= 100 ? r[5] : (int?)null;
        public override byte[] Question => Funcs.Any(f => f.Id == "inflate" || f.Id == "deflate") ? new byte[] { 0xA0, 0x29 } : null;
        public override void Learn(byte[] r) { if (r.Length == 6 && r[0] == 0xA0 && r[1] == 0x29) _air29 = true; }
    }

    public sealed class LovenseModel : ToyModel
    {
        // Model letter(s) from "DeviceType;" -> title and functions. "=" means the motors are set together with Mply.
        static readonly Dictionary<string, string> Table = new Dictionary<string, string>
        {
            ["A"] = "Nora|v r reverse", ["C"] = "Nora|v r reverse", ["CE"] = "Nora 2|=v1 v2 r", ["CB"] = "Velvo|v r reverse",
            ["B"] = "Max|v p", ["P"] = "Edge|v1 v2", ["L"] = "Ambi|v", ["S"] = "Lush|v light", ["AN"] = "Lush Anal|v", ["Z"] = "Hush|v",
            ["ZA"] = "Synth|v", ["W"] = "Domi|v alight", ["O"] = "Osci|v", ["V"] = "Mission|v", ["CA"] = "Mission 2|v", ["X"] = "Ferri|v",
            ["R"] = "Diamo|v", ["TOYS"] = "Dolp|v", ["QB"] = "Fizz|v", ["F"] = "Sex Machine|vt", ["FS"] = "Mini Sex Machine|vt",
            ["J"] = "Dolce|v1 v2", ["OC"] = "Osci 3|v1 v2", ["ED"] = "Gush|v", ["EZ"] = "Gush 2|v", ["EB"] = "Hyphy|v1 v2", ["T"] = "Calor|v heat",
            ["EI"] = "Flexer|v", ["EI3"] = "Flexer|=v1 v2 f", ["N"] = "Gemini|v1 v2", ["EA"] = "Gravity|v1 v2t", ["Q"] = "Tenera|v",
            ["EL"] = "Ridge|v r reverse", ["U"] = "Lapis|=v1 v2 v3", ["SD"] = "Vulse|v", ["H"] = "Solace|mt low high", ["BA"] = "Solace Pro|mt low high site",
            ["WD"] = "Spinel|v1 v2t",
        };

        static Func Make(string id)
        {
            switch (id)
            {
                case "v": case "v1": case "v2": case "v3": return new Func { Id = id, Label = "振動", Vibe = true };
                case "vt": case "v2t": case "mt": case "t": return new Func { Id = id, Label = "ピストン" };
                case "r": return new Func { Id = id, Label = "回転" };
                case "p": return new Func { Id = id, Label = "締めつけポンプ", Max = 3 };
                case "f": return new Func { Id = id, Label = "指の動き" };
                case "s": return new Func { Id = id, Label = "吸引" };
                case "o": return new Func { Id = id, Label = "たたき" };
                case "q": return new Func { Id = id, Label = "突き上げ" };
                case "d": return new Func { Id = id, Label = "ピストンの深さ", Max = 3 };
                case "squirt": return new Func { Id = id, Label = "噴射" };
                case "heat": return new Func { Id = id, Label = "加熱", Max = 1, Free = true };
                case "preset": return new Func { Id = id, Label = "本体のリズム", Max = 10, Free = true };
                case "light": return new Func { Id = id, Label = "ライト", Max = 1, Free = true, Setting = true };
                case "alight": return new Func { Id = id, Label = "飾りライト", Max = 1, Free = true, Setting = true };
                case "low": return new Func { Id = id, Label = "ストロークの下端", Max = 80, Free = true, Setting = true };
                case "high": return new Func { Id = id, Label = "ストロークの上端", Max = 100, Free = true, Setting = true };
                case "site": case "point": return new Func { Id = id, Label = "位置", Max = 100, Free = true, Setting = true };
                case "reverse": return new Func { Id = id, Label = "回転の向きを変える", Action = true, Free = true };
                case "off": return new Func { Id = id, Label = "玩具の電源を切る", Action = true, Free = true };
                default: return null;
            }
        }

        readonly bool _mply, _zeroRange;

        public static IEnumerable<string> Symbols => Table.Keys;

        /// <param name="type">"P:37:0082059AD3BD;" as the toy reports it, or an advertised name such as "LVS-P36".</param>
        public LovenseModel(string type, IEnumerable<string> added)
        {
            Brand = Brand.Lovense;
            string symbol = Symbol(type, out int version);
            if (symbol == "EI" && version >= 3) symbol = "EI3";
            Key = symbol == "" ? type : symbol;
            _zeroRange = symbol == "H";
            string list = "v off";
            if (Table.TryGetValue(symbol, out var row))
            {
                Known = true;
                Title = row.Split('|')[0]; list = row.Split('|')[1] + " off";
            }
            else Title = symbol == "" ? "Lovense" : "Lovense " + symbol;
            _mply = list[0] == '=';
            Finish(list.TrimStart('=').Split(' ').Select(Make), added);
        }

        static readonly Dictionary<string, string> Odd = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["C15"] = "CA", ["Mission"] = "CA", ["B12"] = "BA", ["Max"] = "B", ["Gush"] = "ED", ["Edge"] = "P", ["Hush"] = "Z", ["Calor"] = "T", ["Nora"] = "A",
        };

        public static string Symbol(string type, out int version)
        {
            version = 0;
            // Some newer names carry a number, or the product's own name, in place of the model letters.
            var odd = Regex.Match(type ?? "", "^LVS-(C15|B12|Mission|Max|Gush|Edge|Hush|Calor|Nora)", RegexOptions.IgnoreCase);
            if (odd.Success && Odd.TryGetValue(odd.Groups[1].Value, out var letters)) return letters;
            var m = Regex.Match(type ?? "", @"^(?:(?:LVS|LOVE)-)?([A-Za-z]{1,8})[:-]?(\d{1,6})?");
            if (!m.Success) return "";
            int.TryParse(m.Groups[2].Value, out version);
            return m.Groups[1].Value.ToUpperInvariant();
        }

        public override IEnumerable<Func> Catalog =>
            "v v1 v2 v3 r reverse t d f s o q p squirt heat preset light alight low high point site off".Split(' ').Select(Make);

        public override IEnumerable<byte[]> Encode(IReadOnlyDictionary<string, int> now, IReadOnlyDictionary<string, int> sent, bool force)
        {
            var text = new List<string>();
            bool Differs(Func f) => Get(now, f.Id) != Get(sent, f.Id);
            bool InMply(Func f) => _mply && Array.IndexOf(new[] { "v1", "v2", "v3", "r", "f" }, f.Id) >= 0;
            var together = Funcs.Where(InMply).ToArray();
            if (together.Any(f => force || Differs(f))) text.Add("Mply:" + string.Join(":", together.Select(f => Get(now, f.Id))));
            foreach (var f in Funcs.Where(f => !f.Action && !InMply(f)))
            {
                int v = Get(now, f.Id);
                if (f.Setting)
                {
                    // Never touched means: leave the toy's own setting alone.
                    if (!now.ContainsKey(f.Id) || sent.ContainsKey(f.Id) && !Differs(f)) continue;
                    if (f.Id == "high" && now.ContainsKey("low") && (!sent.ContainsKey("low") || Get(now, "low") != Get(sent, "low"))) continue; // sent with "low"
                }
                else if (!(force && f.Id != "preset") && !Differs(f)) continue;
                text.Add(Command(f.Id, v, now));
            }
            return text.Select(t => Encoding.ASCII.GetBytes(t + ";"));
        }

        string Command(string id, int v, IReadOnlyDictionary<string, int> now)
        {
            switch (id)
            {
                case "v": case "vt": return "Vibrate:" + v;
                case "v1": return "Vibrate1:" + v;
                case "v2": case "v2t": return "Vibrate2:" + v;
                case "v3": return "Vibrate3:" + v;
                case "mt": return "Mply:" + v + ":" + (v == 0 && _zeroRange ? 0 : 20);
                case "t": return "Thrusting:" + v;
                case "r": return "Rotate:" + v;
                case "p": return "Air:Level:" + v;
                case "f": return "Finger:" + v;
                case "s": return "suck:" + v;
                case "o": return "Slap:" + v;
                case "q": return "Bumping:" + v;
                case "d": return "Depth:" + v;
                case "squirt": return "Squirt:" + v;
                case "heat": return "Heat:" + v;
                case "preset": return "Preset:" + v;
                case "light": return "Light:" + (v > 0 ? "on" : "off");
                case "alight": return "ALight:" + (v > 0 ? "On" : "Off");
                case "low": case "high":
                    // The app keeps the two ends at least 20 apart.
                    int low = Math.Min(80, Get(now, "low")), high = Math.Max(low + 20, Get(now, "high", 100));
                    return "SetStroke:" + low + ":" + Math.Min(100, high);
                case "site": return "FSetSite:" + v;
                case "point": return "SetPoint:" + v;
                default: throw new ArgumentException(id);
            }
        }

        public override byte[] ActionCommand(string id) => Encoding.ASCII.GetBytes(id == "off" ? "PowerOff;" : "RotateChange;");
        public override byte[] BatteryQuery => Encoding.ASCII.GetBytes("Battery;");

        public override int? ReadBattery(byte[] r)
        {
            var m = Regex.Match(Encoding.ASCII.GetString(r), @"^s?(\d{1,3});$");
            return m.Success && int.Parse(m.Groups[1].Value) is int v && v <= 100 ? v : (int?)null;
        }
    }
}
