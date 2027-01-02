using System;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using static HapticDeck.Lang;

namespace HapticDeck
{
    public static class Program
    {
        public const string Version = "3.1.2";

        [STAThread]
        static int Main(string[] args)
        {
            AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
            {
                var bytes = Assets.Read("lib/" + new AssemblyName(e.Name).Name + ".dll");
                return bytes == null ? null : Assembly.Load(bytes);
            };
            return Run(args);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static int Run(string[] args)
        {
            string toy = null, host = "127.0.0.1", patternDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pattern");
            int port = 4545, channel = 1, parent = 0;
            bool headless = false, dryRun = false, extras = false;
            for (int i = 0; i < args.Length; i++)
            {
                string next = i + 1 < args.Length ? args[i + 1] : null;
                switch (args[i])
                {
                    case "--headless": headless = true; break;
                    case "--dry-run": dryRun = true; Log.Verbose = true; break;
                    case "--verbose": Log.Verbose = true; break;
                    case "--host" when next != null: host = next; i++; break;
                    case "--port" when int.TryParse(next, out int n) && n > 0 && n < 65536: port = n; i++; break;
                    case "--parent" when int.TryParse(next, out int pid): parent = pid; i++; break;
                    case "--lang" when Set(next, save: false): i++; break;
                    case "--channel" when int.TryParse(next, out int c) && c >= 0 && c <= 2: channel = c; i++; break;
                    case "--toy" when next != null: toy = next; i++; break;
                    case "--toy-extras": extras = true; break;
                    case "--pattern-dir" when next != null: patternDir = Path.GetFullPath(next); i++; break;
                    default: return Fail(headless, T("使えないオプションです: {option}", "option", args[i]) +
                        "\n\n--headless  --port N  --host ADDRESS  --pattern-dir FOLDER  --channel 0|1|2  --lang ja|en|zh|ko|es|tl  --toy NAME  --toy-extras  --dry-run  --verbose");
                }
            }

            var patterns = new PatternStore(patternDir);
            try { if (!headless) patterns.EnsureFolder(); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Log.Warn(e.Message); }
            patterns.Load();
            Safety.Load(Path.Combine(Assets.DataDir, "safety.json"));
            // Nobody has read the disclaimer on this PC yet, for example when a game mod starts us: show it first. The API refuses until then.
            if (headless && !dryRun && !Consent.Given) { Log.Warn("The disclaimer has not been accepted yet: opening the window"); headless = false; }
            return headless ? RunHeadless(patterns, host, port, channel, dryRun, parent, toy, extras) : RunWindow(patterns, host, port, channel, dryRun, parent, toy, extras);
        }

        /// <param name="parent">Process to follow: when the game that started us is gone, stop and quit.</param>
        static int RunHeadless(PatternStore patterns, string host, int port, int channel, bool dryRun, int parent, string toy, bool extras)
        {
            var driver = new SwitchDriver(dryRun ? (IDriver)new DryRunDriver() : new BluetoothDriver());
            using (var engine = new Engine(driver))
            using (var toys = Toys(engine, driver, dryRun))
            {
                engine.SetChannel(channel);
                LocalApi api;
                try { api = new LocalApi(engine, patterns, host, port) { Toys = toys }; }
                catch (HttpListenerException e) { return Fail(true, ApiError(e, host, port)); }
                using (api)
                using (var quit = new ManualResetEvent(false))
                {
                    Console.CancelKeyPress += (s, e) => { e.Cancel = true; quit.Set(); };
                    if (!dryRun && BluetoothDriver.PrepareRadio().GetAwaiter().GetResult() is string problem) Log.Warn(problem);
                    if (toy != null) toys.ConnectByName(toy, extras);
                    Console.WriteLine($"HapticDeck {Version} ready on http://127.0.0.1:{port}/API/");
                    Follow(parent, () => { try { quit.Set(); } catch (ObjectDisposedException) { } });
                    quit.WaitOne();
                }
            }
            return 0;
        }

        static void Follow(int parent, Action gone)
        {
            if (parent == 0) return;
            try
            {
                var game = System.Diagnostics.Process.GetProcessById(parent);
                game.EnableRaisingEvents = true;
                game.Exited += (s, e) => gone();
                if (game.HasExited) gone();
            }
            catch (ArgumentException) { gone(); }
        }

        static int RunWindow(PatternStore patterns, string host, int port, int channel, bool dryRun, int parent, string toy, bool extras)
        {
            // Still the old name, so that an older version and this one never drive the same toy at once.
            using (new Mutex(true, "HapticDeckController.Window", out bool first))
            {
                if (!first) return ShowRunning() ? 0 : Fail(false, T("すでに起動しています。"));
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                LoadNative();

                var driver = new SwitchDriver(dryRun ? (IDriver)new DryRunDriver() : new BluetoothDriver());
                using (var engine = new Engine(driver))
                using (var toys = Toys(engine, driver, dryRun))
                using (var rack = new Rack(toys, dryRun ? (IRadio)new SimulatedRadio() : new GattRadio(), dryRun ? null : Path.Combine(Assets.DataDir, "devices.json"), dryRun ? null : Path.Combine(Assets.DataDir, "toys.json")))
                using (var auto = new Automation(engine, toys, rack, patterns, dryRun ? null : Path.Combine(Assets.DataDir, "programs.json")))
                using (var vrchat = auto.Vrchat = new VrchatLink(engine, toys, rack, dryRun ? null : Path.Combine(Assets.DataDir, "vrchat.json"), announce: !dryRun))
                using (var share = new RemoteShare(engine, patterns) { Toys = toys, Rack = rack, Auto = auto })
                {
                    var routes = share.Routes = new ApiRoutes(dryRun ? null : Path.Combine(Assets.DataDir, "api.json"));
                    engine.SetChannel(channel);
                    LocalApi api = null;
                    string notice = null;
                    try { api = new LocalApi(engine, patterns, host, port, () => { vrchat.Pause(); auto.StopAll(); rack.StopAll(); share.Pause(); }, () => share.Locked || !Consent.Given) { Toys = toys, Rack = rack, Auto = auto, Routes = routes }; }
                    catch (HttpListenerException e) { notice = ApiError(e, host, port); }
                    using (var form = new MainForm(engine, patterns, share, toys, rack, auto, routes, vrchat, notice))
                    using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEvent))
                    {
                        var wait = ThreadPool.RegisterWaitForSingleObject(show, (s, timedOut) =>
                        {
                            try { form.BeginInvoke((Action)form.Reveal); } catch (InvalidOperationException) { } // starting or closing
                        }, null, -1, false);
                        if (!dryRun) form.Shown += async (s, e) => form.SetNotice(await BluetoothDriver.PrepareRadio());
                        form.Shown += (s, e) => Follow(parent, () =>
                        {
                            try { form.BeginInvoke((Action)Application.Exit); } catch (InvalidOperationException) { } // closing already
                        });
                        if (toy != null && Consent.Given) toys.ConnectByName(toy, extras);
                        Application.Run(form);
                        wait.Unregister(null);
                    }
                    api?.Dispose();
                }
            }
            return 0;
        }

        static ToyHub Toys(Engine engine, SwitchDriver driver, bool dryRun) =>
            new ToyHub(engine, driver, dryRun ? (IRadio)new SimulatedRadio() : new GattRadio(), dryRun ? null : Path.Combine(Assets.DataDir, "toys.json"));

        const string ShowEvent = "HapticDeckController.Show";
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int processId);

        /// <summary>Opening the app again brings back the window that is hidden in the tray.</summary>
        static bool ShowRunning()
        {
            try
            {
                using (var show = EventWaitHandle.OpenExisting(ShowEvent))
                {
                    AllowSetForegroundWindow(-1);
                    return show.Set();
                }
            }
            catch (Exception e) when (e is WaitHandleCannotBeOpenedException || e is UnauthorizedAccessException) { return false; }
        }

        /// <summary>WebView2 needs its small native loader as a real file.</summary>
        static void LoadNative()
        {
            string dir = Path.Combine(Assets.DataDir, "native-" + Version);
            string file = Path.Combine(dir, "WebView2Loader.dll");
            var bytes = Assets.Read("native/WebView2Loader.dll");
            try
            {
                if (!File.Exists(file) || new FileInfo(file).Length != bytes.Length)
                {
                    Directory.CreateDirectory(dir);
                    File.WriteAllBytes(file, bytes);
                }
            }
            catch (IOException e) { Log.Warn(e.Message); }
            Microsoft.Web.WebView2.Core.CoreWebView2Environment.SetLoaderDllFolderPath(dir);
        }

        static string ApiError(HttpListenerException e, string host, int port) =>
            e.ErrorCode == 5
                ? T("外部向けAPIには許可が必要です。管理者のターミナルで実行: {command}", "command",
                    $"netsh http add urlacl url=http://{(host == "0.0.0.0" ? "+" : host)}:{port}/ user={Environment.UserName}")
                : T("ポート{port}は使用中です。Minecraftなどからの操作は使えません", "port", port);

        static int Fail(bool headless, string message)
        {
            if (headless) Console.Error.WriteLine(message);
            else MessageBox.Show(message, "HapticDeck", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 1;
        }
    }
}
