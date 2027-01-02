using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace HapticDeck
{
    /// <summary>Puts one command on air until replaced or cleared. Throws on failure.</summary>
    public interface IDriver : IDisposable
    {
        void Show(byte command);
        void Clear();
    }

    /// <summary>A driver that really transmits (as against --dry-run): the Windows and Android home drivers both do.</summary>
    public interface IRealDriver : IDriver { }

    public sealed class EngineState
    {
        public Output Output;
        public string Source, PatternKey, Error;
        public int Limit, Channel;
        /// <summary>Who set single functions of a connected toy that are on now.</summary>
        public string[] PartSources;
        public bool Loop;
    }

    /// <summary>
    /// Decides what the toy should be doing right now and keeps the radio in step.
    /// There is no command queue: callers replace the target and the single worker thread
    /// sends the newest one, so a stop is never stuck behind earlier commands.
    /// </summary>
    public sealed class Engine : IDisposable
    {
        const int BurstMs = 1000, StopMs = 1200, ChannelStopMs = 500, MinGapMs = 40, RetryMs = 1000, StopRetries = 10, ExtraMs = 600;

        struct Tx { public byte Code; public int Ms; public string Extra; }

        readonly object _gate = new object();
        readonly IDriver _driver;
        /// <summary>false for --dry-run</summary>
        public bool Transmits => _driver is IRealDriver || _driver is SwitchDriver s && s.Real;
        readonly Thread _thread;
        readonly Stopwatch _clock = Stopwatch.StartNew();

        // Target
        Output _base; Pattern _pattern; long _patternStart; bool _loop = true;
        int _cap = Protocol.MaxLevel; string _source = "";
        Output? _pulse; long _pulseUntil;
        int _limit = Protocol.MaxLevel, _channel = 1; // function 2 can be electric, so it is opt-in
        bool _resend, _closing;

        // Single functions of a connected toy, on top of the target. Love Spouse toys have none.
        struct Part { public int Value, Max, Cap; public bool Free, Keep; public string Source; }
        readonly Dictionary<string, Part> _parts = new Dictionary<string, Part>();

        // Radio
        readonly LinkedList<Tx> _plan = new LinkedList<Tx>();
        Output _sent; int _sentChannel; long _frameEnds, _lastTx = -MinGapMs; bool _onAir; int _failures;
        readonly bool[] _channelUsed = new bool[3];
        string _error;
        // Functions of Love Spouse toys besides moving: what was said last, and until when that has to stay on air.
        const int Unsure = int.MinValue;
        readonly Dictionary<string, int> _said = new Dictionary<string, int>();
        string _saying; long _sayEnds; int _unsaid;

        /// <summary>Raised on arbitrary threads, never while the engine lock is held.</summary>
        public event Action Changed;

        public Engine(IDriver driver)
        {
            _driver = driver;
            _thread = new Thread(Run) { IsBackground = true, Name = "engine", Priority = ThreadPriority.AboveNormal };
            _thread.Start();
        }

        public EngineState State
        {
            get
            {
                lock (_gate)
                    return new EngineState
                    {
                        Output = Resolve(_clock.ElapsedMilliseconds, out _),
                        Source = _source, PatternKey = _pattern?.Key, Error = _error,
                        Limit = _limit, Channel = _channel, Loop = _loop,
                        PartSources = _parts.Values.Where(p => p.Value > 0 && !p.Keep).Select(p => p.Source).Distinct().ToArray(),
                    };
            }
        }

        /// <summary>Raised when everything was stopped on purpose, so that programs end as well.</summary>
        public event Action Stopped;

        public void Stop() { Halt(); Stopped?.Invoke(); }

        /// <summary>A stop that is part of a program, which goes on.</summary>
        public void Halt() => Update(() => { Reset(); _resend = true; RestParts(null); });

        /// <summary>Stops only if <paramref name="source"/> is what is playing.</summary>
        public void StopIf(string source) => Update(() => { if (_source == source) { Reset(); _resend = true; } RestParts(source); });

        /// <summary>Strengths of single functions with every limit applied.</summary>
        public Dictionary<string, int> Parts
        {
            get
            {
                lock (_gate)
                    return _parts.ToDictionary(p => p.Key, p => p.Value.Free ? p.Value.Value
                        : Math.Min(p.Value.Value, Math.Max(1, p.Value.Max * Math.Min(p.Value.Cap, _limit) / Protocol.MaxLevel)));
            }
        }

        public void SetPart(Func f, int value, string source, int cap = Protocol.MaxLevel) => Update(() =>
            _parts[f.Id] = new Part { Value = value, Max = f.Max, Cap = cap, Free = f.Free, Keep = f.Setting, Source = source });
        public void DropPart(string id) => Update(() => _parts.Remove(id));
        public void ClearParts() => Update(() => _parts.Clear());

        /// <summary>Stops moving functions, all or those of one source. Settings such as a light stay.</summary>
        void RestParts(string source)
        {
            foreach (var id in _parts.Where(p => !p.Value.Keep && (source == null || p.Value.Source == source)).Select(p => p.Key).ToArray()) _parts.Remove(id);
        }

        /// <summary>Waits until a stop has been sent completely.</summary>
        public bool WaitIdle(int ms)
        {
            long until = _clock.ElapsedMilliseconds + ms;
            while (_clock.ElapsedMilliseconds < until)
            {
                lock (_gate) if (!_resend && !_onAir && _plan.Count == 0 && NextExtra(out _) == null && _sent.Kind == OutputKind.Off && _clock.ElapsedMilliseconds - _lastTx > 30) return true;
                Thread.Sleep(20);
            }
            return false;
        }

        public void SetLevel(int level, string source, int cap = Protocol.MaxLevel) => Update(() =>
        {
            Reset();
            _base = Output.Level(level);
            if (_base.Kind == OutputKind.Off) { _resend = true; return; }
            _source = source; _cap = cap;
        });

        public void SetMode(int mode, string source)
        {
            var output = Output.Mode(mode);
            Update(() => { Reset(); _base = output; _source = source; });
        }

        public void Play(Pattern pattern, string source, int cap = Protocol.MaxLevel) => Update(() =>
        {
            Reset();
            _pattern = pattern; _patternStart = _clock.ElapsedMilliseconds;
            _source = source; _cap = cap;
        });

        /// <summary>A timed output on top of whatever is playing, which resumes afterwards.</summary>
        public void Pulse(Output output, long ms)
        {
            if (output.Kind == OutputKind.Off) { Stop(); return; }
            Update(() => { _pulse = output; _pulseUntil = _clock.ElapsedMilliseconds + ms; });
        }

        /// <summary>Changes the cap of what <paramref name="source"/> is already playing.</summary>
        public void SetCap(string source, int cap) => Update(() =>
        {
            if (_source == source) _cap = cap;
            foreach (var p in _parts.Where(p => p.Value.Source == source).ToArray()) { var part = p.Value; part.Cap = cap; _parts[p.Key] = part; }
        });

        public void SetLimit(int limit) => Update(() => _limit = Math.Max(1, Math.Min(Protocol.MaxLevel, limit)));
        public void SetLoop(bool loop) => Update(() => _loop = loop);

        public void SetChannel(int channel)
        {
            Protocol.ChannelStop(channel); // validates
            Update(() => { if (channel != _channel) { Reset(); _resend = true; _channel = channel; } });
        }

        void Reset() { _base = Output.Off; _pattern = null; _pulse = null; _source = ""; _cap = Protocol.MaxLevel; }

        void Update(Action change)
        {
            lock (_gate)
            {
                if (_closing) return;
                change();
                Monitor.PulseAll(_gate);
            }
            Changed?.Invoke();
        }

        Output Resolve(long now, out long wake)
        {
            wake = long.MaxValue;
            if (_pulse.HasValue)
            {
                if (now < _pulseUntil) { wake = _pulseUntil; return _pulse.Value.Capped(_limit); }
                _pulse = null;
            }
            if (_pattern == null) return _base.Capped(Math.Min(_cap, _limit));
            var o = _pattern.At(now - _patternStart, _loop, out long next);
            if (next == long.MaxValue) { Reset(); return Output.Off; }
            wake = now + next;
            return o.Capped(Math.Min(_cap, _limit));
        }

        /// <summary>The next function besides moving that has to be told something, or null.</summary>
        string NextExtra(out int value)
        {
            foreach (var id in LoveSpouseModel.Ids)
            {
                bool set = _parts.TryGetValue(id, out var part), told = _said.TryGetValue(id, out int said);
                value = set ? part.Value : 0;
                if (set ? !told || said != value : told && said != 0 && !LoveSpouseModel.IsSetting(id)) return id;
                if (!set && told && LoveSpouseModel.IsSetting(id)) _said.Remove(id); // it stays as it is, and is news when set again
            }
            value = 0;
            return null;
        }

        void BuildPlan(Output target)
        {
            _plan.Clear();
            _failures = 0;
            // Only a stop cuts in here. What was being said may not have arrived, so it is said again.
            if (_saying != null && _clock.ElapsedMilliseconds < _sayEnds) _said[_saying] = Unsure;
            _saying = null; _sayEnds = 0;
            bool leavingChannel = _sent.Kind == OutputKind.Mode && _sentChannel != 0;
            switch (target.Kind)
            {
                case OutputKind.Off:
                    if (!_parts.ContainsKey(LoveSpouseModel.Shock) && _said.TryGetValue(LoveSpouseModel.Shock, out int shock) && shock != 0)
                    {
                        Add(LoveSpouseModel.Code(LoveSpouseModel.Shock, 0), ChannelStopMs); // before anything else
                        _said[LoveSpouseModel.Shock] = 0;
                    }
                    // A split-channel rhythm has its own stop code; send that one first.
                    for (int c = 1; c <= 2; c++)
                        if (_channelUsed[c]) { Add(Protocol.ChannelStop(c), ChannelStopMs); _channelUsed[c] = false; }
                    Add(Protocol.LevelCode(0), StopMs);
                    break;
                case OutputKind.Level:
                    if (leavingChannel) Add(Protocol.ChannelStop(_sentChannel), 250);
                    Add(Protocol.LevelCode(target.Value), -1); // stays on air
                    break;
                case OutputKind.Mode:
                    if (_channel != 0) _channelUsed[_channel] = true;
                    // The toy plays the rhythm by itself, so a short burst is enough.
                    Add(Protocol.ModeCode(_channel, target.Value), BurstMs);
                    break;
            }
            _sent = target; _sentChannel = _channel; _frameEnds = 0;
        }

        void Add(byte code, int ms) => _plan.AddLast(new Tx { Code = code, Ms = ms });

        void Run()
        {
            while (true)
            {
                Tx? tx = null;
                bool notify = false;
                lock (_gate)
                {
                    while (true)
                    {
                        long now = _clock.ElapsedMilliseconds;
                        var target = Resolve(now, out long wake);
                        if (_resend || !target.Equals(_sent))
                        {
                            if (now < _sayEnds && target.Kind != OutputKind.Off) { Monitor.Wait(_gate, (int)(_sayEnds - now)); continue; }
                            long gap = _lastTx + MinGapMs - now;
                            if (gap > 0 && target.Kind != OutputKind.Off) { Monitor.Wait(_gate, (int)gap); continue; }
                            _resend = false;
                            BuildPlan(target);
                            notify = true;
                        }
                        if (now >= _frameEnds)
                        {
                            if (_plan.Count > 0) { tx = _plan.First.Value; _plan.RemoveFirst(); break; }
                        }
                        // A strength stays on air, so it makes room for a moment. The toy goes on by itself.
                        if (_plan.Count == 0 && (now >= _frameEnds || _frameEnds == long.MaxValue) && NextExtra(out int value) is string extra)
                        {
                            _said[extra] = value; _saying = extra; _sayEnds = now + ExtraMs;
                            tx = new Tx { Code = LoveSpouseModel.Code(extra, value), Ms = ExtraMs, Extra = extra };
                            if (_sent.Kind == OutputKind.Level) Add(Protocol.LevelCode(_sent.Value), -1);
                            break;
                        }
                        if (now >= _frameEnds)
                        {
                            if (_onAir) break;
                            if (_closing) return;
                        }
                        if (notify) break;
                        long until = Math.Min(wake, now >= _frameEnds ? long.MaxValue : _frameEnds) - now;
                        Monitor.Wait(_gate, (int)Math.Max(1, Math.Min(until, 60000)));
                    }
                }
                if (tx.HasValue || !notify) notify |= Transmit(tx);
                if (notify) Changed?.Invoke();
            }
        }

        /// <returns>true if the visible error state changed</returns>
        bool Transmit(Tx? tx)
        {
            string error = null;
            try
            {
                if (tx.HasValue) _driver.Show(tx.Value.Code); else _driver.Clear();
            }
            catch (Exception e)
            {
                error = e.Message;
                Log.Warn("Transmission failed: " + e.Message);
            }
            lock (_gate)
            {
                long now = _clock.ElapsedMilliseconds;
                _lastTx = now;
                _onAir = tx.HasValue && error == null;
                if (!tx.HasValue) error = _error; // clearing says nothing about send health
                else if (error == null) { _failures = 0; if (tx.Value.Extra != null) { _unsaid = 0; _sayEnds = now + ExtraMs; } _frameEnds = tx.Value.Ms < 0 ? long.MaxValue : now + tx.Value.Ms; }
                else if (tx.Value.Extra != null)
                {
                    _frameEnds = now + RetryMs; _sayEnds = 0;
                    if (++_unsaid < StopRetries) _said[tx.Value.Extra] = Unsure; else _unsaid = 0; // until the next change
                }
                else
                {
                    _frameEnds = now + RetryMs;
                    if (_sent.Kind != OutputKind.Off || ++_failures < StopRetries) _plan.AddFirst(tx.Value);
                }
                bool changed = error != _error;
                _error = error;
                return changed;
            }
        }

        /// <summary>Sends the stop command, waits for it to go out, then releases the radio.</summary>
        public void Dispose()
        {
            lock (_gate)
            {
                if (_closing) return;
                Reset(); _resend = true; _closing = true; RestParts(null);
                Monitor.PulseAll(_gate);
            }
            _thread.Join(3500);
            _driver.Dispose();
        }
    }
}
