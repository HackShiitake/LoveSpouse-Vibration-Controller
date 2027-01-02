using System;
using System.IO;
using System.Text;
using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Runtime;
using Android.Views;
using Android.Webkit;
using static HapticDeck.Lang;

namespace HapticDeck
{
    [Activity(Label = "HapticDeck", MainLauncher = true, Exported = true,
        // No native title bar: the page carries its own header, so the app name on top only gets in the way.
        Theme = "@android:style/Theme.DeviceDefault.NoActionBar",
        // Held upright: this is a one-handed remote, and rotating it only rearranges the controls mid-use.
        ScreenOrientation = ScreenOrientation.Portrait,
        ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.KeyboardHidden)]
    public sealed class MainActivity : Activity
    {
        // The same origin the Windows app uses, so the page keeps its own stored settings.
        const string Origin = "https://app.hapticdeck.invalid/";
        const int Port = 4545;

        WebView _web;
        SwitchDriver _driver; Engine _engine; ToyHub _toys; Rack _rack; Automation _auto; VrchatLink _vrchat; RemoteShare _share; ApiRoutes _routes; LocalApi _api;
        Bridge _bridge;

        protected override void OnCreate(Bundle savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            RequestBluetoothPermissions();

            var patterns = new PatternStore(Path.Combine(HapticDeck.Assets.DataDir, "pattern"));
            try { patterns.EnsureFolder(); } catch (Exception e) { Log.Warn(e.Message); }
            patterns.Load();
            Safety.Load(Path.Combine(HapticDeck.Assets.DataDir, "safety.json"));

            _driver = new SwitchDriver(new BroadcastDriver());
            _engine = new Engine(_driver);
            _toys = new ToyHub(_engine, _driver, new AndroidRadio(this), Path.Combine(HapticDeck.Assets.DataDir, "toys.json"));
            _rack = new Rack(_toys, new AndroidRadio(this), Path.Combine(HapticDeck.Assets.DataDir, "devices.json"), Path.Combine(HapticDeck.Assets.DataDir, "toys.json"));
            _auto = new Automation(_engine, _toys, _rack, patterns, Path.Combine(HapticDeck.Assets.DataDir, "programs.json"));
            _vrchat = _auto.Vrchat = new VrchatLink(_engine, _toys, _rack, Path.Combine(HapticDeck.Assets.DataDir, "vrchat.json"), announce: true);
            _share = new RemoteShare(_engine, patterns) { Toys = _toys, Rack = _rack, Auto = _auto };
            _routes = _share.Routes = new ApiRoutes(Path.Combine(HapticDeck.Assets.DataDir, "api.json"));
            try { _api = new LocalApi(_engine, patterns, "127.0.0.1", Port, () => { _vrchat.Pause(); _auto.StopAll(); _rack.StopAll(); _share.Pause(); }, () => _share.Locked || !Consent.Given) { Toys = _toys, Rack = _rack, Auto = _auto, Routes = _routes }; }
            catch (Exception e) { Log.Warn("API: " + e.Message); }

            _web = new WebView(this);
            WebView.SetWebContentsDebuggingEnabled(false);
            var s = _web.Settings;
            s.JavaScriptEnabled = true;
            s.DomStorageEnabled = true;
            s.MediaPlaybackRequiresUserGesture = false;
            _web.SetWebViewClient(new Client());
            _web.AddJavascriptInterface(new JsBridge(this), "AndroidBridge");
            SetContentView(_web);

            // Edge-to-edge: the wallpaper fills the screen behind a see-through status/navigation bar, and the
            // system-bar sizes are handed to the page as CSS variables so its controls keep clear of them.
            if (OperatingSystem.IsAndroidVersionAtLeast(21)) Window.SetStatusBarColor(Android.Graphics.Color.Transparent);
            _web.SetOnApplyWindowInsetsListener(new Insets(_web));
            _web.RequestApplyInsets();

            _bridge = new Bridge(_engine, patterns, _share, _toys, _rack, _auto, _routes, _vrchat, this,
                Send, () => RunOnUiThread(() => _web.LoadUrl(Origin + "?lang=" + Code)), () => MoveTaskToBack(true));

            _web.LoadUrl(Origin + "?lang=" + Code);
        }

        /// <summary>Posts one JSON message to the page, the way WebView2's PostWebMessageAsJson does.</summary>
        void Send(string json)
        {
            if (_web == null) return;
            string literal = System.Text.Json.JsonSerializer.Serialize(json); // a safe JS string literal
            RunOnUiThread(() => { try { _web.EvaluateJavascript("window.chrome&&window.chrome.webview&&window.chrome.webview._emit(JSON.parse(" + literal + "))", null); } catch (Exception) { } });
        }

        void Deliver(string json)
        {
            try { _bridge?.OnMessage(Json.Read(json)); } catch (Exception e) { Log.Warn("bridge: " + e.Message); }
        }

        void RequestBluetoothPermissions()
        {
            try
            {
                string[] wanted = (int)Build.VERSION.SdkInt >= 31
                    ? new[] { "android.permission.BLUETOOTH_SCAN", "android.permission.BLUETOOTH_CONNECT", "android.permission.BLUETOOTH_ADVERTISE" }
                    : new[] { Android.Manifest.Permission.AccessFineLocation };
                var ask = new System.Collections.Generic.List<string>();
                foreach (var p in wanted)
                    if (CheckSelfPermission(p) != Permission.Granted) ask.Add(p);
                if (ask.Count > 0) RequestPermissions(ask.ToArray(), 1);
            }
            catch (Exception e) { Log.Warn("permissions: " + e.Message); }
        }

        protected override void OnDestroy()
        {
            try { _bridge?.Dispose(); _api?.Dispose(); _share?.Dispose(); _vrchat?.Dispose(); _auto?.Dispose(); _rack?.Dispose(); _toys?.Dispose(); _engine?.Dispose(); } catch (Exception) { }
            base.OnDestroy();
        }

        /// <summary>Receives messages from the page (the WebView2 chrome.webview.postMessage shim calls this).</summary>
        sealed class JsBridge : Java.Lang.Object
        {
            readonly MainActivity _activity;
            public JsBridge(MainActivity activity) { _activity = activity; }
            [JavascriptInterface, Java.Interop.Export("post")]
            public void Post(string json) => _activity.Deliver(json);
        }

        /// <summary>Passes the system-bar sizes to the page as CSS variables (--sat/--sar/--sab/--sal), so its
        /// layout keeps clear of the status bar and the navigation bar while the wallpaper still fills the screen.</summary>
        sealed class Insets : Java.Lang.Object, View.IOnApplyWindowInsetsListener
        {
            readonly WebView _web;
            public Insets(WebView web) { _web = web; }

            public WindowInsets OnApplyWindowInsets(View v, WindowInsets insets)
            {
                int top, right, bottom, left;
                if (OperatingSystem.IsAndroidVersionAtLeast(30))
                {
                    var b = insets.GetInsets(WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout());
                    top = b.Top; right = b.Right; bottom = b.Bottom; left = b.Left;
                }
                else
                {
#pragma warning disable CA1422
                    top = insets.SystemWindowInsetTop; right = insets.SystemWindowInsetRight;
                    bottom = insets.SystemWindowInsetBottom; left = insets.SystemWindowInsetLeft;
#pragma warning restore CA1422
                }
                float d = _web.Resources?.DisplayMetrics?.Density ?? 1f;
                if (d <= 0) d = 1f;
                // Device pixels -> CSS pixels (the page lays out at width=device-width, so 1 CSS px = density px).
                string js = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "(function(r){{r.setProperty('--sat','{0}px');r.setProperty('--sar','{1}px');r.setProperty('--sab','{2}px');r.setProperty('--sal','{3}px');}})(document.documentElement.style)",
                    top / d, right / d, bottom / d, left / d);
                _web.Post(() => { try { _web.EvaluateJavascript(js, null); } catch (Exception) { } });
                return insets;
            }
        }

        /// <summary>Serves the embedded web/ files for the app's origin, and nothing else.</summary>
        sealed class Client : WebViewClient
        {
            // Injected before app.js so the page's chrome.webview bridge exists on Android too.
            const string Shim =
                "<script>(function(){var ls=[];try{document.documentElement.classList.add('android');}catch(e){}window.chrome=window.chrome||{};window.chrome.webview={" +
                "postMessage:function(o){try{AndroidBridge.post(typeof o==='string'?o:JSON.stringify(o));}catch(e){}}," +
                "addEventListener:function(t,f){if(t==='message')ls.push(f);}," +
                "removeEventListener:function(t,f){if(t==='message'){var i=ls.indexOf(f);if(i>=0)ls.splice(i,1);}}," +
                "_emit:function(d){var e={data:d};for(var i=0;i<ls.length;i++){try{ls[i](e);}catch(err){}}}};})();</script>";

            public override WebResourceResponse ShouldInterceptRequest(WebView view, IWebResourceRequest request)
            {
                var uri = request?.Url?.ToString();
                if (uri == null || !uri.StartsWith(Origin)) return base.ShouldInterceptRequest(view, request);
                string name = request.Url.Path?.TrimStart('/');
                if (string.IsNullOrEmpty(name)) name = "index.html";
                var body = HapticDeck.Assets.Read("web/" + name);
                if (body == null) return new WebResourceResponse("text/plain", "utf-8", 404, "Not Found", null, new MemoryStream());
                if (name == "index.html")
                {
                    string html = Encoding.UTF8.GetString(body);
                    int head = html.IndexOf("<head>", StringComparison.OrdinalIgnoreCase);
                    html = head >= 0 ? html.Insert(head + 6, Shim) : Shim + html;
                    body = Encoding.UTF8.GetBytes(html);
                }
                string mime = HapticDeck.Assets.TypeOf(name).Split(';')[0];
                return new WebResourceResponse(mime, "utf-8", new MemoryStream(body));
            }

            public override bool ShouldOverrideUrlLoading(WebView view, IWebResourceRequest request)
            {
                var uri = request?.Url?.ToString();
                return uri != null && !uri.StartsWith(Origin); // keep the app on its own pages
            }

            // A reload (e.g. a language change) resets the DOM, so ask for the insets again to restore the CSS vars.
            public override void OnPageFinished(WebView view, string url) { base.OnPageFinished(view, url); try { view?.RequestApplyInsets(); } catch (Exception) { } }
        }
    }
}
