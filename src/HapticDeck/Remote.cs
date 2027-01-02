using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using static HapticDeck.Lang;

namespace HapticDeck
{
    /// <summary>What one share link allows, and who is using it. No networking in here.</summary>
    public sealed class RemoteSession
    {
        public const string Source = "remote";
        static TimeSpan Lost => TimeSpan.FromSeconds(Safety.Get("guestLost"));
        static TimeSpan Release => TimeSpan.FromSeconds(Math.Max(30, Safety.Get("guestLost")));

        readonly object _gate = new object();
        readonly Engine _engine;
        readonly PatternStore _patterns;
        readonly Func<DateTime> _now;
        sealed class Guest { public string Name; public DateTime Seen; }
        readonly Dictionary<string, Guest> _guests = new Dictionary<string, Guest>(); // by client id
        readonly string _password;
        string _player; DateTime? _lockEnds; DateTime _retryAt; int _wrong; bool _paused; volatile int _cap; volatile bool _allowModes;

        /// <summary>The connected toy, if any, and whether guests may use more than its vibration.</summary>
        public ToyHub Toys { get; set; }
        volatile bool _allowParts;
        public bool AllowParts { get => _allowParts; set => _allowParts = value; }
        internal bool MayUse(ToyHub hub, Func f) => f.Vibe || AllowParts && f.Id != "off" && (f.Electric ? hub.Electric && !f.Setting : hub.Extras);

        /// <summary>The devices added for programs, the programs, and where the API goes.</summary>
        public Rack Rack { get; set; }
        public Automation Auto { get; set; }
        public ApiRoutes Routes { get; set; }
        volatile bool _allowAuto, _allowEdit;
        public bool AllowAuto { get => _allowAuto; set => _allowAuto = value; }
        public bool AllowEdit { get => _allowEdit; set => _allowEdit = value; }
        /// <summary>The stop lock was agreed for the main device alone.</summary>
        bool MayAuto => AllowAuto && Auto != null && !Locked;
        public bool MayEdit => AllowEdit && MayAuto;

        /// <summary>A toy without vibration moves something else with the strength slider, which needs the same permission.</summary>
        internal bool Blocked(ToyHub hub) => hub?.Model is ToyModel m && !m.Funcs.Any(f => f.Main && MayUse(hub, f));

        public readonly string Token;
        public readonly DateTime Expires;
        public readonly int MaxGuests;
        public const int MaxName = 20;
        public int Cap => _cap;
        public bool AllowModes => _allowModes;

        public RemoteSession(Engine engine, PatternStore patterns, TimeSpan length, int cap, bool allowModes, Func<DateTime> now = null, string password = null, int maxGuests = 1)
        {
            _engine = engine; _patterns = patterns; _now = now ?? (() => DateTime.UtcNow);
            _cap = Math.Max(1, Math.Min(Protocol.MaxLevel, cap));
            _allowModes = allowModes;
            _password = string.IsNullOrEmpty(password) ? null : password;
            MaxGuests = Math.Max(1, Math.Min(Safety.Get("guests"), maxGuests));
            Expires = _now() + length;
            var bytes = new byte[24];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            Token = Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_');
        }

        public bool Expired => _now() >= Expires;
        public bool Paused { get { lock (_gate) return _paused; } }
        public bool HasPassword => _password != null;
        public int Guests { get { lock (_gate) return _guests.Values.Count(g => _now() - g.Seen < Lost); } }
        public bool Connected => Guests > 0;
        public string[] Names { get { lock (_gate) return _guests.Values.Where(g => _now() - g.Seen < Lost).Select(g => g.Name).ToArray(); } }

        /// <summary>Who gave the command that is playing now, or null when it was not a guest.</summary>
        public string PlayerName
        {
            get
            {
                if (!Engines().Select(e => e.State).Any(s => s.Source == Source && (s.Output.Kind != OutputKind.Off || s.PatternKey != null) || s.PartSources.Contains(Source)) && Auto?.HasGuest(this) != true) return null;
                lock (_gate) return _player != null && _guests.TryGetValue(_player, out var g) ? g.Name : null;
            }
        }
        public bool Locked => LockLeft > 0;
        public int LockLeft { get { lock (_gate) return _lockEnds.HasValue ? (int)Math.Max(0, Math.Ceiling((_lockEnds.Value - _now()).TotalSeconds)) : 0; } }
        public int SecondsLeft => (int)Math.Max(0, (Expires - _now()).TotalSeconds);

        /// <summary>The host stopped everything: the guest stays locked out until resumed.</summary>
        public void Pause() { lock (_gate) { _paused = true; _lockEnds = null; } StopMine(); }

        IEnumerable<Engine> Engines() => new[] { _engine }.Concat(Rack?.Units.Select(u => u.Engine) ?? new Engine[0]);
        /// <summary>Stops what guests started, on every device.</summary>
        void StopMine() { Auto?.StopGuests(this); foreach (var e in Engines()) e.StopIf(Source); }

        /// <summary>A device a guest may drive, or null. Never another one than the one that was asked for.</summary>
        (Engine engine, ToyHub hub)? Device(string id)
        {
            if (string.IsNullOrEmpty(id) || id == "main") return (_engine, Toys);
            return MayAuto && Rack?.Find(id) is Rack.Unit u && u.Found.Brand != Brand.Sensor && u.Hub.Model != null ? (u.Engine, u.Hub) : ((Engine, ToyHub)?)null;
        }
        public void Resume() { lock (_gate) _paused = false; }

        /// <summary>
        /// The host gives up the normal stop for a while. Only the host can start this, someone has to
        /// be connected, and it always ends by itself: on time, when everyone is gone, or by a guest.
        /// </summary>
        public bool Lock(int minutes)
        {
            lock (_gate)
            {
                if (_paused || Expired || !Connected) return false;
                if (_engine.State.Channel != 1) _engine.SetChannel(1); // never lock with a possibly electric function
                Toys?.SetElectric(false);
                Toys?.SetExtras(false); // nor with heat, air or strokes
                Auto?.StopAll(); Rack?.StopAll(); Auto?.Vrchat?.Pause();
                _lockEnds = _now().AddMinutes(Math.Max(1, Math.Min(Safety.Get("lockMax"), minutes)));
                return true;
            }
        }

        /// <summary>Changes the rules of a live link, including for what the guest is playing now.</summary>
        public void Change(int cap, bool allowModes, bool allowParts = false, bool allowAuto = false, bool allowEdit = false)
        {
            lock (_gate)
            {
                _cap = Math.Max(1, Math.Min(Protocol.MaxLevel, cap));
                bool lessParts = _allowParts && !allowParts, less = lessParts || _allowModes && !allowModes || _allowAuto && !allowAuto;
                _allowModes = allowModes; _allowParts = allowParts; _allowAuto = allowAuto; _allowEdit = allowEdit;
                if (less) Auto?.StopGuests(this);
                Auto?.SetCap(this);
                foreach (var e in Engines())
                {
                    if (lessParts || e != _engine && !allowAuto) e.StopIf(Source);
                    e.SetCap(Source, _cap);
                    if (allowModes) continue;
                    var s = e.State;
                    if (s.Output.Kind == OutputKind.Mode || (s.PatternKey != null && _patterns.Find(s.PatternKey)?.HasModes != false))
                        e.StopIf(Source);
                }
            }
        }

        public bool CheckToken(string offered) => Same(offered, Token);

        static bool Same(string offered, string secret)
        {
            if (offered == null || offered.Length != secret.Length) return false;
            int diff = 0;
            for (int i = 0; i < offered.Length; i++) diff |= offered[i] ^ secret[i];
            return diff == 0;
        }

        /// <summary>Makes a typed name safe to show and unique among the people connected.</summary>
        string CleanName(string name)
        {
            // Direction overrides and control characters could make a name look like other text.
            var s = new string((name ?? "").Where(c => !char.IsControl(c) && !(c >= '\u202A' && c <= '\u202E') && !(c >= '\u2066' && c <= '\u2069')).ToArray()).Trim();
            if (s.Length > MaxName) s = s.Substring(0, char.IsHighSurrogate(s[MaxName - 1]) ? MaxName - 1 : MaxName).Trim();
            if (s == "") s = T("ゲスト");
            string unique = s;
            for (int n = 2; _guests.Values.Any(g => g.Name == unique); n++) unique = s + " (" + n + ")";
            return unique;
        }

        /// <summary>Lets a new guest in, or explains why not. Call with the lock held.</summary>
        int Admit(string client, string password, out object reply)
        {
            reply = null;
            if (_password != null)
            {
                // Five wrong guesses close the door for a while, whoever made them.
                if (_now() < _retryAt) { reply = new { error = "wait", seconds = (int)Math.Ceiling((_retryAt - _now()).TotalSeconds) }; return 429; }
                if (string.IsNullOrEmpty(password)) { reply = new { error = "password", wrong = false }; return 403; }
                if (!Same(password, _password))
                {
                    if (++_wrong >= Safety.Get("wrong")) { _wrong = 0; _retryAt = _now().AddSeconds(Safety.Get("wrongWait")); }
                    reply = new { error = "password", wrong = true };
                    return 403;
                }
                _wrong = 0;
            }
            if (_guests.Count >= MaxGuests)
                foreach (var gone in _guests.Where(g => _now() - g.Value.Seen > Release).Select(g => g.Key).ToArray()) _guests.Remove(gone);
            if (_guests.Count >= MaxGuests) { reply = new { error = "full" }; return 409; }
            return 200;
        }

        /// <summary>One request from the guest page. Returns an HTTP status and a JSON body.</summary>
        public int Handle(Dictionary<string, object> q, out object reply)
        {
            string client = q.Str("client");
            reply = null; bool? saved = null;
            if (Expired) { reply = new { error = "expired" }; return 410; }
            if (string.IsNullOrEmpty(client) || client.Length > 64) { reply = new { error = "client" }; return 400; }

            lock (_gate)
            {
                if (!_guests.ContainsKey(client))
                {
                    if (q.Str("a") != "join") { reply = new { error = "join" }; return 409; }
                    int status = Admit(client, q.Str("password"), out reply);
                    if (status != 200) return status;
                    _guests[client] = new Guest { Name = CleanName(q.Str("name")) };
                }
                _guests[client].Seen = _now();
                if (q.Str("a") == "level" || q.Str("a") == "mode" || q.Str("a") == "pattern" || q.Str("a") == "part" || q.Str("a") == "start" && MayAuto) _player = client;
                if (q.Str("a") == "unlock") _lockEnds = null;
                // Acting under the lock means a Pause can never be followed by an older command.
                if (!_paused) saved = Act(q, client);
                else if (q.Str("a") == "stop") StopMine();
            }
            var answer = Describe(client, q.Str("a") == "join" || q.Str("a") == "list", q);
            if (saved != null) answer["saved"] = saved;
            reply = answer;
            return 200;
        }

        /// <returns>whether a program could be saved, or null when that was not the question</returns>
        bool? Act(Dictionary<string, object> q, string client)
        {
            switch (q.Str("a"))
            {
                case "start": if (MayAuto && (MayEdit || Auto.IsButton(q.Str("v")))) Auto.Start(q.Str("v") ?? "", this, client); return null;
                case "end": if (MayAuto) Auto.Stop(q.Str("v") ?? ""); return null;
                case "save": return MayEdit && Auto.Save(q.TryGetValue("v", out var made) ? made as Dictionary<string, object> : null);
                case "delete": if (MayEdit) Auto.Delete(q.Str("v") ?? ""); return null;
                case "route": if (MayEdit) Routes?.Set(q.Str("id"), q.Str("v")); return null;
            }
            if (!(Device(q.Str("d")) is var (engine, hub))) { if (q.Str("a") != "stop") return null; engine = _engine; hub = Toys; }
            if (Blocked(hub) && (q.Str("a") == "level" || q.Str("a") == "mode" || q.Str("a") == "pattern")) return null;
            switch (q.Str("a"))
            {
                case "stop":
                    _engine.Stop(); Auto?.Vrchat?.Pause(); // or the contact in the game would start it again
                    if (MayAuto) { Auto.StopAll(); Rack?.StopAll(); }
                    break;
                case "level": engine.SetLevel(Math.Min(Cap, q.Int("v")), Source, Cap); break;
                case "mode":
                    int mode = q.Int("v");
                    if (AllowModes && mode >= 1 && mode <= Protocol.ModeCount) engine.SetMode(mode, Source);
                    break;
                case "part":
                    if (hub?.Model?.Find(q.Str("id") ?? "") is Func f && MayUse(hub, f)) hub.Set(f.Id, q.Int("v"), Source, Cap);
                    break;
                case "pattern":
                    var p = Usable().FirstOrDefault(x => x.Key == q.Str("v"));
                    if (p != null) engine.Play(p, Source, Cap);
                    break;
            }
            return null;
        }

        string NameOf(string client) { lock (_gate) return _guests.TryGetValue(client, out var g) ? g.Name : null; }

        IEnumerable<Pattern> Usable() => _patterns.All.Where(p => AllowModes || !p.HasModes);

        /// <summary>A device as the program screens want it, with nothing a guest could not use.</summary>
        object Brief(ToyHub hub) => new
        {
            brand = hub?.Model == null ? "lovespouse" : "other", phase = hub == null ? "off" : hub.Phase, name = hub?.Model?.Title, battery = hub?.Battery ?? -1, message = (string)null,
            parts = hub?.Describe(f => MayUse(hub, f)) ?? new object[0], senses = hub?.Senses ?? new object[0],
        };

        /// <summary>Everything about programs. The long part, the programs themselves, only when it is news to this guest.</summary>
        void DescribeAuto(Dictionary<string, object> d, string known)
        {
            bool edit = MayEdit; string rev = Auto.Revision + (edit ? "e" : "");
            d["auto"] = Auto.State; d["live"] = Auto.Live; d["rev"] = rev; d["edit"] = edit;
            d["toy"] = Brief(Toys);
            d["units"] = Rack?.Units.Select(u => new { id = u.Id, name = u.Name, sensor = u.Found.Brand == Brand.Sensor, toy = Brief(u.Hub) }).ToArray() ?? new object[0];
            if (Auto.Vrchat?.Enabled == true) d["vrchat"] = Auto.Vrchat.Senses;
            if (edit) d["api"] = Routes?.State;
            if (known == rev) return;
            d["programs"] = edit ? Auto.Programs : Auto.Programs.Cast<Dictionary<string, object>>().Where(p => p.Bool("button"))
                .Select(p => (object)p.Where(x => x.Key != "blocks").ToDictionary(x => x.Key, x => x.Value)).ToArray();
        }

        Dictionary<string, object> Describe(string client, bool full, Dictionary<string, object> q)
        {
            string id = q.Str("d"); var device = Device(id);
            if (device == null) { id = "main"; device = (_engine, Toys); }
            var (engine, hub) = device.Value;
            var s = engine.State;
            var d = new Dictionary<string, object>
            {
                ["kind"] = s.Output.Kind.ToString().ToLowerInvariant(), ["value"] = s.Output.Value,
                ["source"] = s.Source, ["by"] = PlayerName, ["names"] = Names, ["me"] = NameOf(client), ["pattern"] = s.PatternKey,
                ["paused"] = Paused, ["left"] = SecondsLeft,
                ["cap"] = Math.Min(Cap, s.Limit), ["modes"] = AllowModes,
                ["guests"] = Guests, ["locked"] = LockLeft,
                ["other"] = hub?.Model != null, ["blocked"] = Blocked(hub), ["parts"] = hub?.Describe(f => MayUse(hub, f)) ?? new object[0],
                ["d"] = id ?? "main",
            };
            if (MayAuto) DescribeAuto(d, q.Str("rev"));
            if (full) d["patterns"] = Usable().Select(Describe).ToArray();
            return d;
        }

        public static object Describe(Pattern p) => new
        {
            key = p.Key, name = p.Name, author = p.Author, ms = p.TotalMs, modes = p.HasModes,
            steps = p.Steps.Take(400).Select(s => new object[] { s.Output.Kind == OutputKind.Mode ? -s.Output.Value : s.Output.Value, s.Ms }).ToArray(),
        };

        /// <summary>Called every second: a guest who vanished must not leave the toy running.</summary>
        public void Tick()
        {
            bool stop, unlocked; HashSet<string> here;
            lock (_gate)
            {
                here = new HashSet<string>(_guests.Where(g => _now() - g.Value.Seen < Lost).Select(g => g.Key));
                stop = Expired || (_player != null && _guests.TryGetValue(_player, out var player) ? _now() - player.Seen >= Lost : _player != null);
                unlocked = _lockEnds.HasValue && (_now() >= _lockEnds || Expired || !Connected);
                if (unlocked) _lockEnds = null;
            }
            // The end of a lock is always a full stop, whatever started the current output.
            if (unlocked) _engine.Stop(); else if (stop) foreach (var e in Engines()) e.StopIf(Source);
            Auto?.StopGuests(this, owner => Expired || !here.Contains(owner));
        }
    }

    /// <summary>The only thing the tunnel can reach: a static page and one POST endpoint.</summary>
    public sealed class GuestServer : HttpHost
    {
        static readonly HashSet<string> Files = new HashSet<string> { "app.css", "common.js", "auto.js", "remote.js", "i18n.js", "i18n.json" };
        readonly RemoteSession _session;
        public readonly int Port;

        public GuestServer(RemoteSession session)
        {
            _session = session;
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            Port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            Listen($"http://127.0.0.1:{Port}/");
        }

        protected override void Handle(HttpListenerContext c)
        {
            var h = c.Response.Headers;
            h["Content-Security-Policy"] = "default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; connect-src 'self'; img-src data:; frame-ancestors 'none'; base-uri 'none'";
            h["Referrer-Policy"] = "no-referrer";
            h["X-Robots-Tag"] = "noindex, nofollow";
            string path = c.Request.Url.AbsolutePath;

            if (c.Request.HttpMethod == "POST" && path == "/r")
            {
                string auth = c.Request.Headers["Authorization"] ?? "";
                if (!auth.StartsWith("Bearer ") || !_session.CheckToken(auth.Substring(7))) { Reply(c, 401, new { error = "token" }); return; }
                if (c.Request.ContentLength64 < 0 || c.Request.ContentLength64 > (_session.MayEdit ? 600 << 10 : 2048)) { Reply(c, 413, new { error = "size" }); return; }
                string body;
                using (var r = new StreamReader(c.Request.InputStream, Encoding.UTF8)) body = r.ReadToEnd();
                int status = _session.Handle(Json.Read(body), out var reply);
                Reply(c, status, reply);
                return;
            }
            if (c.Request.HttpMethod == "GET" || c.Request.HttpMethod == "HEAD")
            {
                string file = path == "/" ? "remote.html" : path.Substring(1);
                if (path == "/" || Files.Contains(file)) { Reply(c, 200, Assets.Read("web/" + file), Assets.TypeOf(file)); return; }
            }
            Reply(c, 404, new { error = "not found" });
        }
    }

    /// <summary>Ties a session, its guest server and the tunnel together for the UI.</summary>
    public sealed class RemoteShare : IDisposable
    {
        readonly object _gate = new object();
        readonly Engine _engine; readonly PatternStore _patterns;
        readonly Timer _timer;
        RemoteSession _session; GuestServer _server; Tunnel _tunnel;
        string _phase = "off", _message, _url; int _percent;
        public ToyHub Toys { get; set; }
        public Rack Rack { get; set; }
        public Automation Auto { get; set; }
        public ApiRoutes Routes { get; set; }

        public event Action Changed;

        public RemoteShare(Engine engine, PatternStore patterns)
        {
            _engine = engine; _patterns = patterns;
            _timer = new Timer(_ => Tick(), null, 1000, 1000);
        }

        public void Start(int minutes, int cap, bool modes, string password = null, int maxGuests = 1, bool parts = false, bool auto = false, bool edit = false)
        {
            Close(null);
            Tunnel tunnel;
            lock (_gate)
            {
                _session = new RemoteSession(_engine, _patterns, TimeSpan.FromMinutes(Math.Max(5, Math.Min(Safety.Get("shareMax"), minutes))), cap, modes, null, password, maxGuests) { Toys = Toys, AllowParts = parts, Rack = Rack, Auto = Auto, Routes = Routes, AllowAuto = auto, AllowEdit = edit };
                try { _server = new GuestServer(_session); }
                catch (HttpListenerException e) { _session = null; _phase = "error"; _message = e.Message; Changed?.Invoke(); return; }
                tunnel = _tunnel = new Tunnel();
                _phase = "starting"; _message = T("準備中"); _percent = 0; _url = null;
            }
            Changed?.Invoke();
            int port = _server.Port;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    string origin = tunnel.Open(port, (m, percent) => Set(tunnel, "starting", m, null, percent));
                    tunnel.Exited += () => Fail(tunnel, T("トンネルが切断されました。もう一度リンクを作ってください"));
                    RemoteSession s; lock (_gate) s = _session;
                    // The token sits after '#', so it never reaches Cloudflare or any server log.
                    if (s != null) Set(tunnel, "ready", null, origin + "/#" + s.Token);
                }
                catch (Exception e) { Fail(tunnel, e.Message); }
            });
        }

        void Set(Tunnel t, string phase, string message, string url, int percent = 100)
        {
            lock (_gate) { if (_tunnel != t) return; _phase = phase; _message = message; _url = url; _percent = percent; }
            Changed?.Invoke();
        }

        void Fail(Tunnel t, string message) { lock (_gate) if (_tunnel != t) return; Log.Warn("share: " + message); Close(message); }

        public void Close(string error = null)
        {
            RemoteSession s; GuestServer g; Tunnel t;
            lock (_gate)
            {
                s = _session; g = _server; t = _tunnel;
                _session = null; _server = null; _tunnel = null; _url = null;
                _phase = error == null ? "off" : "error"; _message = error;
            }
            g?.Dispose();
            t?.Dispose();
            s?.Pause(); // also shuts out a request that is still under way
            Changed?.Invoke();
        }

        public void Pause() { RemoteSession s; lock (_gate) s = _session; s?.Pause(); Changed?.Invoke(); }
        public bool Locked { get { RemoteSession s; lock (_gate) s = _session; return s?.Locked ?? false; } }
        public void Lock(int minutes) { RemoteSession s; bool ready; lock (_gate) { s = _session; ready = _phase == "ready"; } if (ready) s?.Lock(minutes); Changed?.Invoke(); }
        public void Change(int cap, bool modes, bool parts, bool auto = false, bool edit = false) { RemoteSession s; lock (_gate) s = _session; s?.Change(cap, modes, parts, auto, edit); Changed?.Invoke(); }
        public void Resume() { RemoteSession s; lock (_gate) s = _session; s?.Resume(); Changed?.Invoke(); }

        void Tick()
        {
            RemoteSession s; lock (_gate) s = _session;
            if (s == null) return;
            s.Tick();
            if (s.Expired) Close(); else Changed?.Invoke();
        }

        public string Url { get { lock (_gate) return _url; } }

        public object State
        {
            get
            {
                lock (_gate) return new
                {
                    phase = _phase, message = _message, percent = _percent, url = _url,
                    connected = _session?.Connected ?? false, paused = _session?.Paused ?? false,
                    left = _session?.SecondsLeft ?? 0, cap = _session?.Cap ?? 0, modes = _session?.AllowModes ?? false, parts = _session?.AllowParts ?? false, auto = _session?.AllowAuto ?? false, edit = _session?.AllowEdit ?? false,
                    names = _session?.Names ?? new string[0], by = _session?.PlayerName, max = _session?.MaxGuests ?? 0, password = _session?.HasPassword ?? false, locked = _session?.LockLeft ?? 0,
                };
            }
        }

        public void Dispose() { _timer.Dispose(); Close(); }
    }
}
