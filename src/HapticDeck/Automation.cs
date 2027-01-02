using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using static HapticDeck.Lang;

namespace HapticDeck
{
    /// <summary>
    /// Programs made of blocks, built on the screen in auto.js. They press the same buttons a person could:
    /// limits, confirmations and the unlocking of electric stimulation apply, and the strength of an
    /// electrode channel stays out of reach. Whatever ends a program also stops what it moved.
    /// </summary>
    public sealed class Automation : IDisposable
    {
        public const string Source = "auto:";
        const int Largest = 256 << 10, MostPrograms = 100, MostBlocks = 1000, Deepest = 20, LookMs = 20, WatchMs = 100;

        sealed class Trouble : Exception { public Trouble(string m) : base(m) { } }

        sealed class Run
        {
            public string Id, Error, Owner; public RemoteSession Guest; public Dictionary<string, object> Program;
            public readonly CancellationTokenSource Stop = new CancellationTokenSource();
            public readonly Stopwatch Clock = Stopwatch.StartNew();
            public readonly ConcurrentDictionary<string, int> Active = new ConcurrentDictionary<string, int>();
            public readonly ConcurrentDictionary<string, double> Vars = new ConcurrentDictionary<string, double>(), Before = new ConcurrentDictionary<string, double>();
            public HashSet<string> Uses; public Task Task;
        }

        readonly object _gate = new object();
        readonly Engine _engine; readonly ToyHub _main; readonly Rack _rack; readonly PatternStore _patterns; readonly string _file;
        readonly List<Dictionary<string, object>> _all = new List<Dictionary<string, object>>();
        readonly Dictionary<string, Run> _runs = new Dictionary<string, Run>();
        readonly Dictionary<string, string> _errors = new Dictionary<string, string>();
        /// <summary>The avatar in VRChat, which programs see as one more sensor. null without a window.</summary>
        public VrchatLink Vrchat { get; set; }
        readonly Random _random = new Random();
        bool _disposed;

        public event Action Changed;
        /// <summary>A program was made, changed or deleted.</summary>
        public event Action Edited;
        int _revision;
        public int Revision => Volatile.Read(ref _revision);

        /// <param name="file">Where programs are kept; null to forget them.</param>
        public Automation(Engine engine, ToyHub main, Rack rack, PatternStore patterns, string file = null)
        {
            _engine = engine; _main = main; _rack = rack; _patterns = patterns; _file = file;
            _engine.Stopped += MainStopped; _rack.Stopped += StopUsing;
            Load();
        }

        void Raise() => Changed?.Invoke();

        // ---- the programs ----

        static string Name(Dictionary<string, object> p) => p.Str("name") ?? "";
        static IEnumerable<Dictionary<string, object>> List(Dictionary<string, object> b, string key) => (b.TryGetValue(key, out var v) ? v as object[] ?? new object[0] : new object[0]).OfType<Dictionary<string, object>>();
        static readonly string[] Bodies = { "body", "other" };

        static int Count(IEnumerable<Dictionary<string, object>> blocks, int depth)
        {
            if (depth > Deepest) return MostBlocks + 1;
            int n = 0;
            foreach (var b in blocks) { n++; foreach (var k in Bodies) n += Count(List(b, k), depth + 1); if (n > MostBlocks) break; }
            return n;
        }

        static IEnumerable<Dictionary<string, object>> Flat(IEnumerable<Dictionary<string, object>> blocks) => blocks.SelectMany(b => new[] { b }.Concat(Bodies.SelectMany(k => Flat(List(b, k)))));

        public object[] Programs { get { lock (_gate) return _all.ToArray(); } }
        Dictionary<string, object> Find(string id) { lock (_gate) return _all.FirstOrDefault(p => p.Str("id") == id); }

        /// <summary>Adds a program or replaces the one with the same id. What is running goes on as it was.</summary>
        /// <returns>false when it is too large or has no id</returns>
        public bool Save(Dictionary<string, object> p)
        {
            if (p == null || string.IsNullOrEmpty(p.Str("id")) || p.Str("id").Length > 40 || Count(List(p, "blocks"), 1) > MostBlocks) return false;
            p = new Dictionary<string, object> { ["id"] = p.Str("id"), ["name"] = Cut(Name(p), 40), ["color"] = Cut(p.Str("color") ?? "", 10), ["hold"] = p.Bool("hold"), ["button"] = p.Bool("button"), ["blocks"] = Clean(List(p, "blocks")) };
            if (Json.Write(p).Length > Largest) return false; // all of them together must stay readable
            lock (_gate)
            {
                int i = _all.FindIndex(x => x.Str("id") == p.Str("id"));
                if (i < 0 && _all.Count >= MostPrograms) return false;
                if (i < 0) _all.Add(p); else _all[i] = p;
                _errors.Remove(p.Str("id"));
                Write();
            }
            Raise(); Edited?.Invoke();
            return true;
        }

        static readonly HashSet<string> Types = new HashSet<string> { "level", "part", "follow", "mode", "pattern", "stop", "wait", "until", "repeat", "forever", "loop", "if", "both", "set", "add", "run", "end" };
        static bool Plain(object v) => v is string s ? s.Length <= 200 : v is bool || v is int || v is long || v is decimal || v is double;

        /// <summary>Keeps only what a block can have. Programs may come from a guest, and every screen has to be able to open them.</summary>
        static object[] Clean(IEnumerable<Dictionary<string, object>> blocks) => blocks.Where(b => b.Str("t") is string t && Types.Contains(t)).Select(b =>
        {
            var clean = b.Where(x => x.Key.Length <= 10 && Plain(x.Value)).ToDictionary(x => x.Key, x => x.Value);
            foreach (var k in Bodies) if (b.ContainsKey(k)) clean[k] = Clean(List(b, k));
            if (b.Str("t") == "until" || b.Str("t") == "loop" || b.Str("t") == "if")
                clean["if"] = b.TryGetValue("if", out var c) && c is Dictionary<string, object> test ? test.Where(x => x.Key.Length <= 10 && Plain(x.Value)).ToDictionary(x => x.Key, x => x.Value)
                    : new Dictionary<string, object> { ["c"] = "elapsed", ["v"] = 60 };
            return (object)clean;
        }).ToArray();

        static string Cut(string s, int n) => s.Length > n ? s.Substring(0, n) : s;

        public void Delete(string id) { Stop(id); lock (_gate) { _all.RemoveAll(p => p.Str("id") == id); Write(); } Raise(); Edited?.Invoke(); }

        void Load()
        {
            try
            {
                if (_file == null || !File.Exists(_file)) return;
                var saved = Json.Read(File.ReadAllText(_file), 32 << 20);
                if (!saved.ContainsKey("programs")) { Log.Warn("programs cannot be read"); File.Copy(_file, _file + ".broken", true); } // the next save would be the end of it
                foreach (var p in List(saved, "programs")) if (!string.IsNullOrEmpty(p.Str("id")) && Count(List(p, "blocks"), 1) <= MostBlocks) _all.Add(p);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Log.Warn(e.Message); }
        }

        void Write()
        {
            _revision++;
            if (_file == null) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_file));
                string fresh = _file + ".new"; // never leave half a file behind
                File.WriteAllText(fresh, Json.Write(new { programs = _all }));
                if (File.Exists(_file)) File.Replace(fresh, _file, null); else File.Move(fresh, _file);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Log.Warn(e.Message); }
        }

        // ---- starting and stopping ----

        public bool Running(string id) { lock (_gate) return _runs.ContainsKey(id); }

        public bool IsButton(string id) => Find(id)?.Bool("button") == true;
        public string ErrorOf(string id) { lock (_gate) return _errors.TryGetValue(id, out var e) ? e : null; }

        /// <param name="guest">The share link it was started through; its rules apply to everything the program does.</param>
        /// <param name="owner">The guest who started it. It ends when they are gone.</param>
        /// <param name="api">The number of the API call that started it.</param>
        public bool Start(string id, RemoteSession guest = null, string owner = null, double? api = null)
        {
            var p = Find(id);
            if (p == null) return false;
            var run = new Run { Id = id, Program = p, Guest = guest, Owner = owner };
            if (api is double number) run.Vars["API"] = number;
            run.Uses = new HashSet<string>(); Collect(p, run.Uses, new HashSet<string>());
            lock (_gate)
            {
                if (_disposed || _runs.ContainsKey(id)) return false;
                _errors.Remove(id);
                if (Obstacle(run) is string why) { _errors[id] = why; run = null; }
                else _runs[id] = run;
            }
            if (run == null) { Raise(); return false; }
            run.Task = Task.Run(() => Go(run));
            Raise();
            return true;
        }

        /// <summary>The devices a program needs, including those of programs it calls.</summary>
        void Collect(Dictionary<string, object> p, HashSet<string> uses, HashSet<string> seen)
        {
            if (!seen.Add(p.Str("id"))) return;
            foreach (var b in Flat(List(p, "blocks")))
            {
                if (b.Str("t") == "run") { if (Find(b.Str("p") ?? "") is Dictionary<string, object> q) Collect(q, uses, seen); continue; }
                foreach (var s in new[] { b, b.TryGetValue("if", out var c) ? c as Dictionary<string, object> : null })
                    foreach (var k in new[] { "d", "sd" }) if (s?.Str(k) is string d && d != "" && d != "all") uses.Add(d);
            }
        }

        (Engine engine, ToyHub hub, string name)? Device(string id)
        {
            if (id == "main") return (_engine, _main, _main.Model?.Title ?? "Love Spouse");
            return _rack.Find(id) is Rack.Unit u ? (u.Engine, u.Hub, u.Name) : ((Engine, ToyHub, string)?)null;
        }

        /// <summary>Why a program cannot run now, or null.</summary>
        string Obstacle(Run run)
        {
            foreach (var id in run.Uses)
            {
                if (id == VrchatLink.DeviceId && Vrchat != null) { if (Vrchat.Enabled) continue; return T("VRChatとの連携がオフです。「設定」でオンにしてください"); }
                if (!(Device(id) is var (_, hub, name))) return T("使う機器の一部が、追加されていません。ブロックの機器を選び直してください");
                if (id == "main" ? !hub.Usable : hub.Model == null) return T("「{name}」がつながっていません", "name", name);
            }
            return null;
        }

        public void Stop(string id) { Run r; lock (_gate) _runs.TryGetValue(id, out r); r?.Stop.Cancel(); }

        /// <summary>Ends every program. What they moved stops with them.</summary>
        public void StopAll() { Run[] all; lock (_gate) all = _runs.Values.ToArray(); foreach (var r in all) r.Stop.Cancel(); }

        Run[] Of(RemoteSession guest) { lock (_gate) return _runs.Values.Where(r => r.Guest == guest).ToArray(); }
        public bool HasGuest(RemoteSession guest) => Of(guest).Length > 0;
        /// <summary>Ends programs started through a share link: all, or those of some guests.</summary>
        public void StopGuests(RemoteSession guest, Func<string, bool> who = null) { foreach (var r in Of(guest)) if (who == null || who(r.Owner)) r.Stop.Cancel(); }
        public void SetCap(RemoteSession guest) { foreach (var r in Of(guest)) foreach (var d in r.Uses) Device(d)?.engine.SetCap(Source + r.Id, guest.Cap); }

        void MainStopped() => StopUsing("main");
        void StopUsing(string device) { Run[] all; lock (_gate) all = _runs.Values.Where(r => r.Uses.Contains(device)).ToArray(); foreach (var r in all) r.Stop.Cancel(); }

        async Task Go(Run run)
        {
            using (var inner = CancellationTokenSource.CreateLinkedTokenSource(run.Stop.Token))
            {
                var watch = Watch(run, inner);
                try { await Blocks(run, List(run.Program, "blocks"), 0, inner.Token); }
                catch (OperationCanceledException) { }
                catch (Trouble e) { run.Error = run.Error ?? e.Message; }
                catch (Exception e) { Log.Warn("program: " + e); run.Error = e.Message; }
                inner.Cancel();
                await watch;
                if (run.Stop.IsCancellationRequested) run.Error = run.Error ?? Obstacle(run); // a lost device stops everything that uses it
            }
            foreach (var id in run.Uses) if (Device(id) is var (engine, _, _)) engine.StopIf(Source + run.Id);
            lock (_gate) { _runs.Remove(run.Id); if (run.Error != null) _errors[run.Id] = run.Error; }
            Raise();
        }

        /// <summary>A program ends when one of its devices is gone: it would wait, or go on, blindly.</summary>
        async Task Watch(Run run, CancellationTokenSource inner)
        {
            while (!inner.IsCancellationRequested)
            {
                if (Obstacle(run) is string why) { run.Error = why; inner.Cancel(); return; }
                try { await Task.Delay(WatchMs, inner.Token); } catch (OperationCanceledException) { }
            }
        }

        // ---- the blocks ----

        static double Num(Dictionary<string, object> d, string key, double missing = 0)
        {
            if (!d.TryGetValue(key, out var v) || v == null) return missing;
            try { double n = Convert.ToDouble(v, CultureInfo.InvariantCulture); return double.IsNaN(n) || double.IsInfinity(n) ? missing : n; }
            catch (Exception e) when (e is FormatException || e is InvalidCastException || e is OverflowException) { return missing; }
        }
        static TimeSpan Seconds(double s) => TimeSpan.FromSeconds(Math.Max(0, Math.Min(86400, s)));

        async Task Blocks(Run run, IEnumerable<Dictionary<string, object>> blocks, int calls, CancellationToken stop)
        {
            foreach (var b in blocks)
            {
                stop.ThrowIfCancellationRequested();
                string key = b.Str("k") ?? "";
                run.Active.AddOrUpdate(key, 1, (_, n) => n + 1);
                try { await Block(run, b, key, calls, stop); }
                finally { if (run.Active.AddOrUpdate(key, 0, (_, n) => n - 1) <= 0) run.Active.TryRemove(key, out _); }
            }
        }

        async Task Block(Run run, Dictionary<string, object> b, string key, int calls, CancellationToken stop)
        {
            var body = List(b, "body");
            switch (b.Str("t"))
            {
                case "level": Level(run, b.Str("d"), (int)Math.Round(Num(b, "v"))); break;
                case "part": Part(run, b.Str("d"), b.Str("f"), (int)Math.Round(Num(b, "v"))); break;
                case "follow":
                    if (!(Read(b.Str("sd"), b.Str("s")) is double seen)) break;
                    double lo = Num(b, "lo"), hi = Num(b, "hi"), at = hi == lo ? 0 : Math.Max(0, Math.Min(1, (seen - lo) / (hi - lo)));
                    Level(run, b.Str("d"), (int)Math.Round(Num(b, "a") + (Num(b, "b") - Num(b, "a")) * at));
                    break;
                case "mode":
                    int mode = (int)Num(b, "v");
                    if (mode >= 1 && mode <= Protocol.ModeCount) { Allow(run.Guest?.AllowModes); Allowed(run, Target(b.Str("d"))).engine.SetMode(mode, Source + run.Id); }
                    break;
                case "pattern":
                    if (!(_patterns.Find(b.Str("v") ?? "") is Pattern pattern)) throw new Trouble(T("パターン「{name}」が見つかりません", "name", b.Str("v")));
                    if (pattern.HasModes) Allow(run.Guest?.AllowModes);
                    Allowed(run, Target(b.Str("d"))).engine.Play(pattern, Source + run.Id, Cap(run));
                    break;
                case "stop":
                    if (b.Str("d") == "all") foreach (var id in run.Uses) Device(id)?.engine.Halt(); else Target(b.Str("d")).engine.Halt();
                    break;
                case "wait":
                    double from = Num(b, "v"), to = Num(b, "w", from), share; lock (_random) share = _random.NextDouble();
                    await Task.Delay(Seconds(to > from ? from + (to - from) * share : from), stop);
                    break;
                case "until":
                    double most = Num(b, "most"); var clock = Stopwatch.StartNew(); var test = Condition(run, b, key, true);
                    while (!test() && (most <= 0 || clock.Elapsed.TotalSeconds < most)) await Task.Delay(LookMs, stop);
                    break;
                case "repeat": for (int i = (int)Math.Min(1000000, Num(b, "v")); i > 0; i--) await Lap(run, body, calls, stop); break;
                case "forever": while (true) await Lap(run, body, calls, stop);
                case "loop": await Loop(run, b, key, body, calls, stop); break;
                case "if": await Blocks(run, Condition(run, b, key, false)() ? body : List(b, "other"), calls, stop); break;
                case "both": await Both(run, calls, stop, body, List(b, "other")); break;
                case "set": run.Vars[b.Str("n") ?? ""] = Num(b, "v"); break;
                case "add": run.Vars.AddOrUpdate(b.Str("n") ?? "", Num(b, "v"), (_, x) => x + Num(b, "v")); break;
                case "run":
                    if (!(Find(b.Str("p") ?? "") is Dictionary<string, object> other)) throw new Trouble(T("呼び出すプログラムが見つかりません"));
                    if (calls >= 8) throw new Trouble(T("プログラムの呼び出しが深すぎます"));
                    await Blocks(run, List(other, "blocks"), calls + 1, stop);
                    break;
                case "end": run.Stop.Cancel(); break;
            }
        }

        /// <summary>Once through a loop. An empty or instant one must not spin.</summary>
        async Task Lap(Run run, IEnumerable<Dictionary<string, object>> body, int calls, CancellationToken stop)
        {
            var clock = Stopwatch.StartNew();
            await Blocks(run, body, calls, stop);
            if (clock.ElapsedMilliseconds < LookMs) await Task.Delay(LookMs, stop);
        }

        /// <summary>Repeats until the condition holds, and then leaves at once, even in the middle of a wait.</summary>
        async Task Loop(Run run, Dictionary<string, object> b, string key, IEnumerable<Dictionary<string, object>> body, int calls, CancellationToken stop)
        {
            var test = Condition(run, b, key, true);
            if (test()) return;
            using (var inside = CancellationTokenSource.CreateLinkedTokenSource(stop))
            {
                async Task Laps() { while (true) await Lap(run, body, calls, inside.Token); }
                var laps = Laps();
                try { while (!laps.IsCompleted && !test()) await Task.Delay(LookMs, stop); }
                finally
                {
                    inside.Cancel();
                    try { await laps; } catch (OperationCanceledException) { }
                }
            }
        }

        async Task Both(Run run, int calls, CancellationToken stop, params IEnumerable<Dictionary<string, object>>[] branches)
        {
            using (var inside = CancellationTokenSource.CreateLinkedTokenSource(stop))
            {
                async Task Branch(IEnumerable<Dictionary<string, object>> blocks)
                {
                    try { await Blocks(run, blocks, calls, inside.Token); }
                    catch { inside.Cancel(); throw; } // trouble in one ends the other
                }
                var all = branches.Select(Branch).ToArray();
                try { await Task.WhenAll(all); }
                catch (Exception) when (all.Any(t => t.IsFaulted)) { throw all.First(t => t.IsFaulted).Exception.InnerException; }
            }
        }

        (Engine engine, ToyHub hub, string name) Target(string id) => Device(id ?? "") ?? throw new Trouble(T("使う機器の一部が、追加されていません。ブロックの機器を選び直してください"));

        static int Cap(Run run) => run.Guest?.Cap ?? Protocol.MaxLevel;
        static void Allow(bool? allowed) { if (allowed == false) throw new Trouble(T("この自動化は、共有で許可されていない動きを使います")); }
        static (Engine engine, ToyHub hub, string name) Allowed(Run run, (Engine engine, ToyHub hub, string name) d) { Allow(!run.Guest?.Blocked(d.hub)); return d; }

        void Level(Run run, string id, int v)
        {
            var d = Target(id);
            if (v > 0) Allowed(run, d);
            if (v > 0 && d.hub.Model is ToyModel m && m.Funcs.Any(f => f.Electric && f.Main) && !d.hub.Electric)
                throw new Trouble(T("「{name}」の電気刺激が解放されていません", "name", d.name));
            d.engine.SetLevel(Math.Max(0, Math.Min(Protocol.MaxLevel, v)), Source + run.Id, Cap(run));
        }

        void Part(Run run, string id, string function, int v)
        {
            var d = Target(id);
            var f = d.hub.Model?.Find(function ?? "");
            if (f == null || f.Id == "off") throw new Trouble(T("「{name}」には、選んだ機能がありません", "name", d.name));
            Allow(run.Guest?.MayUse(d.hub, f));
            if (!d.hub.Set(f.Id, v, Source + run.Id, Cap(run))) throw new Trouble(T("「{name}」の「{part}」は、まだ許可されていません。「玩具」タブで確認してください", "name", d.name).Replace("{part}", T(f.Label)));
        }

        double? Read(string device, string sense) => device == VrchatLink.DeviceId ? Vrchat?.Read(sense) : Device(device ?? "")?.hub.Model?.Senses.FirstOrDefault(s => s.Id == sense)?.Value;

        /// <param name="fresh">A change counts from now on; otherwise from the last time this block was asked.</param>
        Func<bool> Condition(Run run, Dictionary<string, object> b, string key, bool fresh)
        {
            var c = b.TryGetValue("if", out var x) ? x as Dictionary<string, object> : null;
            if (c == null) return () => false;
            string op = c.Str("op"); double v = Num(c, "v");
            bool Compare(double? n) => n is double d && (op == "lt" ? d < v : op == "eq" ? Math.Abs(d - v) < 1e-9 : op == "on" ? d != 0 : op == "off" ? d == 0 : d > v);
            switch (c.Str("c"))
            {
                case "sense":
                    string device = c.Str("d"), sense = c.Str("s");
                    if (op != "chg") return () => Compare(Read(device, sense));
                    if (fresh) run.Before.TryRemove(key, out _);
                    return () =>
                    {
                        if (!(Read(device, sense) is double now)) return false;
                        double was = run.Before.GetOrAdd(key, now);
                        bool moved = Math.Abs(now - was) >= Math.Max(v, 1e-9);
                        if (moved || !fresh) run.Before[key] = now;
                        return moved;
                    };
                case "var": return () => Compare(run.Vars.TryGetValue(c.Str("n") ?? "", out double n) ? n : 0);
                case "elapsed": return () => run.Clock.Elapsed.TotalSeconds >= v;
                case "time": return () => DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture) == c.Str("at");
                case "chance": return () => { lock (_random) return _random.NextDouble() * 100 < v; };
                default: return () => false;
            }
        }

        // ---- for the screen ----

        public object State
        {
            get { lock (_gate) return new { running = _runs.Keys.ToArray(), errors = _errors.ToDictionary(e => e.Key, e => e.Value) }; }
        }

        /// <summary>What changes many times a second: sensor values and the blocks that are at work.</summary>
        public object Live
        {
            get
            {
                string[] at; lock (_gate) at = _runs.Values.SelectMany(r => r.Active.Keys).Distinct().OrderBy(k => k, StringComparer.Ordinal).ToArray();
                var senses = new Dictionary<string, object>();
                void Add(string id, ToyModel m) { if (m != null && m.Senses.Length > 0) senses[id] = m.Senses.Where(s => s.Value != null).ToDictionary(s => s.Id, s => Math.Round(s.Value.Value, 2)); }
                Add("main", _main.Model);
                foreach (var u in _rack.Units) Add(u.Id, u.Hub.Model);
                if (Vrchat?.Enabled == true) senses[VrchatLink.DeviceId] = Vrchat.Values();
                return new { type = "live", at, senses };
            }
        }

        public void Dispose()
        {
            Task[] left;
            lock (_gate) { _disposed = true; left = _runs.Values.Select(r => r.Task).Where(t => t != null).ToArray(); }
            StopAll();
            try { Task.WaitAll(left, 2000); } catch (AggregateException) { }
            _engine.Stopped -= MainStopped; _rack.Stopped -= StopUsing;
        }
    }
}
