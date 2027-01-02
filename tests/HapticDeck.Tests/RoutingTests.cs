using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using HapticDeck;
using Xunit;

/// <summary>Several devices and programs, driven through the HTTP API and through a share link.</summary>
public class RoutingTests : IDisposable
{
    readonly AutomationTests.Room _r = new AutomationTests.Room(null, "47L127000", "47L129000", "47L121000", "47L124000");
    readonly ApiRoutes _routes = new ApiRoutes();
    readonly PatternStore _patterns = Make.Store(("W", "6-1s"), ("R", "M2-5s"));
    DateTime _now = new DateTime(2030, 1, 1);
    public void Dispose() => _r.Dispose();
    static bool Soon(Func<bool> f, int ms = 2000) => SpinWait.SpinUntil(f, ms);
    int At(int id) => _r.Of(id).State.Output.Value;

    [Fact]
    public async System.Threading.Tasks.Task ApiCallsGoWhereTheSettingsSay()
    {
        using (new LocalApi(_r.Engine, _patterns, "127.0.0.1", 45874, () => { _r.Auto.StopAll(); _r.Rack.StopAll(); }) { Toys = _r.Main, Rack = _r.Rack, Auto = _r.Auto, Routes = _routes })
        using (var http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:45874/API/") })
        {
            async System.Threading.Tasks.Task<int> Get(string path) => (int)(await http.GetAsync(path)).StatusCode;
            Assert.Equal(200, await Get("5-9s")); Assert.Equal(5, _r.Level); Assert.Equal(0, At(1)); // as it always was

            Assert.True(_routes.Set("level", "d:1")); Assert.True(_routes.Set("mode", "all"));
            Assert.Equal(200, await Get("stop"));
            Assert.Equal(200, await Get("7-9s")); Assert.Equal(0, _r.Level); Assert.Equal(7, At(1)); Assert.Equal(0, At(2));
            Assert.Equal(200, await Get("0-50ms")); Assert.Equal(0, At(1));
            Assert.Equal(200, await Get("M3-9s")); Assert.Equal(OutputKind.Mode, _r.Engine.State.Output.Kind); Assert.Equal(3, At(1)); Assert.Equal(3, At(2)); Assert.Equal(0, At(4)); // not the sensor
            Assert.Equal(400, await Get("mode/0"));
            Assert.Equal(200, await Get("stop")); Assert.Equal(0, At(1)); Assert.Equal(0, _r.Level);

            _r.Save("{'t':'if','if':{'c':'var','n':'API','op':'gt','v':5},'body':[{'t':'level','d':'2','v':9}],'other':[{'t':'level','d':'2','v':2}]},{'t':'wait','v':60}");
            _routes.Set("level", "p:p");
            Assert.Equal(200, await Get("6-1s")); Assert.True(Soon(() => At(2) == 9)); Assert.Equal(200, await Get("3-1s")); Assert.Equal(9, At(2)); // already running
            Assert.Equal(200, await Get("0-50ms")); Assert.True(Soon(() => !_r.Auto.Running("p"))); Assert.Equal(0, At(2));
            Assert.Equal(200, await Get("run/X")); Assert.True(Soon(() => At(2) == 2)); // by name
            Assert.Equal(200, await Get("stop")); Assert.True(Soon(() => !_r.Auto.Running("p")));

            Assert.Equal(200, await Get("device/2/4-9s")); Assert.Equal(4, At(2)); Assert.Equal(200, await Get("device/main/2-9s")); Assert.Equal(2, _r.Level);
            Assert.Equal(200, await Get("device/2/stop")); Assert.Equal(0, At(2)); Assert.Equal(2, _r.Level);
            Assert.Equal(404, await Get("device/nobody/4-9s")); Assert.Equal(404, await Get("run/nobody")); Assert.Equal(409, await Get("device/4/4-9s"));
            string list = await http.GetStringAsync("devices"); Assert.Contains("Opossum", list); Assert.Contains("\"sensor\":true", list); Assert.Contains("\"running\":false", await http.GetStringAsync("programs"));

            _r.Rack.Remove("1"); _routes.Set("level", "d:1"); await Get("stop"); // what is gone is not replaced by something else
            Assert.Equal(409, await Get("8-9s")); Assert.Equal(0, _r.Level);
            Assert.False(_routes.Set("level", "x")); Assert.False(_routes.Set("other", "main"));
        }
    }

    [Fact]
    public void RoutesAreKept()
    {
        string file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
        try { new ApiRoutes(file).Set("mode", "p:x"); var again = new ApiRoutes(file); Assert.Equal("p:x", again["mode"]); Assert.Equal("main", again["level"]); }
        finally { System.IO.File.Delete(file); }
    }

    RemoteSession Share(bool auto, bool edit = false, bool modes = false, bool parts = false) =>
        new RemoteSession(_r.Engine, _patterns, TimeSpan.FromMinutes(30), 4, modes, () => _now, null, 3) { Toys = _r.Main, Rack = _r.Rack, Auto = _r.Auto, Routes = _routes, AllowAuto = auto, AllowEdit = edit, AllowParts = parts };
    static Dictionary<string, object> Do(RemoteSession s, string a, object v = null, string d = null, string client = "me", string id = null, string rev = null)
    {
        Assert.Equal(200, s.Handle(new Dictionary<string, object> { ["a"] = a, ["v"] = v, ["d"] = d, ["client"] = client, ["id"] = id, ["rev"] = rev }, out var reply));
        return Json.Read(Json.Write(reply));
    }
    static object Made(string blocks) => Json.Read("{\"id\":\"g\",\"name\":\"g\",\"button\":true,\"blocks\":[" + blocks.Replace('\'', '"') + "]}");

    [Fact]
    public void GuestsNeedPermissionForDevicesAndPrograms()
    {
        _r.Save("{'t':'level','d':'2','v':9},{'t':'wait','v':60}");
        var s = Share(false); var first = Do(s, "join");
        Assert.False(first.ContainsKey("auto")); Assert.False(first.ContainsKey("units"));
        Do(s, "level", 3, "1"); Do(s, "start", "p"); Thread.Sleep(100); Assert.Equal(0, At(1)); Assert.Equal(0, _r.Level); Assert.False(_r.Auto.Running("p")); // and not on the main one instead

        s.Change(4, false, false, true); var now = Do(s, "level", 9, "1");
        Assert.Equal(4, At(1)); Assert.Equal(0, _r.Level); Assert.Equal("1", now.Str("d")); Assert.Equal(4, now.Int("value"));
        Assert.Empty((object[])now["programs"]); Assert.DoesNotContain("blocks", Json.Write(now)); // it is not a button
        Do(s, "start", "p"); Assert.False(_r.Auto.Running("p"));
        Assert.False(Do(s, "save", Made("{'t':'end'}")).Bool("saved")); Do(s, "delete", "p"); Do(s, "route", "all", id: "level"); Assert.Single(_r.Auto.Programs); Assert.Equal("main", _routes["level"]);

        s.Change(4, false, false, true, true); now = Do(s, "poll"); Assert.Contains("blocks", Json.Write(now)); Assert.False(Do(s, "poll", rev: now.Str("rev")).ContainsKey("programs"));
        Assert.True(Do(s, "save", Made("{'t':'end'}")).Bool("saved")); Assert.Equal(2, _r.Auto.Programs.Length); Do(s, "route", "d:2", id: "level"); Assert.Equal("d:2", _routes["level"]);
        Do(s, "level", 3, "1"); s.Change(4, false); Assert.Equal(0, At(1)); // taken back
    }

    [Fact]
    public void WhatGuestsStartKeepsToTheirRulesAndEndsWithThem()
    {
        var s = Share(true, true); Do(s, "join"); Do(s, "join", client: "other");
        void Run(string blocks) { _r.Auto.Stop("g"); Assert.True(Soon(() => !_r.Auto.Running("g"))); Assert.True(Do(s, "save", Made(blocks)).Bool("saved")); Do(s, "start", "g"); }
        Run("{'t':'level','d':'2','v':10},{'t':'wait','v':60}"); Assert.True(Soon(() => At(2) == 4)); Assert.NotNull(s.PlayerName);
        s.Change(2, false, false, true, true); Assert.Equal(2, At(2)); s.Change(4, false, false, true, true);
        Run("{'t':'mode','d':'2','v':3},{'t':'wait','v':60}"); Assert.True(Soon(() => !_r.Auto.Running("g"))); Assert.Equal(0, At(2)); Assert.NotNull(_r.Auto.ErrorOf("g"));

        // Unlocked by the host, but the guest may use vibration only.
        _r.Rack.Find("3").Hub.SetElectric(true);
        Run("{'t':'level','d':'3','v':3},{'t':'wait','v':60}"); Assert.True(Soon(() => !_r.Auto.Running("g"))); Assert.Equal(0, At(3)); Do(s, "level", 3, "3"); Assert.Equal(0, At(3));
        s.Change(4, false, true, true, true); Run("{'t':'level','d':'3','v':3},{'t':'wait','v':60}"); Assert.True(Soon(() => At(3) == 3));
        _r.Auto.StopAll(); Assert.True(Soon(() => !_r.Auto.Running("g")));

        Run("{'t':'level','d':'2','v':3},{'t':'wait','v':60}"); Assert.True(Soon(() => At(2) == 3));
        _now = _now.AddSeconds(9); Do(s, "poll", client: "other"); s.Tick(); Assert.True(Soon(() => !_r.Auto.Running("g"))); Assert.Equal(0, At(2)); // the other one is still here
        Do(s, "level", 3, "1"); Do(s, "start", "g"); Assert.True(Soon(() => At(2) == 3)); s.Pause(); Assert.True(Soon(() => At(2) == 0 && At(1) == 0)); Do(s, "start", "g"); Assert.False(_r.Auto.Running("g"));
        s.Resume(); Do(s, "start", "g"); Do(s, "level", 3, "1"); Assert.True(Soon(() => At(2) == 3)); Do(s, "stop", d: "1"); Assert.True(Soon(() => At(2) == 0 && At(1) == 0)); // stop means everything
    }

    [Fact]
    public void TheStopLockCoversOnlyTheMainDevice()
    {
        var s = Share(true, true); Do(s, "join"); Assert.True(Do(s, "save", Made("{'t':'level','d':'2','v':3},{'t':'wait','v':60}")).Bool("saved")); Do(s, "start", "g"); Do(s, "level", 3, "1");
        Assert.True(s.Lock(5)); Assert.True(Soon(() => !_r.Auto.Running("g") && At(1) == 0 && At(2) == 0));
        Do(s, "start", "g"); Do(s, "level", 3, "1"); Assert.False(Do(s, "poll").ContainsKey("auto")); Assert.Equal(0, At(1)); Assert.False(_r.Auto.Running("g"));
        Do(s, "level", 3); Assert.Equal(3, _r.Level);
    }

    [Fact]
    public void WhatGuestsSendIsCleaned()
    {
        var s = Share(true, true); Do(s, "join");
        Assert.True(Do(s, "save", Made("{'t':'loop','body':'x','if':7,'evil':{'a':1},'k':'1'},{'t':'nonsense'},5,{'t':'repeat','v':2,'body':[{'t':'wait','v':1.5},null]}")).Bool("saved"));
        string kept = Json.Write(_r.Auto.Programs); Assert.DoesNotContain("evil", kept); Assert.DoesNotContain("nonsense", kept); Assert.Contains("\"body\":[]", kept); Assert.Contains("elapsed", kept); Assert.Contains("1.5", kept);
        string many = string.Join(",", Enumerable.Repeat("{'t':'set','n':'" + new string('x', 190) + "','aa':'" + new string('x', 190) + "','bb':'" + new string('x', 190) + "'}", 900));
        Assert.False(Do(s, "save", Made(many)).Bool("saved"));
    }
}
