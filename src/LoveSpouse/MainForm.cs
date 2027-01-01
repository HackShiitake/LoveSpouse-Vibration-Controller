using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using static LoveSpouse.Lang;

namespace LoveSpouse
{
    /// <summary>A plain window around the HTML UI in web/. They talk by messages, not HTTP.</summary>
    public sealed class MainForm : Form
    {
        // The name from before the app was called HapticDeck: the page's own settings are stored under it.
        const string Origin = "https://app.lovespouse.invalid/";
        readonly Engine _engine; readonly PatternStore _patterns; readonly RemoteShare _share; readonly ToyHub _toys; readonly Rack _rack; readonly Automation _auto; readonly ApiRoutes _routes; readonly VrchatLink _vrchat;
        readonly System.Windows.Forms.Timer _live = new System.Windows.Forms.Timer { Interval = 150 }; string _lived; bool _wasLocked;
        static readonly Color Painted = Color.FromArgb(0x5F, 0x9A, 0xEA);
        readonly WebView2 _web = new WebView2 { Dock = DockStyle.Fill };
        readonly NotifyIcon _tray = new NotifyIcon();
        bool _clear, _exit;
        string _notice;
        int _pushQueued;

        public MainForm(Engine engine, PatternStore patterns, RemoteShare share, ToyHub toys, Rack rack, Automation auto, ApiRoutes routes, VrchatLink vrchat, string notice)
        {
            _engine = engine; _patterns = patterns; _share = share; _toys = toys; _rack = rack; _auto = auto; _routes = routes; _vrchat = vrchat; _notice = notice;
            Text = "HapticDeck";
            AutoScaleMode = AutoScaleMode.Dpi;
            float scale = DeviceDpi / 96f;
            ClientSize = new Size((int)(1000 * scale), (int)(680 * scale));
            MinimumSize = new Size((int)(420 * scale), (int)(560 * scale));
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (ArgumentException) { }
            Controls.Add(_web);
            BuildTray();
            _engine.Changed += Push;
            _share.Changed += Push;
            _toys.Changed += Push; _rack.Changed += Push; _auto.Changed += Push; _routes.Changed += Push; _vrchat.Changed += Push; _auto.Edited += PushPrograms;
            _share.Changed += OnShare;
            _live.Tick += (s, e) => { if (Visible) SendLive(); };
            _live.Start();
            Safety.Changed += Push;
        }

        // ---- Tray: closing the window only hides it; the toy, the share link and the API keep running. ----

        void BuildTray()
        {
            var open = new ToolStripMenuItem("", null, (s, e) => Reveal());
            var stop = new ToolStripMenuItem("", null, (s, e) => StopAll());
            var exit = new ToolStripMenuItem("", null, (s, e) => Exit());
            open.Font = new Font(open.Font, FontStyle.Bold);
            var menu = new ContextMenuStrip { ShowImageMargin = false };
            menu.Items.AddRange(new ToolStripItem[] { open, stop, new ToolStripSeparator(), exit });
            menu.Opening += (s, e) =>
            {
                open.Text = T("開く"); stop.Text = T("停止"); exit.Text = T("終了");
                stop.Enabled = exit.Enabled = !_share.Locked;
            };
            _tray.ContextMenuStrip = menu;
            _tray.Icon = Icon; _tray.Text = Text; _tray.Visible = true;
            _tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) Reveal(); };
            _tray.BalloonTipClicked += (s, e) => Reveal();
        }

        void StopAll() { if (_share.Locked) return; StopPrograms(); _engine.Stop(); _share.Pause(); }
        void StopPrograms() { _vrchat.Pause(); _auto.StopAll(); _rack.StopAll(); }

        /// <summary>With the stop lock only the guests drive, and only the device the lock was agreed for.</summary>
        void OnShare() { bool locked = _share.Locked; if (locked && !_wasLocked) StopPrograms(); _wasLocked = locked; }

        void SendLive()
        {
            string now = Json.Write(_auto.Live);
            if (now == _lived || _web.CoreWebView2 == null) return;
            _lived = now; _web.CoreWebView2.PostWebMessageAsJson(now);
        }
        void SendPrograms() => Send(new { type = "programs", list = _auto.Programs });

        /// <summary>A guest may have changed them, so this can come from any thread.</summary>
        void PushPrograms() { try { if (IsHandleCreated) BeginInvoke((Action)SendPrograms); } catch (InvalidOperationException) { } }

        public void Reveal()
        {
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
        }

        void Exit() { if (_share.Locked) return; _exit = true; Close(); }

        /// <summary>Says once, ever, where the window went.</summary>
        void ExplainTray()
        {
            string seen = Path.Combine(Assets.DataDir, "tray-explained");
            try { if (File.Exists(seen)) return; File.WriteAllText(seen, ""); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            _tray.ShowBalloonTip(8000, Text, T("閉じても動き続けています。終了するには、このアイコンを右クリックしてください。"), ToolTipIcon.None);
        }

        public void SetNotice(string notice) { if (notice != null) { _notice = notice; Push(); } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Backdrop.SetDarkFrame(Handle);
            _clear = Backdrop.Wanted && Backdrop.Apply(Handle);
            // Black with no alpha is what Windows fills with the blurred desktop.
            BackColor = _clear ? Color.Black : Painted;
            _web.DefaultBackgroundColor = _clear ? Color.Transparent : Painted;
        }

        protected override async void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            try
            {
                var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Assets.DataDir, "WebView2"));
                await _web.EnsureCoreWebView2Async(env);
            }
            catch (Exception x)
            {
                MessageBox.Show(this, T("画面を表示できません。Microsoft Edge WebView2 ランタイムを入れてください。") + "\n\n" + x.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                Exit();
                return;
            }
            var core = _web.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.AddWebResourceRequestedFilter(Origin + "*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += (s, a) =>
            {
                string name = new Uri(a.Request.Uri).AbsolutePath.TrimStart('/');
                if (name == "") name = "index.html";
                var body = Assets.Read("web/" + name);
                a.Response = body == null
                    ? env404(core)
                    : core.Environment.CreateWebResourceResponse(new MemoryStream(body), 200, "OK", "Content-Type: " + Assets.TypeOf(name));
            };
            core.NavigationStarting += (s, a) => { if (!a.Uri.StartsWith(Origin)) a.Cancel = true; };
            core.NewWindowRequested += (s, a) => a.Handled = true;
            core.WebMessageReceived += (s, a) => OnMessage(Json.Read(a.WebMessageAsJson));
            core.ProcessFailed += (s, a) => { StopPrograms(); _engine.Stop(); _share.Pause(); if (a.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited) core.Reload(); };
            core.Navigate(Origin + "?lang=" + Code);

            CoreWebView2WebResourceResponse env404(CoreWebView2 c) => c.Environment.CreateWebResourceResponse(null, 404, "Not Found", "");
        }

        static readonly string[] BeforeConsent = { "ready", "check", "agree", "quit", "lang" };

        /// <summary>The trial transmission is a stop command, and is skipped while the toy is in use.</summary>
        async void CheckPc()
        {
            Action send = null;
            if (_engine.Transmits)
                if (_engine.State.Output.Kind != OutputKind.Off) { string error = _engine.State.Error; send = () => { if (error != null) throw new InvalidOperationException(error); }; }
                else send = () => { using (var driver = new BluetoothDriver()) driver.Show(Protocol.LevelCode(0)); };
            var result = await SystemCheck.Run(send);
            Send(new { type = "check", items = result.Judge() });
        }

        void OnMessage(Dictionary<string, object> q)
        {
            string action = q.Str("a");
            // While locked the host has agreed to stop only with the toy's own power button.
            if (_share.Locked && action != "ready") return;
            if (!Consent.Given && Array.IndexOf(BeforeConsent, action) < 0) return;
            // Without a name it is the device of the toy tab, as it always was.
            var engine = _engine; var toys = _toys;
            if (q.Str("d") is string device && device != "main")
            {
                if (!(_rack.Find(device) is Rack.Unit unit)) return;
                engine = unit.Engine; toys = unit.Hub;
            }
            switch (action)
            {
                case "ready": Send(new { type = "patterns", list = _patterns.All.Select(RemoteSession.Describe).ToArray() }); SendPrograms(); _lived = null; Push(); break;
                case "check": CheckPc(); break;
                case "agree": Consent.Give(); Push(); break;
                case "quit": Exit(); break;
                case "stop": StopAll(); break;
                case "level": engine.SetLevel(q.Int("v"), "local"); break;
                case "mode": if (q.Int("v") >= 1 && q.Int("v") <= Protocol.ModeCount) _engine.SetMode(q.Int("v"), "local"); break;
                case "pattern": var p = _patterns.Find(q.Str("v")); if (p != null) _engine.Play(p, "local"); break;
                case "limit": _engine.SetLimit(q.Int("v", 10)); _rack.SetLimit(q.Int("v", 10)); break;
                case "loop": _engine.SetLoop(q.Bool("v")); break;
                case "channel": if (q.Int("v") >= 0 && q.Int("v") <= 2) _engine.SetChannel(q.Int("v")); break;
                case "reload": _patterns.Load(); Send(new { type = "patterns", list = _patterns.All.Select(RemoteSession.Describe).ToArray() }); break;
                case "folder":
                    try { Directory.CreateDirectory(_patterns.Folder); Process.Start("explorer.exe", "\"" + _patterns.Folder + "\""); }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is System.ComponentModel.Win32Exception) { SetNotice(e.Message); }
                    break;
                case "share": if (q.Bool("agreed")) _share.Start(q.Int("minutes", 30), q.Int("cap", 7), q.Bool("modes"), q.Str("password"), q.Int("guests", 1), q.Bool("parts"), q.Bool("auto"), q.Bool("edit")); break;
                case "lock": if (q.Bool("agreed")) _share.Lock(q.Int("minutes", 5)); break;
                case "rules": _share.Change(q.Int("cap", 1), q.Bool("modes"), q.Bool("parts"), q.Bool("auto"), q.Bool("edit")); break;
                case "slop":
                    try { Process.Start("https://youtu.be/dQw4w9WgXcQ"); } // in the default browser
                    catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is FileNotFoundException) { SetNotice(e.Message); }
                    break;
                case "dev": Safety.SetDeveloper(q.Bool("v")); break;
                case "safety": Safety.Set(q.Str("id"), q.Int("v")); Push(); break;
                case "safetyreset": Safety.Reset(); break;
                case "scan": _toys.Scan(); break;
                case "scanstop": _toys.StopScan(); break;
                case "connect": if (ulong.TryParse(q.Str("v"), out ulong address)) _toys.ConnectLater(address); break;
                case "lovespouse": _toys.UseLoveSpouseLater(); break;
                case "extras": toys.SetExtras(q.Bool("v")); break;
                case "electric": if (q.Bool("v")) System.Threading.Tasks.Task.Run(() => toys.SetElectric(true)); else toys.SetElectric(false); break;
                case "serial": toys.Serial(q.Str("v")); break;
                case "part": toys.Set(q.Str("id") ?? "", q.Int("v"), "local"); break;
                case "custom": string id = q.Str("id") ?? ""; bool add = q.Bool("v"); System.Threading.Tasks.Task.Run(() => toys.Customise(id, add)); break;
                case "rackscan": _rack.Scan(); break;
                case "rackscanstop": _rack.StopScan(); break;
                case "rackadd": if (ulong.TryParse(q.Str("v"), out ulong extra)) System.Threading.Tasks.Task.Run(() => _rack.Add(extra)); break;
                case "rackconnect": string again = q.Str("v"); System.Threading.Tasks.Task.Run(() => _rack.Connect(again)); break;
                case "rackremove": string gone = q.Str("v"); System.Threading.Tasks.Task.Run(() => _rack.Remove(gone)); break;
                case "save": bool saved = _auto.Save(q.TryGetValue("v", out var made) ? made as Dictionary<string, object> : null); Send(new { type = "saved", ok = saved }); break;
                case "delete": _auto.Delete(q.Str("v") ?? ""); break;
                case "route": _routes.Set(q.Str("id"), q.Str("v")); break;
                case "start": _auto.Start(q.Str("v") ?? ""); break;
                case "end": _auto.Stop(q.Str("v") ?? ""); break;
                case "vrchat": if (q.TryGetValue("v", out var wish) && wish is Dictionary<string, object> switches && (!switches.Bool("enabled") || q.Bool("agreed"))) System.Threading.Tasks.Task.Run(() => _vrchat.Set(switches)); break;
                case "vrchatrule": if (q.TryGetValue("v", out var rule) && rule is Dictionary<string, object> r) _vrchat.Set(q.Str("id"), r); break;
                case "vrchatresume": _vrchat.Resume(); break;
                case "unshare": _share.Close(); break;
                case "lang": if (Set(q.Str("v"))) _web.CoreWebView2.Navigate(Origin + "?lang=" + Code); break;
                case "resume": _share.Resume(); break;
                case "copy":
                    bool ok = false;
                    try { if (_share.Url is string url) { Clipboard.SetDataObject(url, true, 5, 60); ok = true; } } catch (ExternalException) { }
                    Send(new { type = "copied", ok });
                    break;
            }
        }

        /// <summary>Safe from any thread; bursts of changes collapse into one update.</summary>
        void Push()
        {
            if (Interlocked.Exchange(ref _pushQueued, 1) == 1) return;
            try
            {
                if (!IsHandleCreated) { _pushQueued = 0; return; }
                BeginInvoke((Action)(() =>
                {
                    _pushQueued = 0;
                    var s = _engine.State;
                    _tray.Text = Text + "\n" + (s.Output.Kind == OutputKind.Off ? T("停止中") : T(s.Output.Kind == OutputKind.Mode ? "リズム {n}" : "強さ {n}", "n", s.Output.Value));
                    Send(new
                    {
                        type = "state", kind = s.Output.Kind.ToString().ToLowerInvariant(), value = s.Output.Value,
                        source = s.Source, pattern = s.PatternKey, limit = s.Limit, channel = s.Channel, loop = s.Loop,
                        error = s.Error ?? _notice, share = _share.State, download = Tunnel.NeedsDownload, clear = _clear, agreed = Consent.Given, toy = _toys.State, rack = _rack.State, auto = _auto.State, api = _routes.State, vrchat = _vrchat.State, safety = Safety.State,
                    });
                }));
            }
            catch (InvalidOperationException) { _pushQueued = 0; }
        }

        void Send(object message) { if (!IsDisposed) _web.CoreWebView2?.PostWebMessageAsJson(Json.Write(message)); }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Windows shutting down still closes for real.
            if (e.CloseReason == CloseReason.UserClosing && !_exit && Consent.Given) { e.Cancel = true; Hide(); ExplainTray(); }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _engine.Changed -= Push;
            _share.Changed -= Push;
            _toys.Changed -= Push; _rack.Changed -= Push; _auto.Changed -= Push; _routes.Changed -= Push; _vrchat.Changed -= Push; _auto.Edited -= PushPrograms;
            _share.Changed -= OnShare; _live.Dispose();
            Safety.Changed -= Push;
            _tray.Dispose(); // or the icon lingers until the mouse passes over it
            base.OnFormClosed(e);
        }

        protected override void WndProc(ref Message m)
        {
            const int NcActivate = 0x86, SettingChange = 0x1A;
            // Keep the glass when another window is in front; Windows would turn it opaque.
            if (m.Msg == NcActivate && _clear) m.WParam = (IntPtr)1;
            base.WndProc(ref m);
            if (m.Msg == SettingChange && IsHandleCreated) Backdrop.SetDarkFrame(Handle);
        }
    }
}
