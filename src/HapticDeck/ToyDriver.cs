using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;
using static HapticDeck.Lang;

namespace HapticDeck
{
    /// <summary>An open connection to one toy.</summary>
    public interface IWire : IDisposable
    {
        /// <summary>Blocks until the data is handed over. Throws on failure.</summary>
        /// <param name="port">Which of the toy's write characteristics, see <see cref="Link.Ports"/></param>
        void Write(byte[] data, int port = 0);
        /// <summary>Which of the model's links was found.</summary>
        int Link { get; }
        /// <summary>See <see cref="ToyModel.Version"/>.</summary>
        int Version { get; }
        /// <summary>The battery characteristic, or null when there is none. Blocks.</summary>
        int? ReadBattery();
        event Action<byte[]> Received;
        /// <summary>Raised when the toy went away by itself.</summary>
        event Action Closed;
    }

    /// <summary>
    /// Lets the engine keep speaking Love Spouse while the output goes to another brand. The engine
    /// itself is unchanged, so nothing about Love Spouse toys depends on the code for the others.
    /// </summary>
    public sealed class SwitchDriver : IDriver
    {
        readonly IDriver _home;
        readonly object _gate = new object();
        IDriver _now;
        public SwitchDriver(IDriver loveSpouse) { _home = _now = loveSpouse; }
        public bool Real => _home is IRealDriver;
        /// <param name="driver">null for Love Spouse</param>
        public void Use(IDriver driver)
        {
            lock (_gate)
            {
                if (driver == _now) return;
                _now.Clear(); // a Love Spouse command left on air would never end
                _now = driver ?? _home;
            }
        }
        public void Show(byte command) { lock (_gate) _now.Show(command); }
        public void Clear() { lock (_gate) _now.Clear(); }
        public void Dispose() { lock (_gate) { _now.Dispose(); if (_now != _home) _home.Dispose(); } }
    }

    /// <summary>Stands in while a toy is being connected: nothing moves, and trying says why.</summary>
    public sealed class NoToyDriver : IDriver
    {
        public void Show(byte command) { if (command != 0 && command != 0x30 && command != 0x40) throw new InvalidOperationException(T("玩具とつながっていません")); }
        public void Clear() { }
        public void Dispose() { }
    }

    /// <summary>The nine Love Spouse rhythms as strengths, for toys that do not have them built in. An imitation, not a copy.</summary>
    public static class Rhythm
    {
        public const int StepMs = 125;
        static readonly int[][] Shapes = new[]
        {
            "8 3 0 7 2 0 0 0",                                   // heartbeat
            "2 3 4 5 6 7 8 9 8 7 6 5 4 3",                       // wave
            "9 9 0 0 6 6 0 0",                                   // jump
            "3 5 7 5 3 6 8 6 4 2",                               // twine
            "2 2 3 3 4 4 5 5 6 6 7 7 8 8 9 9 10 10 10 10 10 10", // climax
            "1 2 3 5 7 9 9 7 5 4 3 2 1 1 1 1",                   // sea
            "8 0 8 0 5 5 0 8 0 8 8 0",                           // dance
            "3 4 6 8 8 6 4 3 5 7 9 7 5",                         // swell
            "7 0 7 0 9 9 0 9 9 0 9 0",                           // cha-cha
        }.Select(s => s.Split(' ').Select(int.Parse).ToArray()).ToArray();

        public static int At(int mode, long ms) { var s = Shapes[mode - 1]; return s[(int)(ms / StepMs % s.Length)]; }
    }

    /// <summary>
    /// Drives one connected toy. Like the engine it has no queue: one thread compares what the toy
    /// should be doing with what it was last told, and sends the difference.
    /// </summary>
    public sealed class ToyDriver : IDriver
    {
        const int GapMs = 50, RetryMs = 300, AnswerMs = 1500, StopRepeats = 3, BatteryMs = 60000;

        volatile ToyModel _model;
        public ToyModel Model => _model;
        public bool Closed { get { lock (_gate) return _closed; } }
        readonly IWire _wire;
        readonly Func<Dictionary<string, int>> _parts; readonly Func<bool> _extras, _electric;
        readonly object _gate = new object();
        readonly Stopwatch _clock = Stopwatch.StartNew();
        readonly Queue<Cmd> _once = new Queue<Cmd>(); readonly List<Cmd> _hello = new List<Cmd>(); // the greeting goes before anything else
        readonly Thread _thread;
        Dictionary<string, int> _sent = new Dictionary<string, int>();
        int _level, _mode, _stops; long _modeStart, _asked, _done;
        bool _dirty = true, _force = true, _closed; string _error;
        // The stroke under way. Only the driver's own thread uses these.
        bool _stroking, _up, _woken; double _from, _to; long _start, _end; int _pace; double _low, _high = 1;
        volatile int _battery = -1;

        public int Battery => _battery;
        public event Action Changed;

        /// <param name="parts">Strengths set for single functions, already limited. Called without locks held.</param>
        /// <param name="extras">Whether functions other than vibration may move. Also called without locks held.</param>
        /// <param name="electric">Whether electric stimulation was unlocked. Without it there is none.</param>
        public ToyDriver(ToyModel model, IWire wire, Func<Dictionary<string, int>> parts, Func<bool> extras, Func<bool> electric = null)
        {
            _model = model; _wire = wire; _parts = parts; _extras = extras; _electric = electric ?? (() => false);
            model.Linked = wire.Link; model.Version = wire.Version;
            _wire.Received += OnReceived;
            _wire.Closed += OnClosed;
            _hello.AddRange(model.Hello);
            if (model.Question is byte[] q) _once.Enqueue(new Cmd(q));
            _thread = new Thread(Run) { IsBackground = true, Name = "toy", Priority = ThreadPriority.AboveNormal };
            _thread.Start();
        }

        void OnReceived(byte[] data)
        {
            string serial = Model.SerialState;
            Model.Learn(data);
            SetBattery(Model.ReadBattery(data));
            if (serial != Model.SerialState) { Wake(); Changed?.Invoke(); }
        }

        void SetBattery(int? percent) { if (percent is int b && b != _battery) { _battery = b; Changed?.Invoke(); } }

        void OnClosed() { lock (_gate) { _closed = true; Monitor.PulseAll(_gate); } }

        /// <summary>Takes one Love Spouse command byte and waits until the toy has been told.</summary>
        public void Show(byte command)
        {
            lock (_gate)
            {
                int high = command & 0xF0, low = command & 0x0F;
                if (command >= 0x11 && command <= 0x20) { _level = Math.Min(Protocol.MaxLevel, command - 0x10); _mode = 0; } // level 10 is 0x20, not 0x1A
                else if (low == 0) { _level = _mode = 0; _stops = StopRepeats; } // 00, 30 and 40 are stops
                else if (high == 0 || high == 0x30 || high == 0x40) { _level = 0; _mode = low; _modeStart = _clock.ElapsedMilliseconds; }
                long mine = ++_asked, until = _clock.ElapsedMilliseconds + AnswerMs;
                _dirty = true; _error = null;
                Monitor.PulseAll(_gate);
                while (_done < mine && !_closed && _error == null)
                {
                    long left = until - _clock.ElapsedMilliseconds;
                    if (left <= 0) throw new TimeoutException(T("玩具が応答しません"));
                    Monitor.Wait(_gate, (int)left);
                }
                if (_done < mine) throw new InvalidOperationException(_closed ? T("玩具とつながっていません") : _error);
            }
        }

        /// <summary>A connected toy keeps doing the last thing it was told, so there is no transmission to end.</summary>
        public void Clear() { }

        /// <summary>Call after a single function changed.</summary>
        public void Wake() { lock (_gate) { _dirty = true; Monitor.PulseAll(_gate); } }

        /// <summary>The same toy with other functions. Only while it is at rest.</summary>
        public void Replace(ToyModel model)
        {
            lock (_gate)
            {
                model.Linked = _wire.Link; model.Version = _wire.Version;
                _model = model; _sent = new Dictionary<string, int>(); _dirty = _force = true;
                if (model.Question is byte[] q) _once.Enqueue(new Cmd(q));
                Monitor.PulseAll(_gate);
            }
        }

        public void SendOnce(byte[] command) { lock (_gate) { _once.Enqueue(new Cmd(command)); Monitor.PulseAll(_gate); } }

        /// <summary>The engine's strength and the single functions, whichever is higher, on each function's own scale.</summary>
        public static Dictionary<string, int> Mix(ToyModel model, int level, Dictionary<string, int> parts, bool extras, bool electric = false)
        {
            var now = new Dictionary<string, int>();
            foreach (var f in model.Funcs)
            {
                bool set = parts.TryGetValue(f.Id, out int v);
                if (f.Electric ? !electric : !f.Vibe && !extras && !f.Setting) { if (!f.Action) now[f.Id] = 0; }
                else if (f.Main) now[f.Id] = Math.Max(f.FromLevel(level), set ? v : 0);
                else if (set && !f.Action) now[f.Id] = Math.Max(0, Math.Min(f.Max, v));
            }
            return now;
        }

        /// <summary>Full length in this many ms: 2 seconds at the gentlest, the toy's own limit at the strongest.</summary>
        static double FullMs(int pace, int top, int fastest) => 2000 * Math.Pow(fastest / 2000.0, top <= 1 ? 1 : (pace - 1) / (double)(top - 1));

        /// <summary>Adds the next move when one is due.</summary>
        void Stroke(Dictionary<string, int> target, bool stopping, List<Cmd> commands)
        {
            int Value(string id, int missing) => target.TryGetValue(id, out int v) ? v : missing;
            long now = _clock.ElapsedMilliseconds; var model = Model;
            double at = now >= _end || _end <= _start ? _to : _from + (_to - _from) * (now - _start) / (_end - _start);
            int pace = Value("stroke", 0), top = model.Find("stroke").Max;
            double low = Math.Min(80, Value("low", 0)) / 100.0, high = Math.Max(low + 0.2, Value("high", 100) / 100.0);
            void Go(double to, double ms)
            {
                if (!_woken) { commands.AddRange(model.Wake); _woken = true; }
                int time = (int)Math.Max(80, ms);
                commands.Add(model.Move(at, to, time, pace / (double)top));
                _from = at; _to = to; _start = now; _end = now + time;
            }
            if (pace == 0)
            {
                if (_stroking || stopping && (_end > 0 || model.HaltsBlind)) { commands.Add(model.Halt(at)); _from = _to = at; _end = Math.Max(1, _start = now); _stroking = false; }
                else if (target.TryGetValue("site", out int site) && (!_sent.TryGetValue("site", out int was) || was != site)) Go(site / 100.0, Math.Max(200, 1500 * Math.Abs(site / 100.0 - at)));
                return;
            }
            bool changed = pace != _pace || low != _low || high != _high;
            if (_stroking && now < _end && !changed) return;
            if (!_stroking) { _up = at < (low + high) / 2; _stroking = true; }
            else if (now >= _end) _up = !_up;
            _pace = pace; _low = low; _high = high;
            double goal = _up ? high : low;
            Go(goal, Math.Abs(goal - at) * FullMs(pace, top, model.FastestMs));
        }

        void Run()
        {
            long battery = 1000, repeat = 0, tick = 0; bool ticking = false;
            while (true)
            {
                lock (_gate)
                {
                    while (!_closed && !_dirty && _once.Count == 0)
                    {
                        long now = _clock.ElapsedMilliseconds, wait = battery - now;
                        if (_mode != 0) wait = Math.Min(wait, Rhythm.StepMs - (now - _modeStart) % Rhythm.StepMs);
                        if (_stops > 0) wait = Math.Min(wait, GapMs);
                        if (_stroking) wait = Math.Min(wait, _end - now);
                        if (repeat > 0) wait = Math.Min(wait, repeat - now);
                        if (ticking) wait = Math.Min(wait, tick - now);
                        if (wait <= 0) break;
                        bool signalled = Monitor.Wait(_gate, (int)wait);
                        if (!signalled && (_mode != 0 || _stops > 0 || _stroking || repeat > 0 || ticking)) break;
                    }
                    if (_closed) return;
                    _dirty = false;
                }

                var parts = _parts(); bool extras = _extras(), electric = _electric(); // take other locks, so not inside ours
                Dictionary<string, int> target; long asked; bool stopping; var commands = new List<Cmd>();
                lock (_gate)
                {
                    asked = _asked;
                    commands.AddRange(_hello);
                    target = Mix(Model, _mode != 0 ? Rhythm.At(_mode, _clock.ElapsedMilliseconds - _modeStart) : _level, parts, extras, electric);
                    // Writes without a reply can get lost, so a stop is said several times, as the official apps do.
                    stopping = _stops > 0;
                    bool again = repeat > 0 && _clock.ElapsedMilliseconds >= repeat;
                    commands.AddRange(Model.Commands(target, _sent, _force || stopping || again));
                    long moment = _clock.ElapsedMilliseconds;
                    if (Model.TickMs > 0 && (stopping || _force || moment >= tick))
                    {
                        ticking = Model.Tick(target, stopping, _force, commands);
                        tick = tick + Model.TickMs > moment && !stopping ? tick + Model.TickMs : moment + Model.TickMs; // an even beat
                    }
                    else if (Model.TickMs > 0) ticking = true; // something changed in between: look again on the beat
                    if (Model.Strokes) Stroke(target, stopping, commands);
                    bool moving = Model.KeepMs > 0 && Model.Funcs.Any(f => !f.Setting && target.TryGetValue(f.Id, out int on) && on > 0);
                    repeat = moving ? _clock.ElapsedMilliseconds + Model.KeepMs : 0;
                    _force = false;
                    while (_once.Count > 0) commands.Add(_once.Dequeue());
                }
                bool look = false;
                if (_clock.ElapsedMilliseconds >= battery) { battery = _clock.ElapsedMilliseconds + BatteryMs; if (Model.BatteryQuery is byte[] ask) commands.Add(new Cmd(ask)); else look = true; }

                string error = null;
                try { foreach (var c in commands) _wire.Write(c.Data, c.Port); }
                catch (Exception e) { error = e.Message; Log.Warn("toy: " + e.Message); }
                lock (_gate)
                {
                    if (error == null)
                    {
                        // One function going to rest deserves a second try as well.
                        if (_mode == 0 && _stops == 0 && target.Any(t => t.Value == 0 && _sent.TryGetValue(t.Key, out int was) && was > 0)) _stops = 1;
                        else if (stopping) _stops--;
                        _sent = target; _done = asked; _hello.Clear();
                    }
                    else { _error = error; _dirty = _force = true; _end = Math.Min(_end, _start + 1); }
                    Monitor.PulseAll(_gate);
                    if (_closed) return;
                }
                if (look && error == null)
                    try { SetBattery(_wire.ReadBattery()); } catch (Exception e) { Log.Info("toy battery: " + e.Message); } // not worth stopping for
                if (commands.Count > 0) Thread.Sleep(error == null ? GapMs : RetryMs);
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                // Let the repeats of a stop go out first.
                long until = _clock.ElapsedMilliseconds + 600;
                while (_stops > 0 && !_closed && until - _clock.ElapsedMilliseconds is long left && left > 0) Monitor.Wait(_gate, (int)left);
            }
            OnClosed();
            _thread.Join(1000);
            _wire.Received -= OnReceived;
            _wire.Closed -= OnClosed;
            _wire.Dispose();
        }
    }

    /// <summary>--dry-run: a few pretend toys, so the screens can be tried without any.</summary>
    public sealed class SimulatedRadio : IRadio
    {
        static readonly string[] Names = { "J-Viball", "J-RoseLin", "J-NewModel", "LVS-B11", "LVS-BA01", "LVS-CE01", "LVS-XX01",
            "Onyx+", "LOOB", "CycSA", "PowerBlow", "ERICA", "SX765B|SVA2:331", "SD020C|SVA2:20", "Chorus Pro", "MV Poco", "SF Toy|SF:10066", "OhMiBod Foxy", "Eidolon", "47L121000", "Linx 01", "D-LAB ESTIM01", "47L127000", "47L129000", "47L120300", "47L124000", "47L128000", "WB-KGL", "XY-2502", "EJX-Viba1" };

        public void Scan(Action<Found> found)
        {
            for (int i = 0; i < Names.Length; i++)
            {
                string name = Names[i].Split('|')[0];
                var f = GattRadio.Recognise((ulong)i + 1, name, new Guid[0], -50)
                    ?? new Found { Address = (ulong)i + 1, Name = name, Rssi = -50, Brand = Names[i].Contains("|SF") ? Brand.Satisfyer : Brand.Svakom };
                if (name != Names[i]) f.Type = Names[i];
                found(f);
            }
        }

        public void StopScan() { }
        public IWire Open(Found toy) => new Wire(toy.Name) { Text = toy.Brand == Brand.Lovense || toy.Brand == Brand.Linx, Table = ToyModel.For(toy.Brand, toy.Kind).Links != null };

        sealed class Wire : IWire
        {
            public string Type; public bool Text, Table;
            public int Link => 0;
            public int Version => 4;
            public int? ReadBattery() => Table ? 64 : (int?)null;
            public event Action<byte[]> Received;
            readonly Timer _reports; int _n;
            /// <summary>A Pawprints pressed for half a second every four, a Civet whose pressure comes and goes.</summary>
            public Wire(string name)
            {
                Type = name.Replace("LVS-", "");
                if (name != "47L120300" && name != "47L124000") return;
                _reports = new Timer(_ =>
                {
                    int n = Interlocked.Increment(ref _n), kpa = (int)(2500 + 1500 * Math.Sin(n / 15.0));
                    Received?.Invoke(name == "47L124000" ? new byte[] { 0xD0, 1, 0, 0, 0, 0, (byte)n, 0, (byte)kpa, (byte)(kpa >> 8), 0, 0 }
                        : new byte[] { 0xD0, 1, (byte)n, (byte)(n % 40 < 5 ? 1 : 0), (byte)(n % 40 < 5 ? 90 : 12), 3, 0xFC, 60, 30 });
                }, null, 100, 100);
            }
            public event Action Closed { add { } remove { } }
            public void Write(byte[] data, int port)
            {
                string s = Text ? Encoding.ASCII.GetString(data) : BitConverter.ToString(data);
                Log.Info("dry-run toy " + (port > 0 ? port + ">" : "") + s);
                if (s == "DeviceType;") Received?.Invoke(Encoding.ASCII.GetBytes(Type.TrimEnd('0', '1') + ":1:000000000000;"));
                if (Table && s.StartsWith("66-00-00-00-00-00-00-00-00-00-")) Received?.Invoke(new byte[] { 0x66, 0, 0, 0, 0, 2, 1, 188, 9, 255, 1, 2, 80, 80, 40, 1, 94, 9, 254, 60, 200, 10, 55, 1 }); // the wand's settings
                if (s == "Battery;") Received?.Invoke(Encoding.ASCII.GetBytes("85;"));
                if (s.StartsWith("{\"connect")) Received?.Invoke(Encoding.ASCII.GetBytes(s.Contains("1234567") ? "{\"result\":\"pass\",\"last_command\":\"connect\"}" : "{\"result\":\"fail\",\"last_command\":\"connect\"}"));
                if (s == "55-02-00-00-00-00-00") Received?.Invoke(new byte[] { 0x55, 2, 77, 0, 0, 0, 0 });
                if (s == "A0-00") Received?.Invoke(new byte[] { 0xA0, 0, 0, 0, 1, 72 });
            }
            public void Dispose() => _reports?.Dispose();
        }
    }
}
