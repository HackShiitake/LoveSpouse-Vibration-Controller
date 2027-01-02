using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Android.Content;
using static HapticDeck.Lang;

namespace HapticDeck
{
    /// <summary>
    /// The same page-to-app message protocol the Windows window uses (MainForm), over the Android WebView
    /// bridge instead of WebView2. Everything it drives — engine, toys, automation, sharing — is shared code.
    /// </summary>
    public sealed class Bridge : IDisposable
    {
        readonly Engine _engine; readonly PatternStore _patterns; readonly RemoteShare _share;
        readonly ToyHub _toys; readonly Rack _rack; readonly Automation _auto; readonly ApiRoutes _routes; readonly VrchatLink _vrchat;
        readonly Context _context;
        readonly Action<string> _send;       // posts one JSON message to the page
        readonly Action _reloadLang, _quit;
        readonly Timer _live; string _lived; bool _wasLocked;
        string _notice; int _pushQueued;

        public Bridge(Engine engine, PatternStore patterns, RemoteShare share, ToyHub toys, Rack rack, Automation auto, ApiRoutes routes, VrchatLink vrchat,
                      Context context, Action<string> send, Action reloadLang, Action quit)
        {
            _engine = engine; _patterns = patterns; _share = share; _toys = toys; _rack = rack; _auto = auto; _routes = routes; _vrchat = vrchat;
            _context = context; _send = send; _reloadLang = reloadLang; _quit = quit;

            _engine.Changed += Push; _share.Changed += Push; _toys.Changed += Push; _rack.Changed += Push;
            _auto.Changed += Push; _routes.Changed += Push; _vrchat.Changed += Push; _auto.Edited += PushPrograms;
            _share.Changed += OnShare; Safety.Changed += Push;
            _live = new Timer(_ => SendLive(), null, 150, 150);
        }

        public string Lang => Code;

        void StopPrograms() { _vrchat.Pause(); _auto.StopAll(); _rack.StopAll(); }
        void StopAll() { if (_share.Locked) return; StopPrograms(); _engine.Stop(); _share.Pause(); }
        void OnShare() { bool locked = _share.Locked; if (locked && !_wasLocked) StopPrograms(); _wasLocked = locked; }
        public void SetNotice(string notice) { if (notice != null) { _notice = notice; Push(); } }

        void SendLive()
        {
            string now = Json.Write(_auto.Live);
            if (now == _lived) return;
            _lived = now; _send(now);
        }
        void SendPrograms() => Send(new { type = "programs", list = _auto.Programs });
        void PushPrograms() => SendPrograms();

        static readonly string[] BeforeConsent = { "ready", "check", "agree", "quit", "lang" };

        /// <summary>Handles one message from the page. Safe to call from the WebView's thread.</summary>
        public void OnMessage(Dictionary<string, object> q)
        {
            string action = q.Str("a");
            if (_share.Locked && action != "ready") return;
            if (!Consent.Given && Array.IndexOf(BeforeConsent, action) < 0) return;
            var engine = _engine; var toys = _toys;
            if (q.Str("d") is string device && device != "main")
            {
                if (!(_rack.Find(device) is Rack.Unit unit)) return;
                engine = unit.Engine; toys = unit.Hub;
            }
            switch (action)
            {
                case "ready": Send(new { type = "patterns", list = _patterns.All.Select(RemoteSession.Describe).ToArray() }); SendPrograms(); _lived = null; Push(); break;
                case "check": Send(new { type = "check", items = new object[0] }); break; // a PC check; not used on a phone
                case "agree": Consent.Give(); Push(); break;
                case "quit": _quit(); break;
                case "stop": StopAll(); break;
                case "level": engine.SetLevel(q.Int("v"), "local"); break;
                case "mode": if (q.Int("v") >= 1 && q.Int("v") <= Protocol.ModeCount) _engine.SetMode(q.Int("v"), "local"); break;
                case "pattern": var p = _patterns.Find(q.Str("v")); if (p != null) _engine.Play(p, "local"); break;
                case "limit": _engine.SetLimit(q.Int("v", 10)); _rack.SetLimit(q.Int("v", 10)); break;
                case "loop": _engine.SetLoop(q.Bool("v")); break;
                case "channel": if (q.Int("v") >= 0 && q.Int("v") <= 2) _engine.SetChannel(q.Int("v")); break;
                case "reload": _patterns.Load(); Send(new { type = "patterns", list = _patterns.All.Select(RemoteSession.Describe).ToArray() }); break;
                case "folder": break; // no separate pattern folder to open on a phone
                case "share": if (q.Bool("agreed")) _share.Start(q.Int("minutes", 30), q.Int("cap", 7), q.Bool("modes"), q.Str("password"), q.Int("guests", 1), q.Bool("parts"), q.Bool("auto"), q.Bool("edit")); break;
                case "lock": if (q.Bool("agreed")) _share.Lock(q.Int("minutes", 5)); break;
                case "rules": _share.Change(q.Int("cap", 1), q.Bool("modes"), q.Bool("parts"), q.Bool("auto"), q.Bool("edit")); break;
                case "slop": OpenUrl("https://youtu.be/dQw4w9WgXcQ"); break;
                case "dev": Safety.SetDeveloper(q.Bool("v")); break;
                case "safety": Safety.Set(q.Str("id"), q.Int("v")); Push(); break;
                case "safetyreset": Safety.Reset(); break;
                case "scan": _toys.Scan(); break;
                case "scanstop": _toys.StopScan(); break;
                case "connect": if (ulong.TryParse(q.Str("v"), out ulong address)) _toys.ConnectLater(address); break;
                case "lovespouse": _toys.UseLoveSpouseLater(); break;
                case "extras": toys.SetExtras(q.Bool("v")); break;
                case "electric": if (q.Bool("v")) Task.Run(() => toys.SetElectric(true)); else toys.SetElectric(false); break;
                case "serial": toys.Serial(q.Str("v")); break;
                case "part": toys.Set(q.Str("id") ?? "", q.Int("v"), "local"); break;
                case "custom": string id = q.Str("id") ?? ""; bool add = q.Bool("v"); Task.Run(() => toys.Customise(id, add)); break;
                case "rackscan": _rack.Scan(); break;
                case "rackscanstop": _rack.StopScan(); break;
                case "rackadd": if (ulong.TryParse(q.Str("v"), out ulong extra)) Task.Run(() => _rack.Add(extra)); break;
                case "rackconnect": string again = q.Str("v"); Task.Run(() => _rack.Connect(again)); break;
                case "rackremove": string gone = q.Str("v"); Task.Run(() => _rack.Remove(gone)); break;
                case "save": bool saved = _auto.Save(q.TryGetValue("v", out var made) ? made as Dictionary<string, object> : null); Send(new { type = "saved", ok = saved }); break;
                case "delete": _auto.Delete(q.Str("v") ?? ""); break;
                case "route": _routes.Set(q.Str("id"), q.Str("v")); break;
                case "start": _auto.Start(q.Str("v") ?? ""); break;
                case "end": _auto.Stop(q.Str("v") ?? ""); break;
                case "vrchat": if (q.TryGetValue("v", out var wish) && wish is Dictionary<string, object> switches && (!switches.Bool("enabled") || q.Bool("agreed"))) Task.Run(() => _vrchat.Set(switches)); break;
                case "vrchatrule": if (q.TryGetValue("v", out var rule) && rule is Dictionary<string, object> r) _vrchat.Set(q.Str("id"), r); break;
                case "vrchatresume": _vrchat.Resume(); break;
                case "unshare": _share.Close(); break;
                case "lang": if (Set(q.Str("v"))) _reloadLang(); break;
                case "resume": _share.Resume(); break;
                case "copy":
                    bool ok = false;
                    try { if (_share.Url is string url) { var cm = (ClipboardManager)_context.GetSystemService(Context.ClipboardService); cm.PrimaryClip = ClipData.NewPlainText("HapticDeck", url); ok = true; } } catch (Exception) { }
                    Send(new { type = "copied", ok });
                    break;
            }
        }

        void OpenUrl(string url)
        {
            try
            {
                var i = new Intent(Intent.ActionView, Android.Net.Uri.Parse(url));
                i.AddFlags(ActivityFlags.NewTask);
                _context.StartActivity(i);
            }
            catch (Exception e) { SetNotice(e.Message); }
        }

        void Push()
        {
            if (Interlocked.Exchange(ref _pushQueued, 1) == 1) return;
            _pushQueued = 0;
            var s = _engine.State;
            Send(new
            {
                type = "state", kind = s.Output.Kind.ToString().ToLowerInvariant(), value = s.Output.Value,
                source = s.Source, pattern = s.PatternKey, limit = s.Limit, channel = s.Channel, loop = s.Loop,
                error = s.Error ?? _notice, share = _share.State, download = Tunnel.NeedsDownload, clear = false, agreed = Consent.Given,
                toy = _toys.State, rack = _rack.State, auto = _auto.State, api = _routes.State, vrchat = _vrchat.State, safety = Safety.State,
            });
        }

        void Send(object message) => _send(Json.Write(message));

        public void Dispose()
        {
            _engine.Changed -= Push; _share.Changed -= Push; _toys.Changed -= Push; _rack.Changed -= Push;
            _auto.Changed -= Push; _routes.Changed -= Push; _vrchat.Changed -= Push; _auto.Edited -= PushPrograms;
            _share.Changed -= OnShare; Safety.Changed -= Push;
            _live.Dispose();
        }
    }
}
