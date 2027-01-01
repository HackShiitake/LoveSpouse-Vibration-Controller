using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using static LoveSpouse.Lang;

namespace LoveSpouse
{
    /// <summary>
    /// Lets the SPS zones of a VRChat avatar drive the devices. VRChat sends changes of avatar parameters over OSC,
    /// to this PC only. It finds us through OSCQuery, so other OSC apps keep working; port 9001 is the plain alternative.
    /// </summary>
    public sealed class VrchatLink : IDisposable
    {
        public const string Source = "vrchat", DeviceId = "vrchat";
        const int TickMs = 50, LookMs = 2500, SilentMs = 15000, PlainPort = 9001;
        /// <summary>Full strokes per second that count as the strongest movement.</summary>
        const double Fast = 2.5; const double Fade = 0.3;

        public sealed class Rule { public string Zone = "", React = "depth"; public int Low = 1, High = 10; }

        readonly object _gate = new object();
        readonly Engine _engine; readonly ToyHub _main; readonly Rack _rack; readonly string _file, _logs; readonly bool _announce;
        readonly Dictionary<string, SpsZone> _zones = new Dictionary<string, SpsZone>();
        readonly Dictionary<string, Rule> _rules = new Dictionary<string, Rule> { ["main"] = new Rule { Zone = "*" } };
        readonly Stopwatch _clock = Stopwatch.StartNew();
        bool _enabled, _plain, _self, _touch = true, _paused, _hapticsOff, _disposed;
        string _error; long _heard = -SilentMs; bool _fetch; int _turn;

        // What the last tick worked out, by zone.
        sealed class Now { public double Depth, Touch, Move, WasDepth, WasTouch; }
        readonly Dictionary<string, Now> _now = new Dictionary<string, Now>();
        readonly Dictionary<string, int> _told = new Dictionary<string, int>();
        readonly Timer _tick; long _last; int _ticking;

        // The connection
        UdpClient _udp; Query _query; IPEndPoint _game; int _http; bool _found;
        string _log; long _read; int _logPort;

        public event Action Changed;

        /// <param name="file">Where the settings are kept; null to forget them.</param>
        /// <param name="logs">VRChat's own folder, whose log names the port it answers on.</param>
        /// <param name="announce">false keeps quiet on the network, for tests.</param>
        public VrchatLink(Engine engine, ToyHub main, Rack rack, string file = null, string logs = null, bool announce = true)
        {
            _engine = engine; _main = main; _rack = rack; _file = file; _announce = announce;
            _logs = logs ?? Path.Combine(Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)) ?? "", "LocalLow", "VRChat", "VRChat");
            Load();
            _tick = new Timer(_ => Tick(), null, TickMs, TickMs);
            if (_enabled) Open();
        }

        // ---- settings ----

        static readonly string[] Reactions = { "depth", "move", "site" };
        static int Level(int v) => Math.Max(0, Math.Min(Protocol.MaxLevel, v));
        static Rule Read(Dictionary<string, object> d) => new Rule { Zone = d.Str("zone") is string z && z.Length <= 120 ? z : "", React = Reactions.Contains(d.Str("react")) ? d.Str("react") : "depth", Low = Level(d.Int("low", 1)), High = Level(d.Int("high", 10)) };

        void Load()
        {
            try
            {
                if (_file == null || !File.Exists(_file)) return;
                var saved = Json.Read(File.ReadAllText(_file));
                _enabled = saved.Bool("enabled"); _plain = saved.Bool("plain"); _self = saved.Bool("self"); _touch = !saved.ContainsKey("touch") || saved.Bool("touch");
                if (saved.TryGetValue("rules", out var r) && r is Dictionary<string, object> rules) foreach (var x in rules) if (x.Value is Dictionary<string, object> d) _rules[x.Key] = Read(d);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Log.Warn(e.Message); }
        }

        object Settings => new { enabled = _enabled, plain = _plain, self = _self, touch = _touch, rules = _rules.ToDictionary(r => r.Key, r => (object)new { zone = r.Value.Zone, react = r.Value.React, low = r.Value.Low, high = r.Value.High }) };

        void Save()
        {
            if (_file == null) return;
            try { Directory.CreateDirectory(Path.GetDirectoryName(_file)); File.WriteAllText(_file, Json.Write(Settings)); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Log.Warn(e.Message); }
        }

        public bool Enabled { get { lock (_gate) return _enabled; } }
        public bool Paused { get { lock (_gate) return _paused; } }

        /// <summary>Changes the switches that are given and leaves the others.</summary>
        public void Set(Dictionary<string, object> v)
        {
            bool open;
            lock (_gate)
            {
                bool was = _enabled, plain = _plain;
                if (v.ContainsKey("enabled")) _enabled = v.Bool("enabled");
                if (v.ContainsKey("plain")) _plain = v.Bool("plain");
                if (v.ContainsKey("self")) _self = v.Bool("self");
                if (v.ContainsKey("touch")) _touch = v.Bool("touch");
                open = was != _enabled || plain != _plain;
                if (was != _enabled) _paused = false;
                Save();
            }
            if (open) { Close(); if (Enabled) Open(); }
            Changed?.Invoke();
        }

        /// <summary>What one device reacts to.</summary>
        public void Set(string device, Dictionary<string, object> rule)
        {
            if (string.IsNullOrEmpty(device) || device.Length > 40) return;
            lock (_gate) { _rules[device] = Read(rule); _told.Remove(device); Save(); }
            Device(device)?.engine.StopIf(Source); // what it did under the old rule
            Changed?.Invoke();
        }

        /// <summary>After a stop nothing may start again by itself, although the contact in the game goes on.</summary>
        public void Pause() { lock (_gate) { if (!_enabled) return; _paused = true; } Release(); Changed?.Invoke(); }
        public void Resume() { lock (_gate) _paused = false; Changed?.Invoke(); }

        // ---- what the avatar says ----

        static double? Number(object v) => v is double d ? d : v is bool b ? (b ? 1 : 0) : v is int i ? i : v is decimal m ? (double)m : v is long l ? l : (double?)null;

        /// <param name="bulk">From the list of everything, which can be out of date: only shapes are believed.</param>
        void Hear(string path, object raw, bool bulk = false)
        {
            if (!bulk) Interlocked.Exchange(ref _heard, _clock.ElapsedMilliseconds);
            if (path == "/avatar/change" && !bulk)
            {
                lock (_gate) { _zones.Clear(); _now.Clear(); _hapticsOff = false; _fetch = true; }
                Changed?.Invoke(); return;
            }
            const string Start = "/avatar/parameters/";
            if (!path.StartsWith(Start) || !(Number(raw) is double value)) return;
            string name = path.Substring(Start.Length); bool news = false;
            lock (_gate)
            {
                if (name == "OGB/HapticsDisabled") { news = _hapticsOff != value > 0; _hapticsOff = value > 0; }
                else if (SpsZone.For(name, out string key) is SpsZone zone)
                {
                    if (_zones.TryGetValue(zone.Id, out var known)) zone = known;
                    else if (_zones.Count < 200) { _zones[zone.Id] = zone; _now[zone.Id] = new Now(); news = true; }
                    if (!bulk || SpsZone.IsShape(key)) zone.Set(key, value);
                }
            }
            if (news) Changed?.Invoke();
        }

        void Forget() { lock (_gate) { _zones.Clear(); _now.Clear(); _hapticsOff = false; } }

        bool Silent => _clock.ElapsedMilliseconds - Interlocked.Read(ref _heard) > SilentMs;

        // ---- what the devices do ----

        static bool Fits(string want, SpsZone z) => want == "*" || want == z.Kind || want == z.Id;

        void Tick()
        {
            if (Interlocked.Exchange(ref _ticking, 1) == 1) return;
            try
            {
                var todo = new List<(string device, Rule rule, double value)>();
                lock (_gate)
                {
                    if (!_enabled || _disposed) return;
                    long at = _clock.ElapsedMilliseconds; double passed = Math.Max(0.001, (at - _last) / 1000.0); _last = at;
                    bool silent = Silent;
                    foreach (var z in _zones.Values)
                    {
                        var n = _now[z.Id];
                        n.Depth = silent ? 0 : Math.Max(z.Depth(false), _self ? z.Depth(true) : 0);
                        n.Touch = silent || !_touch ? 0 : Math.Max(z.Touch(false), _self ? z.Touch(true) : 0);
                        // Distance travelled lately, fading, is a speed.
                        n.Move = silent ? 0 : n.Move * Math.Exp(-passed / Fade) + Math.Abs(n.Depth - n.WasDepth) + Math.Abs(n.Touch - n.WasTouch);
                        n.WasDepth = n.Depth; n.WasTouch = n.Touch;
                    }
                    if (_paused) return;
                    foreach (var r in _rules)
                    {
                        var mine = r.Value.Zone == "" ? new Now[0] : _zones.Values.Where(z => Fits(r.Value.Zone, z)).Select(z => _now[z.Id]).ToArray();
                        double value = mine.Length == 0 ? 0 : mine.Max(n => r.Value.React == "site" ? n.Depth : r.Value.React == "move" ? Speed(n) : Math.Max(n.Depth, n.Touch));
                        todo.Add((r.Key, r.Value, value));
                    }
                }
                foreach (var (device, rule, value) in todo) Drive(device, rule, value);
            }
            finally { Interlocked.Exchange(ref _ticking, 0); }
        }

        static double Speed(Now n) => Math.Min(1, n.Move / Fade / Fast);

        (Engine engine, ToyHub hub)? Device(string id) => id == "main" ? (_engine, _main) : _rack?.Find(id) is Rack.Unit u && u.Found.Brand != Brand.Sensor ? (u.Engine, u.Hub) : ((Engine, ToyHub)?)null;

        void Drive(string device, Rule rule, double value)
        {
            if (!(Device(device) is var (engine, hub))) return;
            int told; lock (_gate) told = _told.TryGetValue(device, out int t) ? t : 0;
            if (rule.React == "site")
            {
                int place = (int)Math.Round(10 * (rule.Low + (rule.High - rule.Low) * value)) + 1; // 0 stands for "nothing said yet"
                if (value <= 0 && told == 0 || told != 0 && Math.Abs(place - told) < 3) return;
                if (told == 0) engine.StopIf(Source);
                if (!Keep(device, place)) return;
                hub?.Set("site", place - 1, Source);
                return;
            }
            int level = value < 0.03 ? 0 : (int)Math.Round(rule.Low + (rule.High - rule.Low) * value);
            if (level == told || !Keep(device, level)) return;
            if (level > 0) engine.SetLevel(level, Source); else engine.StopIf(Source);
            // A stop that came in between has the last word.
            if (level > 0 && Paused) engine.StopIf(Source);
        }

        bool Keep(string device, int what) { lock (_gate) { if (_paused || !_enabled) return false; _told[device] = what; return true; } }

        /// <summary>Lets go of everything this link moves.</summary>
        void Release()
        {
            lock (_gate) _told.Clear();
            _engine.StopIf(Source);
            foreach (var u in _rack?.Units ?? new Rack.Unit[0]) u.Engine.StopIf(Source);
        }

        // ---- as a sensor for programs ----

        /// <summary>In percent: everything together, then the depth of each zone.</summary>
        public double? Read(string sense)
        {
            lock (_gate)
            {
                if (!_enabled) return null;
                switch (sense)
                {
                    case "depth": return _now.Count == 0 ? 0 : Math.Round(100 * _now.Values.Max(n => n.Depth));
                    case "touch": return _now.Count == 0 ? 0 : Math.Round(100 * _now.Values.Max(n => n.Touch));
                    case "move": return _now.Count == 0 ? 0 : Math.Round(100 * _now.Values.Max(Speed));
                    default: return _now.TryGetValue(sense ?? "", out var one) ? Math.Round(100 * Math.Max(one.Depth, one.Touch)) : 0;
                }
            }
        }

        public Dictionary<string, object> Values()
        {
            string[] ids; lock (_gate) ids = new[] { "depth", "touch", "move" }.Concat(_zones.Keys).ToArray();
            return ids.ToDictionary(i => i, i => (object)(Read(i) ?? 0));
        }

        public object[] Senses
        {
            get
            {
                lock (_gate)
                    return new[] { ("depth", "挿入の深さ", ""), ("touch", "触れられている強さ", ""), ("move", "動きの速さ", "") }
                        .Concat(_zones.Values.OrderBy(z => z.Id, StringComparer.Ordinal).Select(z => (z.Id, KindName(z.Kind), z.Name)))
                        .Select(s => (object)new { id = s.Item1, label = s.Item2, tag = s.Item3, unit = "%", button = false, min = 0, max = 100 }).ToArray();
            }
        }
        static string KindName(string kind) => kind == "socket" ? "ソケット" : kind == "plug" ? "プラグ" : "タッチ";

        public object State
        {
            get
            {
                lock (_gate)
                {
                    string phase = !_enabled ? "off" : _error != null ? "error" : !Silent ? "live" : _found ? "found" : "waiting";
                    return new
                    {
                        phase, error = _error, paused = _paused, disabled = _hapticsOff, settings = Settings, senses = Senses,
                        zones = _zones.Values.OrderBy(z => z.Id, StringComparer.Ordinal).Select(z => new { id = z.Id, kind = z.Kind, name = z.Name }).ToArray(),
                    };
                }
            }
        }

        // ---- the connection ----

        /// <summary>Where VRChat should send to, 0 while closed.</summary>
        public int Port { get { lock (_gate) return _udp == null ? 0 : ((IPEndPoint)_udp.Client.LocalEndPoint).Port; } }

        void Open()
        {
            UdpClient udp = null; Query query = null; int turn;
            lock (_gate) { if (_disposed || _udp != null) return; turn = ++_turn; _error = null; }
            try
            {
                if (_plain) udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, PlainPort));
                else
                    for (int tries = 0; query == null; tries++) // the same number for both, as other apps do it
                    {
                        udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
                        try { query = new Query(((IPEndPoint)udp.Client.LocalEndPoint).Port); }
                        catch (HttpListenerException) when (tries < 20) { udp.Close(); }
                    }
                // Windows reports a closed port at the other end as an error of ours.
                udp.Client.IOControl(unchecked((int)0x9800000C), new byte[] { 0 }, null);
            }
            catch (Exception e) when (e is SocketException || e is HttpListenerException)
            {
                udp?.Close(); query?.Dispose();
                lock (_gate) _error = _plain ? T("ポート{port}は、ほかのアプリが使用中です", "port", PlainPort) : e.Message;
                return;
            }
            lock (_gate) { _udp = udp; _query = query; _game = new IPEndPoint(IPAddress.Loopback, 9000); _found = false; _http = 0; _fetch = true; _log = null; }
            Forget(); Interlocked.Exchange(ref _heard, _clock.ElapsedMilliseconds - SilentMs - 1);
            new Thread(() => Listen(udp)) { IsBackground = true, Name = "vrchat" }.Start();
            new Thread(() => Look(udp, turn)) { IsBackground = true, Name = "vrchat look" }.Start();
        }

        void Close()
        {
            UdpClient udp; Query query;
            lock (_gate) { udp = _udp; query = _query; _udp = null; _query = null; _turn++; _error = null; _found = false; }
            udp?.Close(); query?.Dispose();
            Forget(); Release();
        }

        void Listen(UdpClient udp)
        {
            bool live = false;
            while (true)
            {
                var from = new IPEndPoint(IPAddress.Any, 0); byte[] data;
                try { data = udp.Receive(ref from); }
                catch (Exception e) when (e is ObjectDisposedException || e is SocketException) { lock (_gate) if (_udp != udp) return; Thread.Sleep(20); continue; }
                lock (_gate) if (_udp != udp) return;
                live = !Silent;
                foreach (var m in Osc.Parse(data)) Hear(m.Key, m.Value);
                if (!live) Changed?.Invoke();
            }
        }

        /// <summary>Finds VRChat, tells it where we are, and notices when it is gone.</summary>
        void Look(UdpClient udp, int turn)
        {
            int failed = 0, round = 0;
            while (true)
            {
                lock (_gate) if (_turn != turn || _disposed) return;
                bool found = false;
                try { found = Meet(); }
                catch (Exception e) { Log.Info("vrchat: " + e.Message); }
                bool news;
                lock (_gate)
                {
                    if (_turn != turn) return;
                    failed = found ? 0 : failed + 1;
                    news = _found != found && (found || failed >= 2);
                    if (news) { _found = found; if (!found) _fetch = true; }
                }
                // The game is gone: nothing will ever tell us that a contact has ended.
                if (news && !found) { Forget(); Interlocked.Exchange(ref _heard, _clock.ElapsedMilliseconds - SilentMs - 1); }
                if (news) Changed?.Invoke();
                try
                {
                    // The receivers of newer avatars sleep until an app says that it is there.
                    if (found || !Silent) { var hello = Osc.Message("/avatar/parameters/OGB/Enabled", true); udp.Send(hello, hello.Length, _game); }
                    if (_announce && !_plain && round++ % 2 == 0) Mdns.Announce(((IPEndPoint)udp.Client.LocalEndPoint).Port);
                }
                catch (Exception e) when (e is SocketException || e is ObjectDisposedException) { Log.Info("vrchat: " + e.Message); }
                lock (_gate) if (_turn == turn && !_disposed) Monitor.Wait(_gate, failed == 1 && _found ? 300 : LookMs); // look again soon when it has just gone quiet
                if (Silent) Changed?.Invoke();
            }
        }

        /// <returns>whether VRChat answers</returns>
        bool Meet()
        {
            int port = PortFromLog();
            if (port == 0) return false;
            var info = Json.Read(Fetch(port, "?HOST_INFO"));
            if (info.Str("NAME")?.StartsWith("VRChat-Client") != true) return false;
            bool fetch;
            lock (_gate)
            {
                if (_http != port) { _http = port; _fetch = true; }
                if (info.Int("OSC_PORT") is int osc && osc > 0 && osc < 65536) _game = new IPEndPoint(IPAddress.Loopback, osc);
                fetch = _fetch; _fetch = false;
            }
            if (!fetch) return true;
            try { Walk(Json.Read(Fetch(port, ""), 32 << 20), 0); }
            catch { lock (_gate) _fetch = true; throw; }
            return true;
        }

        void Walk(Dictionary<string, object> node, int depth)
        {
            if (depth > 30) return;
            if (node.Str("FULL_PATH") is string path && node.TryGetValue("VALUE", out var v) && v is object[] values && values.Length > 0) Hear(path, values[0], bulk: true);
            if (node.TryGetValue("CONTENTS", out var c) && c is Dictionary<string, object> children) foreach (var child in children.Values) if (child is Dictionary<string, object> n) Walk(n, depth + 1);
        }

        static string Fetch(int port, string query)
        {
            var r = (HttpWebRequest)WebRequest.Create($"http://127.0.0.1:{port}/{query}");
            r.Proxy = null; r.Timeout = r.ReadWriteTimeout = 2000; r.KeepAlive = false;
            using (var a = r.GetResponse()) using (var s = new StreamReader(a.GetResponseStream(), Encoding.UTF8)) return s.ReadToEnd();
        }

        static readonly Regex PortLine = new Regex(@"of type OSCQuery on (\d{2,5})", RegexOptions.Compiled);

        /// <summary>The newest log names the port. Only what was added since the last look is read.</summary>
        int PortFromLog()
        {
            var newest = new DirectoryInfo(_logs); if (!newest.Exists) return 0;
            var file = newest.GetFiles("output_log*.txt").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
            if (file == null) return 0;
            if (_log != file.FullName) { _log = file.FullName; _read = 0; _logPort = 0; }
            using (var s = new FileStream(_log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (s.Length < _read) _read = 0;
                s.Position = _read;
                using (var r = new StreamReader(s, Encoding.UTF8))
                {
                    string line;
                    while ((line = r.ReadLine()) != null) { var m = PortLine.Match(line); if (m.Success && int.TryParse(m.Groups[1].Value, out int p)) _logPort = p; }
                    _read = Math.Max(0, s.Length - 200); // the last line may have been half written
                }
            }
            return _logPort;
        }

        /// <summary>What VRChat asks an app that wants to hear from it.</summary>
        sealed class Query : HttpHost
        {
            readonly int _port;
            public Query(int port) { _port = port; Listen($"http://127.0.0.1:{port}/"); }
            protected override void Handle(HttpListenerContext c)
            {
                if (c.Request.HttpMethod != "GET") { Reply(c, 405, new { error = "use GET" }); return; }
                if (c.Request.Url.Query.StartsWith("?HOST_INFO"))
                {
                    Reply(c, 200, new { NAME = "HapticDeck", OSC_IP = "127.0.0.1", OSC_PORT = _port, OSC_TRANSPORT = "UDP", EXTENSIONS = new { ACCESS = true, VALUE = true } });
                    return;
                }
                if (c.Request.Url.AbsolutePath != "/") { Reply(c, 404, new { error = "not found" }); return; }
                // Naming something below /avatar makes VRChat send all avatar parameters.
                object change = new { FULL_PATH = "/avatar/change", ACCESS = 2, TYPE = "s" };
                object avatar = new { FULL_PATH = "/avatar", ACCESS = 0, CONTENTS = new { change } };
                Reply(c, 200, new { FULL_PATH = "/", ACCESS = 0, CONTENTS = new { avatar } });
            }
        }

        public void Dispose()
        {
            lock (_gate) { _disposed = true; Monitor.PulseAll(_gate); }
            _tick.Dispose();
            Close();
        }
    }

    /// <summary>Says on the local network that an OSCQuery service is here. The address given is this PC itself.</summary>
    public static class Mdns
    {
        public static byte[] Packet(string name, int port)
        {
            var b = new List<byte>();
            void Short(int v) { b.Add((byte)(v >> 8)); b.Add((byte)v); }
            void Name(List<byte> to, string n) { foreach (var part in n.Split('.')) { to.Add((byte)part.Length); to.AddRange(Encoding.ASCII.GetBytes(part)); } to.Add(0); }
            void Record(string n, int type, int cls, params byte[] data) { Name(b, n); Short(type); Short(cls); Short(0); Short(120); Short(data.Length); b.AddRange(data); }
            byte[] Named(string n, params byte[] before) { var d = new List<byte>(before); Name(d, n); return d.ToArray(); }
            string service = "_oscjson._tcp.local", instance = name + "." + service, host = name + ".local";
            Short(0); Short(0x8400); Short(0); Short(1); Short(0); Short(3); // an authoritative answer, and three more records
            Record(service, 12, 1, Named(instance)); // PTR
            Record(instance, 33, 0x8001, Named(host, 0, 0, 0, 0, (byte)(port >> 8), (byte)port)); // SRV
            Record(instance, 16, 0x8001, new byte[] { 9 }.Concat(Encoding.ASCII.GetBytes("txtvers=1")).ToArray()); // TXT
            Record(host, 1, 0x8001, 127, 0, 0, 1); // A
            return b.ToArray();
        }

        /// <param name="from">Addresses of this PC to send from; all networks when left out.</param>
        public static void Announce(int port, params IPAddress[] from)
        {
            var packet = Packet("OSCApp-" + port, port); // everybody on the network can read the name, so it says nothing
            var group = new IPEndPoint(IPAddress.Parse("224.0.0.251"), 5353);
            if (from.Length == 0)
                from = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.SupportsMulticast)
                    .SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(a => a.Address).Where(a => a.AddressFamily == AddressFamily.InterNetwork).ToArray();
            foreach (var a in from)
                try
                {
                    using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                    {
                        s.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                        s.Bind(new IPEndPoint(a, 5353));
                        s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, a.GetAddressBytes());
                        s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 1); // this network only
                        s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastLoopback, true);
                        s.SendTo(packet, group);
                    }
                }
                catch (SocketException e) { Log.Info("mdns: " + e.Message); }
        }
    }
}
