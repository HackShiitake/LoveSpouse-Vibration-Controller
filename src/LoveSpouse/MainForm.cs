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
        const string Origin = "https://app.lovespouse.invalid/";
        readonly Engine _engine; readonly PatternStore _patterns; readonly RemoteShare _share;
        static readonly Color Painted = Color.FromArgb(0x5F, 0x9A, 0xEA);
        readonly WebView2 _web = new WebView2 { Dock = DockStyle.Fill };
        readonly NotifyIcon _tray = new NotifyIcon();
        bool _clear, _exit;
        string _notice;
        int _pushQueued;

        public MainForm(Engine engine, PatternStore patterns, RemoteShare share, string notice)
        {
            _engine = engine; _patterns = patterns; _share = share; _notice = notice;
            Text = "LoveSpouse Controller";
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

        void StopAll() { if (_share.Locked) return; _engine.Stop(); _share.Pause(); }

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
            core.ProcessFailed += (s, a) => { _engine.Stop(); _share.Pause(); if (a.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited) core.Reload(); };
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
            switch (action)
            {
                case "ready": Send(new { type = "patterns", list = _patterns.All.Select(RemoteSession.Describe).ToArray() }); Push(); break;
                case "check": CheckPc(); break;
                case "agree": Consent.Give(); Push(); break;
                case "quit": Exit(); break;
                case "stop": StopAll(); break;
                case "level": _engine.SetLevel(q.Int("v"), "local"); break;
                case "mode": if (q.Int("v") >= 1 && q.Int("v") <= Protocol.ModeCount) _engine.SetMode(q.Int("v"), "local"); break;
                case "pattern": var p = _patterns.Find(q.Str("v")); if (p != null) _engine.Play(p, "local"); break;
                case "limit": _engine.SetLimit(q.Int("v", 10)); break;
                case "loop": _engine.SetLoop(q.Bool("v")); break;
                case "channel": if (q.Int("v") >= 0 && q.Int("v") <= 2) _engine.SetChannel(q.Int("v")); break;
                case "reload": _patterns.Load(); Send(new { type = "patterns", list = _patterns.All.Select(RemoteSession.Describe).ToArray() }); break;
                case "folder":
                    try { Directory.CreateDirectory(_patterns.Folder); Process.Start("explorer.exe", "\"" + _patterns.Folder + "\""); }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is System.ComponentModel.Win32Exception) { SetNotice(e.Message); }
                    break;
                case "share": _share.Start(q.Int("minutes", 30), q.Int("cap", 7), q.Bool("modes"), q.Str("password"), q.Int("guests", 1)); break;
                case "lock": if (q.Bool("agreed")) _share.Lock(q.Int("minutes", 5)); break;
                case "rules": _share.Change(q.Int("cap", 1), q.Bool("modes")); break;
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
                        error = s.Error ?? _notice, share = _share.State, download = Tunnel.NeedsDownload, clear = _clear, agreed = Consent.Given,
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
