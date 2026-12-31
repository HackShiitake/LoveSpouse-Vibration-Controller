using System;
using System.Collections.Generic;
using System.Net;

namespace LoveSpouse
{
    /// <summary>
    /// The automation API used by the Minecraft integrations and scripts.
    /// GET /API/{strength}-{duration}, /API/M{n}-{duration}, /API/mode/{n}, /API/pattern/{name}, /API/stop
    /// </summary>
    public sealed class LocalApi : HttpHost
    {
        public const long MaxPulseMs = 10 * 60 * 1000;
        readonly Engine _engine;
        readonly PatternStore _patterns;
        readonly Action _stopped; readonly Func<bool> _locked;

        public LocalApi(Engine engine, PatternStore patterns, string host, int port, Action stopped = null, Func<bool> locked = null)
        {
            _engine = engine; _patterns = patterns; _stopped = stopped; _locked = locked;
            var prefixes = new List<string> { $"http://127.0.0.1:{port}/", $"http://localhost:{port}/" };
            if (host != "127.0.0.1" && host != "localhost") prefixes.Add($"http://{(host == "0.0.0.0" ? "+" : host)}:{port}/");
            Listen(prefixes.ToArray());
        }

        protected override void Handle(HttpListenerContext c)
        {
            // A web page open in the user's browser must not be able to drive the toy.
            if (c.Request.Headers["Origin"] != null ||
                c.Request.Headers["Sec-Fetch-Site"] is string site && site != "none" && site != "same-origin")
            {
                Reply(c, 403, new { error = "browser pages may not call this API" });
                return;
            }
            // DNS rebinding: a hostile domain pointed at 127.0.0.1 still sends its own name.
            if (IPAddress.IsLoopback(c.Request.LocalEndPoint.Address) &&
                c.Request.Url.Host != "127.0.0.1" && c.Request.Url.Host != "localhost")
            {
                Reply(c, 403, new { error = "unexpected host" });
                return;
            }
            if (c.Request.HttpMethod != "GET") { Reply(c, 405, new { error = "use GET" }); return; }

            string path = Uri.UnescapeDataString(c.Request.Url.AbsolutePath);
            if (path == "/" || path.TrimEnd('/') == "/API")
            {
                Reply(c, 200, new
                {
                    status = "ready",
                    usage = new[] { "/API/5-1000ms", "/API/M3-10s", "/API/mode/3", "/API/pattern/WAVE", "/API/stop" },
                });
                return;
            }
            if (!path.StartsWith("/API/")) { Reply(c, 404, new { error = "not found" }); return; }

            if (_locked != null && _locked()) { Reply(c, 423, new { error = "locked by the host" }); return; }

            string command = path.Substring(5);
            try
            {
                if (command == "stop")
                {
                    _engine.Stop();
                    _stopped?.Invoke();
                    Reply(c, 200, new { status = "ok", stopped = true });
                }
                else if (command.StartsWith("mode/"))
                {
                    int.TryParse(command.Substring(5), out int mode);
                    _engine.SetMode(mode, "api");
                    Reply(c, 200, new { status = "ok", mode });
                }
                else if (command.StartsWith("pattern/"))
                {
                    var p = _patterns.Find(command.Substring(8));
                    if (p == null) { Reply(c, 404, new { error = "no such pattern" }); return; }
                    _engine.Play(p, "api");
                    Reply(c, 200, new { status = "ok", pattern = p.Key });
                }
                else
                {
                    var step = Step.Parse(command);
                    if (step.Ms > MaxPulseMs) { Reply(c, 400, new { error = "duration is limited to 10m" }); return; }
                    _engine.Pulse(step.Output, step.Ms);
                    Reply(c, 200, new { status = "ok", strength = step.Output.Value, duration = command.Substring(command.IndexOf('-') + 1) });
                }
            }
            catch (FormatException e) { Reply(c, 400, new { error = e.Message }); }
        }
    }
}
