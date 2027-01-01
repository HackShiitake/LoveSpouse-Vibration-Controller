using System;
using System.Collections.Generic;
using System.Linq;

namespace LoveSpouse
{
    /// <summary>
    /// The DG-Lab devices that vibrate: Opossum (a controller with two vibrators) and the Leoprage Wand.
    /// Both are told every 100 ms how the next 100 ms go, next to a strength from 0 to 200 that stays.
    /// </summary>
    public sealed class DgLabModel : ToyModel
    {
        const int QuietTicks = 4, NeutralPress = 100;

        public static bool Knows(string name) => name.StartsWith("47L127000") || name.StartsWith("47L129000");

        readonly object _lock = new object();
        readonly bool _wand;
        readonly string[] _motors;
        readonly int[] _last = { -1, -1 };
        int _seq, _quiet;
        readonly Sense[] _senses = new Sense[0]; // the Opossum is a controller, too
        byte[] _config; // the wand's own settings, as it reported them
        readonly int[] _asked = { -1, -1, -1 };

        public DgLabModel(string name)
        {
            Brand = Brand.DgLab; Key = name; Known = true;
            _wand = name.StartsWith("47L129000");
            Title = _wand ? "DG-Lab Leoprage Wand" : "DG-Lab Opossum";
            _motors = _wand ? new[] { "v1" } : new[] { "v1", "v2" };
            // The Opossum only takes its strength in tens.
            var all = _motors.Select(id => new Func { Id = id, Label = "振動", Vibe = true, Max = _wand ? 100 : 20 }).ToList();
            if (_wand) all.AddRange(new[]
            {
                new Func { Id = "touch", Label = "触れたときだけ振動", Max = 1, Setting = true, Free = true },
                new Func { Id = "brake", Label = "振動の切れのよさ（0で変更なし）", Max = 100, Setting = true, Free = true },
                new Func { Id = "press", Label = "押し当てたときの強さ（100で変化なし）", Max = 200, Initial = NeutralPress, Setting = true, Free = true },
            });
            if (!_wand) _senses = Buttons.Where(b => b != null).Select(b => new Sense { Id = "b" + b, Label = "ボタン", Tag = b, Switch = true })
                .Concat(new[] { "X", "Y", "Z" }.Select(a => new Sense { Id = "a" + a, Label = "傾き", Tag = a, Min = -32768, Max = 32767 })).ToArray();
            Finish(all, null);
        }

        static readonly Link[] Only = { new Link { Service = Link.Id("180c"), Ports = new[] { Link.Id("150a") }, BatteryService = Link.Id("180a"), Battery = Link.Id("1500"), Version = Link.Id("1501") } };
        static readonly string[] Buttons = { "SEL1", "SEL2", "HOME", null, null, null, null, null, "↑", "↓", "←", "→", "B", "A", "Y", "X" };
        public override Sense[] Senses => _senses;
        public override Link[] Links => Only;
        public override IEnumerable<Func> Catalog => new Func[0];
        public override IEnumerable<byte[]> Encode(IReadOnlyDictionary<string, int> now, IReadOnlyDictionary<string, int> sent, bool force) => new byte[0][];
        public override byte[] ActionCommand(string id) => null;
        public override byte[] BatteryQuery => null;
        public override int? ReadBattery(byte[] reply) => null;
        /// <summary>The wand: which settings it has. The Opossum: be controlled by Bluetooth.</summary>
        public override Cmd[] Hello
        {
            get
            {
                if (!_wand) return new[] { new Cmd(new byte[] { 0x50, 0xFF, 1 }) };
                var ask = new byte[24]; ask[0] = 0x66;
                return new[] { new Cmd(ask) };
            }
        }
        public override int TickMs => 100;

        public override bool Tick(IReadOnlyDictionary<string, int> target, bool stopping, bool force, List<Cmd> commands)
        {
            lock (_lock)
            {
                if (_wand) Settings(target, commands);
                var now = _motors.Select(id => stopping ? 0 : Math.Max(0, Math.Min(200, Get(target, id) * 200 / Find(id).Max))).ToArray();
                bool changed = force || stopping || now.Where((v, i) => v != _last[i]).Any();
                _quiet = now.All(v => v == 0) ? _quiet + 1 : 0;
                if (!changed && _quiet > QuietTicks) return _wand && _config == null && Get(target, "touch", -1) + Get(target, "brake", -1) + Get(target, "press", -1) > -3; // settings still to be said
                commands.Add(new Cmd(Wave(now)));
                if (changed) { commands.Add(new Cmd(Strength(now))); now.CopyTo(_last, 0); }
                return true;
            }
        }

        byte[] Wave(int[] now)
        {
            var b = new byte[_wand ? 6 : 20]; b[0] = 0xB0;
            if (_wand) b[1] = 0xC0;
            for (int i = 0; i < now.Length; i++)
                for (int k = 0; k < 4; k++) b[(_wand ? 2 : 8 + 8 * i) + k] = (byte)(now[i] > 0 ? 100 : 0);
            return b;
        }

        byte[] Strength(int[] now)
        {
            _seq = _seq % 15 + 1;
            if (_wand) return new byte[] { 0xB1, (byte)(_seq << 4 | 3), 0, (byte)now[0] }; // 3 = this is the strength
            return Version > 3
                ? new byte[] { 0xB3, (byte)_seq, 0x11, (byte)now[0], 0x11, (byte)now[1] }
                : new byte[] { 0xB3, (byte)now[0], (byte)now[1] };
        }

        /// <summary>
        /// The wand takes its settings all in one. 0 leaves a value alone, but the ones without that are
        /// repeated the way it reported them, so nothing is said before it has.
        /// </summary>
        void Settings(IReadOnlyDictionary<string, int> target, List<Cmd> commands)
        {
            if (_config == null) return;
            var want = new[] { Get(target, "touch", -1), Get(target, "brake", -1), Get(target, "press", -1) };
            if (want.SequenceEqual(_asked)) return;
            bool touch = want[0] != _asked[0] && want[0] >= 0, brake = want[1] != _asked[1] && want[1] > 0, press = want[2] != _asked[2] && want[2] >= 0;
            want.CopyTo(_asked, 0);
            if (!touch && !brake && !press) return;
            var b = new byte[24]; b[0] = 0x66;
            int sense = _config[9] >= 1 && _config[9] <= 100 ? _config[9] : 56;
            bool always = touch ? want[0] == 0 : _config[9] == 255;
            b[9] = (byte)(always ? 255 : sense);
            if (brake) b[12] = (byte)want[1];
            if (press) b[14] = (byte)(sbyte)(want[2] == NeutralPress ? 1 : want[2] - NeutralPress);
            b[16] = _config[16]; b[17] = _config[17]; // the M button
            b[18] = 255; b[22] = 55; b[23] = (byte)(_config[23] == 2 ? 2 : 1); // travel lock
            _config[9] = b[9];
            commands.Add(new Cmd(b));
        }

        public override void Learn(byte[] r)
        {
            if (!_wand && r.Length >= 10 && r[0] == 0xD0)
            {
                int down = r[2] << 8 | r[3], n = 0;
                for (int i = 0; i < 16; i++) if (Buttons[i] != null) _senses[n++].Value = down >> i & 1;
                for (int i = 0; i < 3; i++) _senses[n++].Value = (short)(r[4 + 2 * i] | r[5 + 2 * i] << 8);
                return;
            }
            if (!_wand || r.Length < 24 || r[0] != 0x66 || r[9] == 0) return;
            lock (_lock)
            {
                _config = (byte[])r.Clone();
                Find("touch").Initial = r[9] == 255 ? 0 : 1;
                Find("brake").Initial = Math.Min(100, (int)r[12]);
                Find("press").Initial = NeutralPress + Math.Max(-100, Math.Min(100, (int)(sbyte)r[14]));
            }
        }
    }
}
