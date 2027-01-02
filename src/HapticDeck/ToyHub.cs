using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using static HapticDeck.Lang;

namespace HapticDeck
{
    /// <summary>
    /// Which toy is in use. Love Spouse toys need no connection and are the default; any other
    /// toy is searched for, connected, and described to the screens by its functions.
    /// </summary>
    public sealed class ToyHub : IDisposable
    {
        const int ReconnectMs = 3000, ScanMs = 30000;

        readonly Engine _engine; readonly SwitchDriver _switch; readonly IRadio _radio; readonly string _file;
        readonly LoveSpouseModel _home;
        readonly object _gate = new object(), _busy = new object(); // _busy: one change of toy at a time
        readonly Dictionary<string, int> _presses = new Dictionary<string, int>();
        readonly Dictionary<ulong, Found> _found = new Dictionary<ulong, Found>();
        Timer _scanEnd;
        string _phase = "off", _message; // off, connecting, ready, lost
        bool _scanning, _extras, _electric, _disposed; int _turn, _unlock;
        Found _toy; ToyDriver _driver; string _type;

        public event Action Changed;

        /// <param name="file">Where functions added by hand are remembered; null to forget them.</param>
        /// <param name="home">Whether Love Spouse toys are in use while nothing is connected.</param>
        public ToyHub(Engine engine, SwitchDriver driver, IRadio radio, string file = null, bool home = true)
        {
            if (home) _home = new LoveSpouseModel();
            _engine = engine; _switch = driver; _radio = radio; _file = file;
            _engine.Changed += WakeDriver;
            Safety.Changed += OnSafety;
        }

        void WakeDriver() { ToyDriver d; lock (_gate) d = _driver; d?.Wake(); }
        /// <summary>What was started under the old rules ends with them.</summary>
        void OnSafety() { foreach (var r in Safety.Rules) if (Safety.HasAutoOff(r.Id)) _engine.DropPart(r.Id); Raise(); }
        void Raise() => Changed?.Invoke();

        /// <summary>Devices that do not belong here: sensors, and what is used for programs.</summary>
        public Func<Found, bool> Refuse;
        public string Phase { get { lock (_gate) return _phase; } }
        public int Battery { get { lock (_gate) return _driver?.Battery ?? -1; } }
        public ulong Address { get { lock (_gate) return _toy?.Address ?? 0; } }
        /// <summary>false while another toy than Love Spouse is being connected or is away.</summary>
        public bool Usable { get { lock (_gate) return _phase == "ready" || _phase == "off"; } }

        public ToyModel Model { get { lock (_gate) return _phase == "ready" ? _driver?.Model : null; } }
        /// <summary>Like <see cref="Model"/>, but while nothing is connected it describes Love Spouse toys.</summary>
        public ToyModel Full { get { lock (_gate) return _phase == "off" ? _home : Model; } }
        /// <summary>The user confirmed that functions other than vibration may be used.</summary>
        public bool Extras { get { lock (_gate) return _extras; } }

        /// <summary>The user read the warning and held the button. Only the app's own window can do that, anew for every connection.</summary>
        public bool Electric { get { lock (_gate) return _electric; } }

        // ---- search ----

        public void Scan()
        {
            lock (_gate)
            {
                if (_disposed) return;
                _found.Clear(); _scanning = true; _message = null;
                _scanEnd?.Dispose();
                _scanEnd = new Timer(_ => StopScan(), null, ScanMs, Timeout.Infinite);
            }
            try { _radio.Scan(OnFound); }
            catch (Exception e) { Log.Warn("scan: " + e.Message); lock (_gate) { _scanning = false; _message = T("Bluetoothで探せません（{error}）", "error", e.Message); } }
            Raise();
        }

        public void StopScan()
        {
            lock (_gate) { if (!_scanning) return; _scanning = false; _scanEnd?.Dispose(); _scanEnd = null; }
            _radio.StopScan();
            Raise();
        }

        void OnFound(Found f)
        {
            if (Refuse?.Invoke(f) == true) return;
            bool news;
            lock (_gate)
            {
                if (!_scanning) return;
                news = !_found.TryGetValue(f.Address, out var old) || old.Name.Length < f.Name.Length || old.Type != f.Type && f.Type != null;
                if (news) _found[f.Address] = f; else old.Rssi = f.Rssi;
            }
            if (news) Raise();
        }

        /// <summary>For starting without a screen: connects to the first toy whose name contains the text.</summary>
        public void ConnectByName(string text, bool extras)
        {
            int turn; lock (_gate) turn = _turn;
            Task.Run(() =>
            {
                while (true)
                {
                    Found hit; bool search;
                    lock (_gate)
                    {
                        if (_disposed || _turn != turn) return; // someone chose a toy by hand
                        hit = _found.Values.FirstOrDefault(f => f.Name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0);
                        search = hit == null && !_scanning;
                    }
                    if (search) Scan();
                    if (hit == null) { Thread.Sleep(500); continue; }
                    if (Connect(hit.Address)) { Console.WriteLine("Connected to " + hit.Name); if (extras) SetExtras(true); return; }
                    lock (_gate) { Log.Warn("toy: " + _message); turn = _turn; _found.Remove(hit.Address); }
                    Thread.Sleep(3000);
                }
            });
        }

        // ---- connection ----

        public void ConnectLater(ulong address) => Task.Run(() => Connect(address));
        public void UseLoveSpouseLater() => Task.Run(() => UseLoveSpouse());

        public bool Connect(ulong address) { Found toy; lock (_gate) if (!_found.TryGetValue(address, out toy)) return false; return Refuse?.Invoke(toy) != true && Connect(toy); }

        public bool Connect(Found toy)
        {
            int turn;
            lock (_gate)
            {
                if (_disposed) return false;
                turn = ++_turn; _message = null;
            }
            StopScan();
            lock (_busy)
            {
                lock (_gate) if (_turn != turn) return false;
                LetGo();
                lock (_gate) { _toy = toy; _phase = "connecting"; _electric = false; _extras = Safety.Get("extras") == 1; }
                _switch.Use(new NoToyDriver());
                Raise();
                try { Open(toy, turn); return true; }
                catch (Exception e)
                {
                    lock (_gate) { if (_turn == turn) { _phase = "off"; _toy = null; _extras = false; _message = Reason(e); } }
                    _switch.Use(null);
                    Raise();
                    return false;
                }
            }
        }

        public void UseLoveSpouse()
        {
            lock (_gate) { _turn++; _message = null; }
            lock (_busy) LetGo();
            Raise();
        }

        /// <summary>Stops the toy in use, whatever brand it is, and hands the output back to Love Spouse.</summary>
        void LetGo()
        {
            ToyDriver old;
            lock (_gate) { old = _driver; _electric = false; _unlock++; } // the last thing said to a stimulator is 0 on every channel
            _engine.Stop();
            if (old?.Closed != true) _engine.WaitIdle(4000); // a Love Spouse stop is on air for over a second
            lock (_gate) { old = _driver; _driver = null; _toy = null; _phase = "off"; _extras = false; }
            _switch.Use(null);
            _engine.ClearParts();
            old?.Dispose();
        }

        void Open(Found toy, int turn)
        {
            var wire = _radio.Open(toy);
            ToyDriver driver;
            try
            {
                string type = toy.Brand == Brand.Lovense ? AskType(wire) ?? toy.Name : toy.Kind;
                var model = Build(toy.Brand, type);
                driver = new ToyDriver(model, wire, () => _engine.Parts, () => Extras, () => Electric);
                lock (_gate) _type = type;
            }
            catch { wire.Dispose(); throw; }
            driver.Changed += () => { Remember(toy, driver); Raise(); };
            if (driver.Model.SerialState != null && Added(SerialKey(toy)).FirstOrDefault() is string number) Serial(driver, number);
            wire.Closed += () => Lost(driver);
            lock (_gate)
            {
                if (_turn != turn || _disposed) { Task.Run(() => driver.Dispose()); return; }
                _driver = driver; _phase = "ready";
            }
            _engine.Stop();
            _switch.Use(driver);
            _engine.Stop(); // a toy always starts, and comes back, at rest
            Raise();
            if (driver.Closed) Lost(driver); // it left before anyone was listening
        }

        static string AskType(IWire wire)
        {
            string answer = null;
            using (var got = new ManualResetEventSlim())
            {
                void On(byte[] data)
                {
                    string s = Encoding.ASCII.GetString(data);
                    if (System.Text.RegularExpressions.Regex.IsMatch(s, @"^\w+:\d+:\w+;?$")) { answer = s; try { got.Set(); } catch (ObjectDisposedException) { } }
                }
                wire.Received += On;
                try
                {
                    for (int i = 0; i < 5 && !got.IsSet; i++) { wire.Write(Encoding.ASCII.GetBytes("DeviceType;")); got.Wait(500); }
                }
                finally { wire.Received -= On; }
            }
            return answer;
        }

        void Lost(ToyDriver driver)
        {
            Found toy; int turn;
            lock (_gate)
            {
                if (_driver != driver || _disposed) return;
                _phase = "lost"; toy = _toy; turn = _turn;
            }
            _engine.Stop(); // nothing may start by itself when the toy comes back
            DropElectric(driver.Model);
            Raise();
            Task.Run(() =>
            {
                for (int waited = 0; waited < Safety.Get("reconnect") * 1000; waited += ReconnectMs)
                {
                    Thread.Sleep(ReconnectMs);
                    lock (_busy)
                    {
                        lock (_gate) if (_turn != turn || _disposed) return;
                        try { Open(toy, turn); driver.Dispose(); return; }
                        catch (Exception e) { Log.Info("reconnect: " + Reason(e)); }
                    }
                }
                lock (_gate) { if (_turn != turn) return; _message = T("玩具に再接続できませんでした。もう一度探してください"); }
                Raise();
            });
        }

        static string Reason(Exception e) { while (e is AggregateException && e.InnerException != null) e = e.InnerException; return e.Message; }

        // ---- electric stimulation ----

        void DropElectric(ToyModel model) { foreach (var f in model.Funcs.Where(f => f.Electric)) _engine.DropPart(f.Id); }

        /// <summary>Both unlocking and locking start from 0. Unlocking waits until whatever was running has really stopped.</summary>
        public void SetElectric(bool on)
        {
            ToyDriver driver; ToyModel model; int mine;
            lock (_gate) { mine = ++_unlock; driver = _phase == "ready" ? _driver : null; model = Full; if (!on || model == null) _electric = false; }
            if (model == null || model.Funcs.All(f => !f.Electric)) return;
            DropElectric(model);
            if (on)
            {
                if (model.Funcs.Any(f => f.Electric && f.Main))
                {
                    _engine.Stop();
                    if (!_engine.WaitIdle(4000)) { Log.Warn("electric stimulation stays locked: still busy"); Raise(); return; }
                }
                lock (_gate)
                {
                    if (_unlock != mine || _driver != driver || Full == null) return; // locked again, or another toy, in the meantime
                    _electric = true;
                }
                Log.Warn("electric stimulation unlocked");
            }
            driver?.Wake();
            Raise();
        }

        static string SerialKey(Found toy) => "serial:" + toy.Address;
        readonly Dictionary<ToyDriver, string> _tried = new Dictionary<ToyDriver, string>();

        bool Serial(ToyDriver driver, string digits)
        {
            if (!(driver.Model.Serial(digits) is byte[] command)) return false;
            lock (_tried) { _tried.Clear(); _tried[driver] = digits.Trim(); }
            driver.SendOnce(command);
            return true;
        }

        /// <summary>The number printed on a device that wants it. A right one is kept for next time.</summary>
        public bool Serial(string digits) { ToyDriver d; lock (_gate) d = _phase == "ready" ? _driver : null; bool ok = d != null && Serial(d, digits); Raise(); return ok; }

        void Remember(Found toy, ToyDriver driver)
        {
            string state = driver.Model.SerialState, number;
            if (state != "ok" && state != "no") return;
            lock (_tried) { if (!_tried.TryGetValue(driver, out number)) return; _tried.Remove(driver); }
            Save(SerialKey(toy), state == "ok" ? new List<string> { number } : new List<string>());
        }

        // ---- functions ----

        public void SetExtras(bool on)
        {
            ToyDriver driver; ToyModel model;
            lock (_gate) { driver = _driver; model = driver?.Model ?? Full; if (model == null) { if (!on) _extras = false; return; } _extras = on; }
            driver?.Wake();
            if (!on) foreach (var f in model.Funcs.Where(f => !f.Vibe && !f.Setting && !f.Electric)) _engine.DropPart(f.Id);
            Raise();
        }

        /// <summary>Sets one function, or presses it when it is a button.</summary>
        /// <returns>false when this toy cannot do it, or it has not been confirmed yet</returns>
        public bool Set(string id, int value, string source, int cap = Protocol.MaxLevel)
        {
            ToyDriver driver; Func f;
            lock (_gate)
            {
                driver = _phase == "ready" ? _driver : null;
                f = Full?.Find(id);
                if (f == null || (f.Electric ? !_electric : !f.Vibe && !_extras)) return false;
                if (f.Electric && f.Setting && source != "local") return false; // how strong it can get is for the person wearing it
            }
            if (f.Action)
            {
                if (id != "off") { driver.SendOnce(driver.Model.ActionCommand(id)); return true; }
                _engine.Stop();
                driver.SendOnce(driver.Model.ActionCommand(id));
                int turn; lock (_gate) turn = _turn;
                // It is meant to go away, so do not try to get it back.
                Task.Delay(600).ContinueWith(_ => { bool same; lock (_gate) same = _turn == turn; if (same) UseLoveSpouse(); });
                return true;
            }
            if (value > 0 && (id == "inflate" || id == "deflate")) _engine.DropPart(id == "inflate" ? "deflate" : "inflate");
            _engine.SetPart(f, Math.Max(0, Math.Min(f.Max, value)), source, cap);
            int press, off = f.AutoOffMs;
            lock (_gate) press = _presses[id] = (_presses.TryGetValue(id, out int n) ? n : 0) + 1;
            if (off > 0 && value > 0)
                Task.Delay(off).ContinueWith(_ => { lock (_gate) if (_presses[id] != press) return; _engine.DropPart(id); }); // only the newest press counts
            return true;
        }

        /// <summary>Adds or removes a function the table does not know about, and remembers it for this model.</summary>
        public void Customise(string id, bool on)
        {
            lock (_busy)
            {
                ToyDriver driver; string type;
                lock (_gate) { driver = _phase == "ready" ? _driver : null; type = _type; }
                if (driver == null) return;
                var ids = Added(driver.Model.Key).Where(x => x != id).ToList();
                if (on && driver.Model.Catalog.Any(f => f.Id == id)) ids.Add(id);
                _engine.Stop();
                _engine.WaitIdle(2500);
                _engine.ClearParts();
                Save(driver.Model.Key, ids);
                driver.Replace(ToyModel.For(driver.Model.Brand, type, ids));
                _engine.Stop();
            }
            Raise();
        }

        readonly Dictionary<string, string[]> _forgetful = new Dictionary<string, string[]>();

        ToyModel Build(Brand brand, string type)
        {
            string key = ToyModel.For(brand, type).Key;
            return ToyModel.For(brand, type, Added(key));
        }

        string[] Added(string key)
        {
            if (_file == null) return _forgetful.TryGetValue(key, out var a) ? a : new string[0];
            lock (Files) try { return File.Exists(_file) && Json.Read(File.ReadAllText(_file)).TryGetValue(key, out var v) && v is object[] list ? list.OfType<string>().ToArray() : new string[0]; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Log.Warn(e.Message); return new string[0]; }
        }

        static readonly object Files = new object(); // several hubs share one file

        void Save(string key, List<string> ids)
        {
            if (_file == null) { _forgetful[key] = ids.ToArray(); return; }
            lock (Files) try
            {
                var all = File.Exists(_file) ? Json.Read(File.ReadAllText(_file)) : new Dictionary<string, object>();
                all[key] = ids.ToArray();
                Directory.CreateDirectory(Path.GetDirectoryName(_file));
                File.WriteAllText(_file, Json.Write(all));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Log.Warn(e.Message); }
        }

        // ---- for the screens ----

        public object[] Describe(Func<Func, bool> allowed)
        {
            var model = Full;
            if (model == null) return new object[0];
            var parts = _engine.Parts;
            return model.Funcs.Where(allowed).Select(f => (object)new
            {
                id = f.Id, label = f.Label, no = f.No, max = f.Max, main = f.Main, vibe = f.Vibe, action = f.Action, setting = f.Setting, electric = f.Electric, auto = f.AutoOffMs,
                value = parts.TryGetValue(f.Id, out int v) ? v : f.Id == "high" ? 100 : f.Initial,
            }).ToArray();
        }

        public object[] Senses => (Model?.Senses ?? new Sense[0]).Select(x => (object)new { id = x.Id, label = x.Label, tag = x.Tag, unit = x.Unit, button = x.Switch, min = x.Min, max = x.Max }).ToArray();

        public object State
        {
            get
            {
                var parts = Describe(f => true);
                lock (_gate)
                {
                    var model = _driver?.Model;
                    return new
                    {
                        brand = (_toy?.Brand ?? Brand.LoveSpouse).ToString().ToLowerInvariant(), phase = _phase, message = _message, scanning = _scanning,
                        name = model?.Title ?? _toy?.Name, known = model?.Known ?? true, battery = _driver?.Battery ?? -1, extras = _extras, electric = _electric, serial = model?.SerialState, parts,
                        found = _found.Values.OrderBy(f => f.Name).Select(f => new { id = f.Address.ToString(), name = Name(f), brand = ToyModel.BrandName(f.Brand) }).ToArray(),
                        senses = Senses,
                        more = model == null ? new object[0] : More(model),
                    };
                }
            }
        }

        public static string Name(Found f) => ToyModel.For(f.Brand, f.Kind) is ToyModel m && m.Known ? m.Title + "  (" + f.Name + ")" : f.Name;

        object[] More(ToyModel model)
        {
            var added = Added(model.Key);
            var standard = ToyModel.For(model.Brand, _type).Funcs;
            return model.Catalog.Where(f => standard.All(s => s.Id != f.Id))
                .Select(f => (object)new { id = f.Id, label = f.Label, on = added.Contains(f.Id), no = f.Channel + 1 }).ToArray();
        }

        public void Dispose()
        {
            lock (_gate) { _disposed = true; _turn++; _scanEnd?.Dispose(); }
            _engine.Changed -= WakeDriver;
            Safety.Changed -= OnSafety;
            _radio.StopScan();
        }
    }
}
