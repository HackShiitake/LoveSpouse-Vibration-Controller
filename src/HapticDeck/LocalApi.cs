using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;

namespace HapticDeck
{
    /// <summary>
    /// The automation API used by the Minecraft integrations and scripts.
    /// GET /API/{strength}-{duration}, /API/M{n}-{duration}, /API/mode/{n}, /API/pattern/{name}, /API/stop
    /// Where they go is chosen in the settings, or by the URL: /API/device/{name}/..., /API/run/{program}
    /// </summary>
    public sealed class LocalApi : HttpHost
    {
        public static long MaxPulseMs => Safety.Get("api") * 1000L;
        readonly Engine _engine;
        readonly PatternStore _patterns;
        /// <summary>Functions of a connected toy; null without one.</summary>
        public ToyHub Toys { get; set; }
        /// <summary>More devices, programs and the choice between them. All null without a window.</summary>
        public Rack Rack { get; set; }
        public Automation Auto { get; set; }
        public ApiRoutes Routes { get; set; }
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
                    usage = new[] { "/API/5-1000ms", "/API/M3-10s", "/API/mode/3", "/API/pattern/WAVE", "/API/stop", "/API/parts", "/API/part/c1/10", "/API/devices", "/API/device/main/5-1000ms", "/API/programs", "/API/run/NAME", "/API/end/NAME" },
                });
                return;
            }
            if (!path.StartsWith("/API/")) { Reply(c, 404, new { error = "not found" }); return; }

            if (_locked != null && _locked()) { Reply(c, 423, new { error = "locked by the host" }); return; }

            string command = path.Substring(5), target = null;
            if (command.StartsWith("device/"))
            {
                int cut = command.IndexOf('/', 7);
                target = cut < 0 ? null : DeviceCalled(command.Substring(7, cut - 7));
                if (target == null) { Reply(c, 404, new { error = "no such device, see /API/devices" }); return; }
                command = command.Substring(cut + 1);
            }
            try
            {
                if (command == "devices")
                {
                    var all = new List<object> { new { id = "main", name = Toys?.Model?.Title ?? "Love Spouse", connected = Toys?.Usable ?? true, sensor = false } };
                    if (Rack != null) all.AddRange(Rack.Units.Select(u => new { id = u.Id, name = u.Name, connected = u.Hub.Model != null, sensor = u.Found.Brand == Brand.Sensor }));
                    Reply(c, 200, new { status = "ok", devices = all });
                }
                else if (command == "programs")
                {
                    Reply(c, 200, new { status = "ok", programs = Programs.Select(p => new { id = p.Str("id"), name = p.Str("name"), running = Auto.Running(p.Str("id")) }).ToArray() });
                }
                else if (command.StartsWith("run/") || command.StartsWith("end/"))
                {
                    string name = command.Substring(4);
                    var p = Programs.FirstOrDefault(x => x.Str("id") == name) ?? Programs.FirstOrDefault(x => string.Equals(x.Str("name"), name, StringComparison.OrdinalIgnoreCase));
                    if (p == null) { Reply(c, 404, new { error = "no such program, see /API/programs" }); return; }
                    if (Deliver(c, "p:" + p.Str("id"), 0, command.StartsWith("end/"), null)) Reply(c, 200, new { status = "ok", program = p.Str("name") });
                }
                else if (command == "stop" && target != null)
                {
                    Auto?.Vrchat?.Pause(); // a stop stays a stop
                    if (Deliver(c, target, 0, true, e => e.Stop())) Reply(c, 200, new { status = "ok", stopped = true });
                }
                else if (command == "stop")
                {
                    _engine.Stop();
                    _stopped?.Invoke();
                    Reply(c, 200, new { status = "ok", stopped = true });
                }
                else if (command.StartsWith("mode/"))
                {
                    int.TryParse(command.Substring(5), out int mode);
                    Output.Mode(mode); // refuses a wrong number
                    if (!Deliver(c, target ?? To("mode"), mode, false, e => e.SetMode(mode, "api"))) return;
                    Reply(c, 200, new { status = "ok", mode });
                }
                else if (command == "parts")
                {
                    Reply(c, 200, new { status = "ok", toy = Hub(target)?.Model?.Title, extras = Hub(target)?.Extras ?? false, parts = Hub(target)?.Describe(f => true) ?? new object[0] });
                }
                else if (command.StartsWith("part/"))
                {
                    var q = command.Split('/');
                    int value = 1;
                    if (q.Length > 3 || q.Length == 3 && (!int.TryParse(q[2], out value) || value < 0)) { Reply(c, 400, new { error = "use /API/part/{id}/{value}" }); return; }
                    var hub = Hub(target); var part = hub?.Model?.Find(q[1]);
                    if (part == null) { Reply(c, 404, new { error = "the connected toy has no such function, see /API/parts" }); return; }
                    if (q.Length == 2 && !part.Action) { Reply(c, 400, new { error = "use /API/part/{id}/{value}" }); return; }
                    if (!hub.Set(part.Id, value, "api")) { Reply(c, 409, new { error = "functions other than vibration are not allowed yet" }); return; }
                    Reply(c, 200, new { status = "ok", part = part.Id, value = Math.Min(value, part.Max) });
                }
                else if (command.StartsWith("pattern/"))
                {
                    var p = _patterns.Find(command.Substring(8));
                    if (p == null) { Reply(c, 404, new { error = "no such pattern" }); return; }
                    if (!Deliver(c, target ?? To("pattern"), 0, false, e => e.Play(p, "api"))) return;
                    Reply(c, 200, new { status = "ok", pattern = p.Key });
                }
                else
                {
                    var step = Step.Parse(command);
                    if (step.Ms > MaxPulseMs) { Reply(c, 400, new { error = "duration is limited to " + MaxPulseMs / 1000 + "s" }); return; }
                    bool off = step.Output.Kind == OutputKind.Off;
                    if (!Deliver(c, target ?? To(step.Output.Kind == OutputKind.Mode ? "mode" : "level"), step.Output.Value, off, e => e.Pulse(step.Output, step.Ms))) return;
                    Reply(c, 200, new { status = "ok", strength = step.Output.Value, duration = command.Substring(command.IndexOf('-') + 1) });
                }
            }
            catch (FormatException e) { Reply(c, 400, new { error = e.Message }); }
        }

        string To(string kind) => Routes?[kind] ?? "main";
        IEnumerable<Dictionary<string, object>> Programs => Auto == null ? new Dictionary<string, object>[0] : Auto.Programs.Cast<Dictionary<string, object>>();

        string DeviceCalled(string name)
        {
            if (name == "main" || name == "all") return name;
            var units = Rack?.Units ?? new Rack.Unit[0];
            var u = units.FirstOrDefault(x => x.Id == name) ?? units.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
            return u == null ? null : "d:" + u.Id;
        }

        /// <summary>The device whose single functions are meant.</summary>
        ToyHub Hub(string target) => target == null || target == "main" ? Toys : target.StartsWith("d:") ? Rack?.Find(target.Substring(2))?.Hub : null;

        /// <summary>Carries a command to its target. Answers the caller itself, and returns false, when that is not possible.</summary>
        /// <param name="number">What a program finds in the variable "API".</param>
        bool Deliver(HttpListenerContext c, string target, int number, bool off, Action<Engine> act)
        {
            string problem = null;
            if (target == "main") act(_engine);
            else if (target == "all")
            {
                act(_engine);
                foreach (var u in Rack?.Units ?? new Rack.Unit[0]) if (u.Hub.Model != null && u.Found.Brand != Brand.Sensor) act(u.Engine);
            }
            else if (target.StartsWith("d:"))
            {
                var u = Rack?.Find(target.Substring(2));
                if (u == null) problem = "the chosen device is not in the list any more";
                else if (u.Found.Brand == Brand.Sensor) problem = "the chosen device is a sensor";
                else if (u.Hub.Model == null) problem = "the chosen device is not connected";
                else act(u.Engine);
            }
            else
            {
                string id = target.Substring(2);
                if (off) Auto?.Stop(id);
                else if (Auto == null || !Auto.Start(id, api: number) && !Auto.Running(id)) problem = Auto?.ErrorOf(id) ?? "the chosen program does not exist any more";
            }
            if (problem != null) Reply(c, 409, new { error = problem });
            return problem == null;
        }
    }
}
