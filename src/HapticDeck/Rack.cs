using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using static HapticDeck.Lang;

namespace HapticDeck
{
    /// <summary>
    /// More devices next to the one of the toy tab, for programs. Each has its own engine and hub, so
    /// confirmations, unlocking, limits and reconnecting are the same as for the first one.
    /// </summary>
    public sealed class Rack : IDisposable
    {
        public const int Most = 10;
        const int ScanMs = 30000;

        public sealed class Unit
        {
            public string Id; public Found Found; public Engine Engine; public ToyHub Hub;
            public string Name => Hub.Model?.Title ?? (ToyModel.For(Found.Brand, Found.Kind) is ToyModel m && m.Known ? m.Title : Found.Name);
        }

        readonly object _gate = new object();
        readonly IRadio _radio; readonly ToyHub _main; readonly string _file, _toysFile;
        readonly List<Unit> _units = new List<Unit>();
        readonly Dictionary<ulong, Found> _found = new Dictionary<ulong, Found>();
        bool _scanning, _disposed; string _message; Timer _scanEnd; int _limit = Protocol.MaxLevel;

        public event Action Changed;
        /// <summary>Everything a unit does was stopped from outside a program.</summary>
        public event Action<string> Stopped;

        /// <param name="file">Where the list of devices is kept; null to forget it.</param>
        /// <param name="toysFile">What the toy tab remembers about models and serial numbers.</param>
        public Rack(ToyHub main, IRadio radio, string file = null, string toysFile = null)
        {
            _main = main; _radio = radio; _file = file; _toysFile = toysFile;
            main.Refuse = f => f.Brand == Brand.Sensor || Find(f.Address.ToString()) != null;
            foreach (var f in Saved()) Make(f);
        }

        void Raise() => Changed?.Invoke();
        public Unit Find(string id) { lock (_gate) return _units.FirstOrDefault(u => u.Id == id); }
        public Unit[] Units { get { lock (_gate) return _units.ToArray(); } }

        // ---- search ----

        public void Scan()
        {
            lock (_gate)
            {
                if (_disposed) return;
                _found.Clear(); _scanning = true; _message = null; _scanEnd?.Dispose();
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
            bool news;
            lock (_gate)
            {
                if (!_scanning) return;
                news = !_found.TryGetValue(f.Address, out var old) || old.Name.Length < f.Name.Length || old.Type != f.Type && f.Type != null;
                if (news) _found[f.Address] = f;
            }
            if (news) Raise();
        }

        // ---- devices ----

        Unit Make(Found f)
        {
            var output = new SwitchDriver(new NoToyDriver());
            var engine = new Engine(output);
            var unit = new Unit { Id = f.Address.ToString(), Found = f, Engine = engine, Hub = new ToyHub(engine, output, new Quiet(_radio), _toysFile, home: false) };
            engine.SetLimit(_limit);
            engine.Stopped += () => Stopped?.Invoke(unit.Id);
            engine.Changed += Raise; unit.Hub.Changed += Raise;
            lock (_gate) _units.Add(unit);
            return unit;
        }

        /// <summary>A unit leaves the search, which all of them share, alone.</summary>
        sealed class Quiet : IRadio
        {
            readonly IRadio _r; public Quiet(IRadio r) { _r = r; }
            public void Scan(Action<Found> found) { }
            public void StopScan() { }
            public IWire Open(Found toy) => _r.Open(toy);
        }

        /// <summary>Takes a device from the search results and connects it. Blocks.</summary>
        public bool Add(ulong address)
        {
            Found f; Unit unit;
            lock (_gate)
            {
                if (_disposed || !_found.TryGetValue(address, out f)) return false;
                unit = _units.FirstOrDefault(u => u.Found.Address == address);
                if (unit == null && _units.Count >= Most) { _message = T("追加できる機器は{n}台までです", "n", Most); f = null; }
                else if (_main.Address == address) { _message = T("「玩具」タブで接続中です。プログラムでは「メイン」として使えます"); f = null; }
                else _message = null;
            }
            if (f == null) { Raise(); return false; }
            StopScan();
            if (unit == null) { unit = Make(f); Save(); }
            return unit.Hub.Connect(f);
        }

        public bool Connect(string id) => Find(id) is Unit u && _main.Address != u.Found.Address && u.Hub.Connect(u.Found);

        public void Remove(string id)
        {
            Unit u; lock (_gate) { u = _units.FirstOrDefault(x => x.Id == id); if (u == null) return; _units.Remove(u); }
            Save();
            Stopped?.Invoke(id);
            LetGo(u);
            Raise();
        }

        void LetGo(Unit u)
        {
            u.Engine.Changed -= Raise; u.Hub.Changed -= Raise;
            u.Hub.UseLoveSpouse(); // stops it and hangs up
            u.Hub.Dispose(); u.Engine.Dispose();
        }

        public void StopAll() { foreach (var u in Units) u.Engine.Stop(); }
        public void SetLimit(int limit) { lock (_gate) _limit = limit; foreach (var u in Units) u.Engine.SetLimit(limit); }

        // ---- kept for next time; nothing connects by itself ----

        Found[] Saved()
        {
            if (_file == null || !File.Exists(_file)) return new Found[0];
            try
            {
                var list = new List<Found>();
                foreach (var d in (Json.Read(File.ReadAllText(_file)).TryGetValue("devices", out var v) ? v as object[] ?? new object[0] : new object[0]).OfType<Dictionary<string, object>>())
                    if (ulong.TryParse(d.Str("id"), out ulong address) && Enum.TryParse(d.Str("brand"), out Brand brand) && brand != Brand.LoveSpouse && d.Str("name") is string name
                        && (brand != Brand.Sensor || SensorModel.Knows(name)) && list.All(f => f.Address != address))
                        list.Add(new Found { Address = address, Name = name, Brand = brand, Type = d.Str("type") });
                return list.Take(Most).ToArray();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Log.Warn(e.Message); return new Found[0]; }
        }

        void Save()
        {
            if (_file == null) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_file));
                File.WriteAllText(_file, Json.Write(new { devices = Units.Select(u => new { id = u.Id, name = u.Found.Name, brand = u.Found.Brand.ToString(), type = u.Found.Type }).ToArray() }));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Log.Warn(e.Message); }
        }

        public object State
        {
            get
            {
                var units = Units; Found[] found; bool scanning; string message;
                lock (_gate) { found = _found.Values.Where(f => units.All(u => u.Found.Address != f.Address)).OrderBy(f => f.Name).ToArray(); scanning = _scanning; message = _message; }
                return new
                {
                    scanning, message, found = found.Select(f => new { id = f.Address.ToString(), name = ToyHub.Name(f), brand = ToyModel.BrandName(f.Brand) }).ToArray(),
                    units = units.Select(u => { var s = u.Engine.State; return new { id = u.Id, name = u.Name, sensor = u.Found.Brand == Brand.Sensor, level = s.Output.Kind == OutputKind.Level ? s.Output.Value : 0, mode = s.Output.Kind == OutputKind.Mode ? s.Output.Value : 0, toy = u.Hub.State }; }).ToArray(),
                };
            }
        }

        public void Dispose()
        {
            lock (_gate) { _disposed = true; _scanEnd?.Dispose(); }
            _radio.StopScan();
            Task.WaitAll(Units.Select(u => Task.Run(() => LetGo(u))).ToArray(), 8000);
        }
    }
}
