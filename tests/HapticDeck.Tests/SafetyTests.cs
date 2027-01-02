using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using HapticDeck;
using Xunit;

/// <summary>The values are shared by the whole app, so these must not run beside other tests.</summary>
[CollectionDefinition("safety", DisableParallelization = true)] public class SafetyCollection { }

[Collection("safety")]
public class SafetyTests : IDisposable
{
    public void Dispose() => Safety.SetDeveloper(false);

    [Fact]
    public void NothingChangesOutsideDeveloperMode()
    {
        Assert.False(Safety.Set("inflate", 100)); Assert.Equal(3, Safety.Get("inflate"));
        Safety.SetDeveloper(true);
        Assert.True(Safety.Set("inflate", 100)); Assert.Equal(100000, Safety.AutoOffMs("inflate"));
        Assert.False(Safety.Set("nothing", 1)); Assert.Equal(0, Safety.AutoOffMs("heat"));
        Safety.Set("lockMax", -5); Assert.Equal(1, Safety.Get("lockMax")); // a lock always ends
        Safety.SetDeveloper(false); Assert.Equal(3, Safety.Get("inflate"));
        Safety.SetDeveloper(true); Assert.Equal(3, Safety.Get("inflate"));
    }

    [Fact]
    public void ValuesSurviveARestartAndABrokenFileMeansProtected()
    {
        string file = Path.Combine(Path.GetTempPath(), "ls-" + Guid.NewGuid().ToString("N"), "safety.json");
        try
        {
            Safety.Load(file); Safety.SetDeveloper(true); Safety.Set("inflate", 0); Safety.Set("api", 999999999);
            Safety.Load(file); Assert.True(Safety.Developer); Assert.Equal(0, Safety.Get("inflate")); Assert.Equal(86400, Safety.Get("api"));
            File.WriteAllText(file, "{\"developer\":false,\"inflate\":50}"); Safety.Load(file); Assert.Equal(3, Safety.Get("inflate"));
            File.WriteAllText(file, "{\"developer\":tr"); Safety.Load(file); Assert.False(Safety.Developer); Assert.Equal(3, Safety.Get("inflate"));
        }
        finally { Safety.Load(Path.Combine(Path.GetTempPath(), "ls-none", "x.json")); Directory.Delete(Path.GetDirectoryName(file), true); }
    }

    [Fact]
    public void AutomaticStopsFollowTheValue()
    {
        var s = new SwitchDriver(new FakeDriver());
        using (var e = new Engine(s))
        using (var hub = new ToyHub(e, s, new FakeRadio { Brand = Brand.Joyhub, Name = "J-None" }))
        {
            hub.Scan(); Assert.True(hub.Connect(7)); hub.Customise("inflate", true); hub.SetExtras(true);
            bool On() => e.Parts.ContainsKey("inflate");
            Safety.SetDeveloper(true); Safety.Set("inflate", 1);
            hub.Set("inflate", 1, "local"); Thread.Sleep(600); Assert.True(On());
            hub.Set("inflate", 1, "local"); Thread.Sleep(700); Assert.True(On()); // the first timer no longer counts
            Assert.True(SpinWait.SpinUntil(() => !On(), 1000));
            Safety.Set("inflate", 0); hub.Set("inflate", 1, "local"); Thread.Sleep(1500); Assert.True(On());
            e.Stop(); Assert.False(On()); // Stop always works
            hub.Set("inflate", 1, "local"); Safety.SetDeveloper(false); Assert.False(On()); // and nothing unlimited is left behind
        }
    }

    [Fact]
    public void GuestAndApiLimitsFollowTheValue()
    {
        var now = new DateTime(2030, 1, 1);
        Safety.SetDeveloper(true); Safety.Set("guestLost", 60); Safety.Set("lockMax", 90); Safety.Set("guests", 50); Safety.Set("api", 7200);
        using (var e = new Engine(new FakeDriver()))
        {
            var s = new RemoteSession(e, Make.Store(), TimeSpan.FromMinutes(200), 5, false, () => now, null, 50);
            Assert.Equal(50, s.MaxGuests); Assert.Equal(7200000, LocalApi.MaxPulseMs);
            void Do(string a, int v = 0) => s.Handle(new Dictionary<string, object> { ["a"] = a, ["v"] = v, ["client"] = "me" }, out _);
            Do("join"); Do("level", 3); Assert.True(s.Lock(999)); Assert.Equal(90 * 60, s.LockLeft);
            now = now.AddSeconds(50); s.Tick(); Assert.Equal(Output.Level(3), e.State.Output);
            now = now.AddSeconds(15); s.Tick(); Assert.Equal(Output.Off, e.State.Output); Assert.False(s.Locked);
        }
    }

    [Fact]
    public void AskingCanBeSkippedButNotUnderALock()
    {
        var s = new SwitchDriver(new FakeDriver());
        using (var e = new Engine(s))
        using (var hub = new ToyHub(e, s, new FakeRadio()))
        {
            Safety.SetDeveloper(true); Safety.Set("extras", 1);
            hub.Scan(); Assert.True(hub.Connect(7)); Assert.True(hub.Extras);
            hub.SetExtras(false); Assert.False(hub.Set("p", 1, "local"));
        }
    }
}
