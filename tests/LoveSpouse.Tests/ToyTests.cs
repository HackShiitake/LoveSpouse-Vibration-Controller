using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using LoveSpouse;
using Xunit;

/// <summary>Pretend toys that remember what they were told.</summary>
sealed class FakeRadio : IRadio
{
    public sealed class Wire : IWire
    {
        public readonly List<string> Log = new List<string>();
        public volatile bool Broken, Gone;
        public string Type = "B:11:0082059AD3BD;";
        public event Action<byte[]> Received;
        public event Action Closed;
        public int Link { get; set; }
        public int Version { get; set; }
        public bool Binary; public readonly List<KeyValuePair<long, string>> Times = new List<KeyValuePair<long, string>>();
        public int? ReadBattery() => Binary ? 55 : (int?)null;
        public void Write(byte[] data, int port)
        {
            if (Broken) throw new InvalidOperationException("lost");
            string s = Binary ? (port > 0 ? port + ">" : "") + BitConverter.ToString(data) : data[0] == 0xA0 ? BitConverter.ToString(data).Replace("-", "") : Encoding.ASCII.GetString(data);
            lock (Log) { Log.Add(s); Times.Add(new KeyValuePair<long, string>(Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency, s)); }
            if (s == "DeviceType;") Received?.Invoke(Encoding.ASCII.GetBytes(Type));
            if (s == "Battery;") Received?.Invoke(Encoding.ASCII.GetBytes("s64;"));
            if (s == "A000") Received?.Invoke(new byte[] { 0xA0, 0, 0, 0, 1, 72 });
        }
        public void Hear(byte[] data) => Received?.Invoke(data);
        public void Drop() { Broken = true; Closed?.Invoke(); }
        public void Dispose() => Gone = true;
        public string[] Said { get { lock (Log) return Log.ToArray(); } }
        public bool WaitFor(string s, int ms = 2500, int after = 0) => SpinWait.SpinUntil(() => Said.Skip(after).Contains(s), ms);
    }

    public readonly List<Wire> Wires = new List<Wire>();
    public string Name = "LVS-B11", Type = "B:11:0082059AD3BD;";
    public Brand Brand = Brand.Lovense; public int Link;
    public volatile bool Refuse; public int OpenMs;
    public void Scan(Action<Found> found) => found(new Found { Address = 7, Name = Name, Brand = Brand });
    public void StopScan() { }
    public IWire Open(Found toy) { Thread.Sleep(OpenMs); if (Refuse) throw new TimeoutException("no answer"); var w = new Wire { Type = Type, Link = Link, Binary = ToyModel.For(toy.Brand, toy.Kind).Links != null }; Wires.Add(w); return w; }
}

public class ToyModelTests
{
    static string[] Say(ToyModel m, bool force, params (string, int)[] now) => Say(m, force, now, new (string, int)[0]);
    static string[] Say(ToyModel m, bool force, (string, int)[] now, (string, int)[] sent) =>
        m.Encode(now.ToDictionary(x => x.Item1, x => x.Item2), sent.ToDictionary(x => x.Item1, x => x.Item2), force)
            .Select(b => m.Brand == Brand.Joyhub ? BitConverter.ToString(b).Replace("-", "") : Encoding.ASCII.GetString(b)).ToArray();

    [Fact]
    public void JoyhubStrengthUsesTheLowestMovingValue()
    {
        // 02010300 with minimums 60, 35, 120: suction, vibration, thrusting
        var m = ToyModel.For(Brand.Joyhub, "j-vbarbie3S");
        Assert.True(m.Known);
        Assert.Equal(new[] { "c1", "c2", "c3" }, m.Funcs.Select(f => f.Id));
        Assert.Equal("c2", m.Funcs.Single(f => f.Main).Id);
        Assert.Equal(new[] { "A00300FF0000AA" }, Say(m, false, ("c2", 20)));
        Assert.Equal(new[] { "A003002E0000AA" }, Say(m, false, ("c2", 1))); // 35 + 220/20
        Assert.Equal("A003000000" + "00AA", Say(m, true).First());
        Assert.Empty(Say(m, false, new[] { ("c2", 5) }, new[] { ("c2", 5) }));
    }

    [Fact]
    public void EveryJoyhubModelCanBeBuiltAndStopped()
    {
        Assert.True(JoyhubModel.Names.Count() > 200);
        foreach (var name in JoyhubModel.Names)
        {
            var m = ToyModel.For(Brand.Joyhub, name);
            Assert.True(m.Funcs.Any(f => f.Main), name);
            Assert.Equal(m.Funcs.Length, m.Funcs.Select(f => f.Id).Distinct().Count());
            Assert.Equal(m.Funcs.Length, m.Funcs.Select(f => f.Label + f.No).Distinct().Count());
            Assert.All(m.Encode(new Dictionary<string, int>(), new Dictionary<string, int>(), true), b =>
            {
                Assert.InRange(b.Length, 2, 20);
                Assert.True(b[1] == 3 ? b.Skip(2).Take(4).All(x => x == 0) : b.Skip(2).All(x => x == 0), name);
            });
        }
    }

    [Fact]
    public void JoyhubSwitches()
    {
        var m = ToyModel.For(Brand.Joyhub, "J-None", new[] { "suck", "squeeze", "ripple", "depth", "heat", "light", "squirt", "inflate", "deflate" });
        Assert.False(m.Known);
        string One(string id, int v) => Say(m, false, (id, v)).Single();
        Assert.Equal("A007010003FF", One("suck", 3)); Assert.Equal("A00D000005FF", One("squeeze", 5));
        Assert.Equal("A025000002FF", One("ripple", 2)); Assert.Equal("A026010004FF", One("depth", 4));
        Assert.Equal("A004010001FF", One("heat", 1)); Assert.Equal("A014010001FF", One("light", 1)); Assert.Equal("A024010001FF", One("squirt", 1));
        Assert.Equal("A02801010000", One("inflate", 1)); Assert.Equal("A02801020000", One("deflate", 1));
        Assert.Equal(new[] { "A02801020000" }, Say(m, false, new[] { ("deflate", 1) }, new[] { ("inflate", 1) })); // no "off" in between
        m.Learn(new byte[] { 0xA0, 0x29, 0, 0, 0, 0 });
        Assert.Equal("A02901010000", One("inflate", 1));
        Assert.Equal(72, m.ReadBattery(new byte[] { 0xA0, 0, 0, 0, 1, 72 })); Assert.Null(m.ReadBattery(new byte[] { 0xA0, 0x29, 0, 0, 0, 0 }));
    }

    [Theory]
    [InlineData("B:11:0082059AD3BD;", "v", 10, "Vibrate:10;")] [InlineData("B:11:0082059AD3BD;", "p", 3, "Air:Level:3;")]
    [InlineData("P:36:0082059AD3BD;", "v2", 20, "Vibrate2:20;")] [InlineData("A:1:0082059AD3BD;", "r", 7, "Rotate:7;")]
    [InlineData("LVS-Z36", "v", 1, "Vibrate:1;")] [InlineData("CE:1:0082059AD3BD;", "r", 7, "Mply:0:0:7;")]
    [InlineData("EI:3:0082059AD3BD;", "f", 7, "Mply:0:0:7;")] [InlineData("EI:2:0082059AD3BD;", "v", 7, "Vibrate:7;")]
    [InlineData("BA:1:0082059AD3BD;", "mt", 9, "Mply:9:20;")] [InlineData("BA:1:0082059AD3BD;", "low", 90, "SetStroke:80:100;")]
    [InlineData("BA:1:0082059AD3BD;", "high", 10, "SetStroke:0:20;")] [InlineData("WD:1:0082059AD3BD;", "v2t", 5, "Vibrate2:5;")]
    public void LovenseCommands(string type, string id, int value, string expected)
    {
        var m = ToyModel.For(Brand.Lovense, type);
        Assert.True(m.Known);
        Assert.NotNull(m.Find(id));
        Assert.Equal(new[] { expected }, Say(m, false, (id, value)));
    }

    [Fact]
    public void LovenseStopsAndSettings()
    {
        Assert.Equal(new[] { "Mply:0:0;" }, Say(ToyModel.For(Brand.Lovense, "H:1:00;"), true));
        Assert.Equal(new[] { "Mply:0:20;" }, Say(ToyModel.For(Brand.Lovense, "BA:1:00;"), true)); // the stroke range is not touched
        Assert.Equal(new[] { "Vibrate:0;", "Air:Level:0;" }, Say(ToyModel.For(Brand.Lovense, "B:1:00;"), true));
        foreach (var s in LovenseModel.Symbols) Assert.Contains(ToyModel.For(Brand.Lovense, s + ":3:00;").Funcs, f => f.Main);
        var m = ToyModel.For(Brand.Lovense, "QQQ:1:00;", new[] { "r", "preset", "heat" });
        Assert.False(m.Known); Assert.Equal(new[] { "v" }, m.Funcs.Where(f => f.Main).Select(f => f.Id));
        foreach (var f in m.Catalog.Where(f => !f.Action)) // every function that can be added has a command
            Assert.Single(Say(ToyModel.For(Brand.Lovense, "QQQ:1:00;", new[] { f.Id }), false, (f.Id, 1)));
        Assert.Equal(85, m.ReadBattery(Encoding.ASCII.GetBytes("85;"))); Assert.Equal(64, m.ReadBattery(Encoding.ASCII.GetBytes("s64;")));
    }

    [Fact]
    public void AdvertisementsAreRecognised()
    {
        var none = new Guid[0];
        Assert.Equal(Brand.Joyhub, GattRadio.Recognise(1, "J-Viball", none, 0).Brand);
        Assert.Equal(Brand.Lovense, GattRadio.Recognise(1, "LVS-Z36", none, 0).Brand);
        Assert.Equal("LVS-Z", GattRadio.Recognise(1, "", new[] { new Guid("5a300001-0023-4bd4-bbd5-a6920e4c5653") }, 0).Name);
        Assert.Null(GattRadio.Recognise(1, "JBL Flip", new[] { new Guid("0000180f-0000-1000-8000-00805f9b34fb") }, 0));
    }

    [Fact]
    public void RhythmsStayInRange()
    {
        for (int m = 1; m <= Protocol.ModeCount; m++)
        {
            var v = Enumerable.Range(0, 60).Select(i => Rhythm.At(m, i * Rhythm.StepMs)).ToArray();
            Assert.All(v, x => Assert.InRange(x, 0, 10)); Assert.True(v.Distinct().Count() > 2);
        }
    }
}

public class ToyHubTests
{
    sealed class Rig : IDisposable
    {
        public readonly FakeDriver Home = new FakeDriver(); public readonly FakeRadio Radio = new FakeRadio();
        public readonly Engine Engine; public readonly ToyHub Hub;
        public Rig(string type = null)
        {
            if (type != null) Radio.Type = type;
            var s = new SwitchDriver(Home); Engine = new Engine(s); Hub = new ToyHub(Engine, s, Radio);
        }
        public FakeRadio.Wire Connect() { Hub.Scan(); Assert.True(Hub.Connect(7)); return Radio.Wires.Last(); }
        public void Dispose() { Hub.Dispose(); Engine.Dispose(); }
    }

    /// <summary>The promise to Love Spouse users: with the switch in between, the same bytes go out in the same order.</summary>
    [Fact]
    public void LoveSpouseOutputIsIdenticalWithAndWithoutTheSwitch()
    {
        int[] Play(Func<IDriver, IDriver> wrap)
        {
            var d = new FakeDriver();
            using (var e = new Engine(wrap(d)))
            {
                void Settle(int ms) => Thread.Sleep(ms);
                e.SetLevel(4, "local"); Settle(150); e.SetLevel(10, "local"); Settle(150); e.SetMode(3, "local"); Settle(1300);
                e.SetChannel(2); Settle(1900); e.SetMode(9, "local"); Settle(200); e.Stop(); Settle(1900);
                e.SetLimit(3); e.Play(Make.Pattern("a", "8-200ms\nM2-200ms\n1-200ms"), "local"); Settle(500); e.Pulse(Output.Level(9), 200); Settle(100); e.Stop(); Settle(1900);
            }
            return d.Codes;
        }
        int[] plain = null, wired = null;
        var a = new Thread(() => plain = Play(d => d)); var b = new Thread(() => wired = Play(d => new SwitchDriver(d)));
        a.Start(); b.Start(); a.Join(); b.Join();
        Assert.True(plain.Length > 12);
        Assert.Equal(plain, wired);
    }

    [Fact]
    public void AConnectedToyFollowsStrengthRhythmAndStop()
    {
        using (var r = new Rig())
        {
            var w = r.Connect();
            Assert.Equal("Max", r.Hub.Model.Title);
            r.Engine.SetLevel(5, "local"); Assert.True(w.WaitFor("Vibrate:10;"));
            r.Engine.SetLevel(10, "local"); Assert.True(w.WaitFor("Vibrate:20;")); // its Love Spouse byte is 0x20, out of line with the others
            r.Engine.SetMode(1, "local"); Assert.True(w.WaitFor("Vibrate:16;")); Assert.True(w.WaitFor("Vibrate:6;"));
            int n = w.Said.Length; r.Engine.Stop(); Assert.True(w.WaitFor("Vibrate:0;", after: n));
            Thread.Sleep(300); var end = w.Said.Skip(n).ToArray();
            Assert.Equal("Vibrate:0;", end.Last(x => x.StartsWith("Vibrate")));
            Assert.DoesNotContain(end.SkipWhile(x => x != "Vibrate:0;"), x => x.StartsWith("Vibrate") && x != "Vibrate:0;");
            Assert.True(end.Count(x => x == "Vibrate:0;") >= 3); // repeated, nothing confirms a write
            Assert.DoesNotContain(r.Home.Codes, c => c > 0); // and nothing for Love Spouse toys nearby
        }
    }

    [Fact]
    public void OtherFunctionsNeedAYesAndEndWithStop()
    {
        using (var r = new Rig())
        {
            var w = r.Connect();
            Assert.False(r.Hub.Set("p", 2, "local"));
            r.Hub.SetExtras(true);
            Assert.True(r.Hub.Set("p", 2, "local")); Assert.True(w.WaitFor("Air:Level:2;"));
            int n = w.Said.Length; r.Engine.Stop(); Assert.True(w.WaitFor("Air:Level:0;", after: n));
            r.Engine.SetLimit(5); r.Hub.Set("p", 3, "local"); Assert.True(w.WaitFor("Air:Level:1;"));
            n = w.Said.Length; r.Hub.SetExtras(false); Assert.True(w.WaitFor("Air:Level:0;", after: n));
        }
    }

    [Fact]
    public void AToyWithoutVibrationWaitsForTheYes()
    {
        using (var r = new Rig("H:1:00;"))
        {
            var w = r.Connect();
            r.Engine.SetLevel(5, "local"); Thread.Sleep(300);
            Assert.DoesNotContain("Mply:10:20;", w.Said);
            r.Hub.SetExtras(true); Assert.True(w.WaitFor("Mply:10:20;"));
        }
    }

    [Fact]
    public void NothingStartsByItselfAfterReconnecting()
    {
        using (var r = new Rig())
        {
            var w = r.Connect();
            r.Engine.SetLevel(5, "local"); Assert.True(w.WaitFor("Vibrate:10;"));
            w.Drop();
            Assert.True(SpinWait.SpinUntil(() => r.Engine.State.Output.Kind == OutputKind.Off, 1000));
            r.Engine.SetLevel(7, "local");
            Assert.True(SpinWait.SpinUntil(() => r.Radio.Wires.Count == 2 && r.Hub.Model != null, 6000));
            Assert.True(r.Radio.Wires[1].WaitFor("Vibrate:0;")); Thread.Sleep(300);
            Assert.DoesNotContain(r.Radio.Wires[1].Said, x => x.StartsWith("Vibrate") && x != "Vibrate:0;");
            r.Engine.SetLevel(2, "local"); Assert.True(r.Radio.Wires[1].WaitFor("Vibrate:4;"));
        }
    }

    [Fact]
    public void SwitchingStopsBothSides()
    {
        using (var r = new Rig())
        {
            r.Engine.SetLevel(6, "local"); Assert.True(r.Home.WaitFor(0x16));
            r.Radio.OpenMs = 400;
            var moving = new Thread(() => { Thread.Sleep(1700); r.Engine.SetLevel(9, "local"); }); moving.Start(); // impatient, while connecting
            var w = r.Connect(); moving.Join();
            Assert.Equal(-1, r.Home.Codes.Last()); Assert.Contains(0x00, r.Home.Codes); Assert.DoesNotContain(0x19, r.Home.Codes);
            r.Engine.SetLevel(3, "local"); Assert.True(w.WaitFor("Vibrate:6;"));
            int n = w.Said.Length, h = r.Home.Codes.Length;
            r.Hub.UseLoveSpouse();
            Assert.Contains("Vibrate:0;", w.Said.Skip(n)); Assert.True(w.Gone);
            r.Engine.SetLevel(2, "local"); Assert.True(r.Home.WaitFor(0x12, after: h));
        }
    }

    [Fact]
    public void AFailedConnectionLeavesLoveSpouseUsable()
    {
        using (var r = new Rig())
        {
            r.Radio.Refuse = true; r.Hub.Scan(); Assert.False(r.Hub.Connect(7)); Assert.Null(r.Hub.Model);
            r.Engine.SetLevel(4, "local"); Assert.True(r.Home.WaitFor(0x14));
        }
    }

    [Fact]
    public void ClosingStopsTheToy()
    {
        var r = new Rig(); var w = r.Connect(); r.Hub.SetExtras(true); r.Hub.Set("p", 3, "local"); Assert.True(w.WaitFor("Air:Level:3;"));
        r.Dispose(); Assert.Equal("Air:Level:0;", w.Said.Last(x => x.StartsWith("Air"))); Assert.True(w.Gone);
    }

    [Fact]
    public void FunctionsCanBeAddedByHand()
    {
        using (var r = new Rig("QQQ:1:00;"))
        {
            var w = r.Connect(); Assert.Null(r.Hub.Model.Find("r"));
            r.Hub.Customise("r", true); r.Hub.SetExtras(true);
            Assert.True(r.Hub.Set("r", 12, "local")); Assert.True(w.WaitFor("Rotate:12;"));
            r.Hub.UseLoveSpouse(); r.Connect(); Assert.NotNull(r.Hub.Model.Find("r"));
            r.Hub.Customise("r", false); Assert.Null(r.Hub.Model.Find("r"));
        }
    }

    [Fact]
    public void GuestsNeedPermissionAndTheLockTakesItBack()
    {
        using (var r = new Rig())
        {
            var w = r.Connect();
            var s = new RemoteSession(r.Engine, Make.Store(), TimeSpan.FromMinutes(30), 5, false) { Toys = r.Hub };
            object reply = null;
            void Do(string a, string id = null, int v = 0) => s.Handle(new Dictionary<string, object> { ["a"] = a, ["id"] = id, ["v"] = v, ["client"] = "me", ["name"] = "x" }, out reply);
            Do("join"); r.Hub.SetExtras(true);
            Do("part", "p", 3); Assert.Empty(r.Engine.Parts);
            s.Change(5, false, true); Do("part", "p", 3); Assert.Equal(1, r.Engine.Parts["p"]); Assert.Equal("x", s.PlayerName);
            Do("part", "off"); Assert.DoesNotContain("PowerOff;", w.Said);
            s.Change(5, false, false); Assert.Empty(r.Engine.Parts);
            s.Change(5, false, true); Do("part", "p", 3); Assert.True(s.Lock(5)); Assert.Empty(r.Engine.Parts);
            Do("part", "p", 3); Assert.Empty(r.Engine.Parts);
            Do("level", v: 9); Assert.True(w.WaitFor("Vibrate:10;"));
            s.Pause(); Assert.Equal(Output.Off, r.Engine.State.Output);
        }
    }

    [Fact]
    public async System.Threading.Tasks.Task TheApiReachesSingleFunctions()
    {
        using (var r = new Rig())
        using (new LocalApi(r.Engine, Make.Store(), "127.0.0.1", 45874) { Toys = r.Hub })
        using (var http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:45874/API/") })
        {
            async System.Threading.Tasks.Task<int> Get(string p) => (int)(await http.GetAsync(p)).StatusCode;
            Assert.Equal(200, await Get("parts")); Assert.Equal(404, await Get("part/v/3"));
            var w = r.Connect();
            Assert.Equal(200, await Get("part/v/3")); Assert.True(w.WaitFor("Vibrate:3;"));
            Assert.Equal(409, await Get("part/p/3")); Assert.Equal(404, await Get("part/zz/3")); Assert.Equal(400, await Get("part/v/x")); Assert.Equal(400, await Get("part/v"));
            Assert.Contains("\"id\":\"p\"", await http.GetStringAsync("parts"));
            int n = w.Said.Length; Assert.Equal(200, await Get("stop")); Assert.True(w.WaitFor("Vibrate:0;", after: n));
        }
    }
}
