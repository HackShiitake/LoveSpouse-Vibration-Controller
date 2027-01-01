using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace LoveSpouse
{
    /// <summary>
    /// Electro-stimulators. The strength slider, patterns and rhythms only shape the output ("wave"); how
    /// strong it can get is set per channel, starting at 0, and only from the app's own window. Output rises
    /// gradually and falls at once. Nothing is sent to the electrodes before the user has unlocked it.
    /// </summary>
    public sealed class ShockModel : ToyModel
    {
        const int WaveStep = 25; // percent of the wave it may rise per tick
        const int SettleTicks = 10, QuietTicks = 4, MenuTicks = 5;

        readonly object _lock = new object();
        readonly bool _linx, _old;
        public const string Coyote2 = "D-LAB ESTIM01";
        readonly Link[] _links;
        readonly int _defaultHz, _minHz, _maxHz, _top;

        int _wave, _quiet, _seq, _settle, _hz;
        // What the channel is at, what the slider last said, and whether we are still on the way there.
        // The buttons on the device win: a change made there stays until the slider is moved again.
        readonly int[] _now = new int[2], _goal = new int[2], _limit = new int[2]; readonly bool[] _moving = { true, true };

        public ShockModel(Brand brand, string name)
        {
            Brand = brand; Key = name; Known = true;
            _linx = brand == Brand.Linx; _old = name == Coyote2;
            Title = _linx ? "ElectraStim Linx" : _old ? "DG-Lab Coyote 2.0" : "DG-Lab Coyote 3.0";
            _links = new[] { _linx
                ? new Link { Service = new Guid("6e400001-b5a3-f393-e0a9-e50e24dcca9e"), Ports = new[] { new Guid("6e400002-b5a3-f393-e0a9-e50e24dcca9e") }, Reply = true }
                : _old ? new Link { Service = Own("180b"), Ports = new[] { Own("1504"), Own("1506"), Own("1505"), Own("1507") }, BatteryService = Own("180a"), Battery = Own("1500") }
                : new Link { Service = Link.Id("180c"), Ports = new[] { Link.Id("150a") }, BatteryService = Link.Id("180a"), Battery = Link.Id("1500") } };
            _top = _linx ? 99 : 100; _defaultHz = _linx ? 50 : 60; _minHz = _linx ? 32 : 1; _maxHz = _linx ? 150 : 100;
            _limit[0] = _limit[1] = _top;
            SerialState = _linx ? "ask" : null;
            Finish(new[]
            {
                new Func { Id = "wave", Label = "電気刺激", Electric = true },
                new Func { Id = "a", Label = "チャンネルAの強さ", Max = _top, Electric = true, Setting = true, Free = true },
                new Func { Id = "b", Label = "チャンネルBの強さ", Max = _top, Electric = true, Setting = true, Free = true },
                new Func { Id = "hz", Label = "刺激の周波数（Hz）", Max = _maxHz, Initial = _defaultHz, Electric = true, Setting = true, Free = true },
            }, null);
            Find("wave").Main = true;
        }

        static Guid Own(string id) => new Guid("955a" + id + "-0fe2-f5aa-a094-84b8d4f3e8ad");
        /// <summary>The 2.0 is told the range of its strength first.</summary>
        public override Cmd[] Hello => _old ? new[] { new Cmd(new byte[] { 0x0A, 0xD0, 0x07 }, 3) } : base.Hello;

        public override IEnumerable<Func> Catalog => new Func[0];
        public override IEnumerable<byte[]> Encode(IReadOnlyDictionary<string, int> now, IReadOnlyDictionary<string, int> sent, bool force) => new byte[0][];
        public override byte[] ActionCommand(string id) => null;
        public override Link[] Links => _links;
        public override int TickMs => 100;

        public override bool Tick(IReadOnlyDictionary<string, int> target, bool stopping, bool force, List<Cmd> commands)
        {
            lock (_lock)
            {
                if (_linx && SerialState != "ok") return false;
                int goal = stopping ? 0 : Math.Min(100, Get(target, "wave") * 5), before = _wave;
                _wave = Math.Min(goal, _wave + WaveStep);
                int hz = Get(target, "hz"); hz = hz <= 0 ? _defaultHz : Math.Max(_minHz, Math.Min(_maxHz, hz));
                bool changed = force;
                for (int i = 0; i < 2; i++)
                {
                    int slider = Math.Max(0, Math.Min(_limit[i], Get(target, i == 0 ? "a" : "b")));
                    if (force || slider != _goal[i]) { _goal[i] = slider; _moving[i] = true; }
                    if (_moving[i]) changed = true;
                }
                _settle = changed ? SettleTicks : Math.Max(0, _settle - 1);
                _quiet = goal == 0 && _wave == 0 ? _quiet + 1 : 0;
                return _linx ? Linx(hz, stopping, commands) : _old ? CoyoteOld(hz, changed, commands) : Coyote(before, hz, changed, commands);
            }
        }

        /// <summary>One step towards the slider: down at once, up by one.</summary>
        void Step(int i)
        {
            _now[i] = Math.Min(_goal[i], _now[i] + 1);
            _moving[i] = _now[i] != _goal[i];
        }

        // ---- Coyote: a packet describes the next 100 ms, without one the output ends by itself ----

        static byte Period(int hz)
        {
            int ms = Math.Max(10, Math.Min(1000, (int)Math.Round(1000.0 / hz)));
            return (byte)(ms <= 100 ? ms : ms <= 600 ? (ms - 100) / 5 + 100 : (ms - 600) / 10 + 200);
        }

        bool Coyote(int before, int hz, bool changed, List<Cmd> commands)
        {
            if (!changed && _quiet > QuietTicks) return false;
            var b = new byte[20]; b[0] = 0xB0;
            if (changed)
            {
                _seq = _seq % 15 + 1;
                int ways = 0;
                for (int i = 0; i < 2; i++) if (_moving[i]) { Step(i); ways |= i == 0 ? 0x0C : 0x03; } // 3 = this is the strength, 0 = leave it
                b[1] = (byte)(_seq << 4 | ways);
            }
            b[2] = (byte)_now[0]; b[3] = (byte)_now[1];
            for (int i = 0; i < 4; i++)
            {
                b[4 + i] = b[12 + i] = Period(hz);
                b[8 + i] = b[16 + i] = (byte)(_wave > before ? before + (_wave - before) * (i + 1) / 4 : _wave);
            }
            commands.Add(new Cmd(b));
            return true;
        }

        // ---- Coyote 2.0: strength (ten times the number shown) and the next 100 ms of each channel go separately ----

        bool CoyoteOld(int hz, bool changed, List<Cmd> commands)
        {
            if (!changed && _quiet > QuietTicks) return false;
            int ms = Math.Max(10, Math.Min(1000, (int)Math.Round(1000.0 / hz)));
            int pulses = (int)(16 * Math.Sqrt(ms / 1000.0)), wave = _wave / 5 << 15 | ms - pulses << 5 | pulses; // pulses 1 ms apart, then a pause
            for (int i = 0; i < 2; i++) commands.Add(new Cmd(Three(wave), i + 1));
            if (changed)
            {
                for (int i = 0; i < 2; i++) if (_moving[i]) Step(i);
                commands.Add(new Cmd(Three(_now[0] * 10 << 11 | _now[1] * 10)));
            }
            return true;
        }

        static byte[] Three(int v) => new[] { (byte)v, (byte)(v >> 8), (byte)(v >> 16) };

        // ---- Linx: JSON; gives pulses only in its streaming mode ----

        bool _streaming; int _ticks;
        static Cmd Say(string json) => new Cmd(Encoding.UTF8.GetBytes(json));
        static Cmd Amp(int channel, int v) => Say("{\"channel\":" + channel + ",\"amp\":" + v + "}");
        static Cmd Width(int percent) => Say("{\"channel\":3,\"stream_pw\":" + (20 + percent * 130 / 100) + ",\"timestamp\":0}");
        static Cmd Hz(int hz) => Say("{\"freq\":" + hz + ",\"timestamp\":0}");

        bool Linx(int hz, bool stopping, List<Cmd> commands)
        {
            // The narrowest pulse still gives a little, so a rest soon leaves the mode, and a stop does at once.
            if (_wave == 0 && (stopping || !_streaming || _quiet > MenuTicks))
            {
                if (_streaming || stopping) commands.Add(Say("{\"mode\":\"menu\"}")); // this also puts both channels to 0
                _streaming = false; _now[0] = _now[1] = 0; _moving[0] = _moving[1] = false;
                return false;
            }
            if (!_streaming)
            {
                _streaming = true; _hz = 0; _wave = 0; _now[0] = _now[1] = 0; _moving[0] = _moving[1] = true;
                commands.Add(Say("{\"mode\":\"flick\",\"banner\":\"Video_Stream\",\"channel\":3,\"stream_width_min\":20,\"stream_width_max\":150,\"timestamp\":0}"));
            }
            if (_hz != hz) { _hz = hz; commands.Add(Hz(hz)); }
            commands.Add(Width(_wave));
            for (int i = 0; i < 2; i++) if (_moving[i]) { Step(i); commands.Add(Amp(i + 1, _now[i])); }
            if (++_ticks % 10 == 0) commands.Add(new Cmd(Status));
            return true;
        }

        static readonly byte[] Status = Encoding.UTF8.GetBytes("{\"status\":\"full\"}");
        public override byte[] BatteryQuery => SerialState == "ok" ? Status : null;

        // ---- answers ----

        public override byte[] Serial(string digits)
        {
            digits = (digits ?? "").Trim();
            if (!_linx || digits.Length != 7 || !digits.All(c => c >= '0' && c <= '9') || int.Parse(digits) == 0) return null;
            lock (_lock) SerialState = "wait";
            return Encoding.UTF8.GetBytes("{\"connect\":" + int.Parse(digits) + "}");
        }

        readonly StringBuilder _heard = new StringBuilder(); int? _battery;

        public override void Learn(byte[] r)
        {
            lock (_lock)
            {
                if (!_linx)
                {
                    if (_old)
                    {
                        if (r.Length != 3) return;
                        int both = r[0] | r[1] << 8 | r[2] << 16;
                        Reported(0, (both >> 11 & 2047) / 10); Reported(1, (both & 2047) / 10);
                        return;
                    }
                    if (r.Length < 4 || r[0] != 0xB1) return;
                    Reported(0, r[2]); Reported(1, r[3]);
                    return;
                }
                foreach (char c in Encoding.UTF8.GetString(r)) // an answer can come in pieces
                {
                    if (_heard.Length == 0 && c != '{') continue;
                    _heard.Append(c);
                    string s = _heard.ToString();
                    if (c == '}' && s.Count(x => x == '{') == s.Count(x => x == '}')) { _heard.Clear(); Answer(s); }
                    else if (s.Length > 4096) _heard.Clear();
                }
            }
        }

        void Answer(string json)
        {
            Dictionary<string, object> all;
            try { all = Json.Read(json); } catch (Exception e) { Log.Info("linx: " + e.Message); return; }
            string result = all.Str("result") ?? "", about = all.Str("last_command") ?? all.Str("command") ?? "";
            if (SerialState == "wait")
            {
                if (result.Equals("pass", StringComparison.OrdinalIgnoreCase)) SerialState = "ok";
                else if (result.Equals("fail", StringComparison.OrdinalIgnoreCase)) SerialState = about.Equals("connect", StringComparison.OrdinalIgnoreCase) ? "no" : "ask";
            }
            foreach (var from in new[] { all, all.TryGetValue("info", out var info) ? info as Dictionary<string, object> : null }.Where(x => x != null))
            {
                for (int i = 0; i < 2; i++)
                {
                    if (from.ContainsKey("lim_" + (i + 1))) _limit[i] = Math.Max(0, Math.Min(_top, from.Int("lim_" + (i + 1), _top)));
                    if (_streaming && from.ContainsKey("amp_ch" + (i + 1))) Reported(i, from.Int("amp_ch" + (i + 1), 0));
                }
                if (from.ContainsKey("battery")) _battery = Math.Max(0, Math.Min(100, from.Int("battery", 0)));
            }
        }

        /// <summary>Right after a change of ours the answers still lag behind, so only a settled one means the device's own buttons.</summary>
        void Reported(int i, int value)
        {
            if (!_moving[i] && _settle == 0 && value != _now[i]) _now[i] = Math.Min(_top, value);
        }

        public override int? ReadBattery(byte[] reply) { lock (_lock) { var b = _battery; _battery = null; return b; } }
    }
}
