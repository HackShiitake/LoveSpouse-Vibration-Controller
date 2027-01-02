using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using HapticDeck;
using Xunit;

public class AutomationTests
{
    /// <summary>Several devices at once, each told apart by its address.</summary>
    internal sealed class Shelf : IRadio
    {
        public readonly Dictionary<ulong, FakeRadio.Wire> Wires = new Dictionary<ulong, FakeRadio.Wire>();
        readonly Found[] _all;
        public Shelf(params string[] names) { _all = names.Select((n, i) => GattRadio.Recognise((ulong)i + 1, n, new Guid[0], 0)).ToArray(); }
        public void Scan(Action<Found> found) { foreach (var f in _all) found(f); }
        public void StopScan() { }
        public IWire Open(Found toy) { var w = new FakeRadio.Wire { Binary = true }; lock (Wires) Wires[toy.Address] = w; return w; }
    }

    internal sealed class Room : IDisposable
    {
        public readonly FakeDriver Air = new FakeDriver(); public readonly Engine Engine; public readonly ToyHub Main; public readonly Rack Rack; public readonly Automation Auto; public readonly Shelf Shelf;
        public Room(string file = null, params string[] names)
        {
            var s = new SwitchDriver(Air); Engine = new Engine(s); Shelf = new Shelf(names);
            Main = new ToyHub(Engine, s, Shelf); Rack = new Rack(Main, Shelf); Auto = new Automation(Engine, Main, Rack, Make.Store(), file);
            for (int i = 1; i <= names.Length; i++) { Rack.Scan(); Assert.True(Rack.Add((ulong)i)); }
        }
        public Engine Of(int id) => Rack.Find(id.ToString()).Engine;
        public void Hear(ulong id, params byte[] data) => Shelf.Wires[id].Hear(data);
        public void Press(bool down) => Hear(1, 0xD0, 1, 0, (byte)(down ? 1 : 0), 10, 0, 0, 64, 30);
        public void Kpa(double v) { int n = (int)(v * 100); Hear(1, 0xD0, 1, 0, 0, 0, 0, 0, 0, (byte)n, (byte)(n >> 8), 0, 0); }
        public int Level => Engine.State.Output.Value;
        public void Run(string json, string id = "p") { Save(json, id); Assert.True(Auto.Start(id), Json.Write(Auto.State)); }
        public void Save(string json, string id = "p") => Assert.True(Auto.Save(Json.Read("{\"id\":\"" + id + "\",\"name\":\"x\",\"blocks\":[" + json.Replace('\'', '"') + "]}")));
        public bool Ends(int ms = 3000) => SpinWait.SpinUntil(() => !Auto.Running("p"), ms);
        public void Dispose() { Auto.Dispose(); Rack.Dispose(); Main.Dispose(); Engine.Dispose(); }
    }
    static bool Soon(Func<bool> f, int ms = 2000) => SpinWait.SpinUntil(f, ms);
    const string Pressed = "'if':{'c':'sense','d':'1','s':'btn','op':'on'}";

    [Fact]
    public void StepsInOrderAndRestsAtTheEnd()
    {
        using (var r = new Room())
        {
            var seen = new List<int>(); r.Engine.Changed += () => { lock (seen) { int v = r.Engine.State.Output.Value; if (seen.LastOrDefault() != v) seen.Add(v); } };
            var c = Stopwatch.StartNew();
            r.Run("{'t':'repeat','v':2,'body':[{'t':'level','d':'main','v':3},{'t':'wait','v':0.3},{'t':'level','d':'main','v':7},{'t':'wait','v':0.3}]}");
            Assert.True(r.Ends()); Assert.InRange(c.ElapsedMilliseconds, 1150, 1900);
            lock (seen) Assert.Equal(new[] { 3, 7, 3, 7, 0 }, seen);
        }
    }

    [Fact]
    public void LoopsUntilTheSensorAnswersAndLeavesInTheMiddleOfAWait()
    {
        using (var r = new Room(null, "47L120300"))
        {
            Assert.True(Soon(() => r.Shelf.Wires[1].Said.Any(x => x.StartsWith("50-01-D0-01"))));
            r.Press(false);
            r.Run("{'t':'loop'," + Pressed + ",'body':[{'t':'level','d':'main','v':4},{'t':'wait','v':60}]},{'t':'level','d':'main','v':9},{'t':'wait','v':60}");
            Assert.True(Soon(() => r.Level == 4)); Thread.Sleep(300); Assert.Equal(4, r.Level);
            r.Press(true); Assert.True(Soon(() => r.Level == 9, 500));
            r.Auto.Stop("p"); Assert.True(r.Ends(1000)); Assert.Equal(0, r.Level);
        }
    }

    [Fact]
    public void PressureSetsTheStrengthOfAnotherDevice()
    {
        using (var r = new Room(null, "47L124000", "47L127000"))
        {
            r.Kpa(10);
            r.Run("{'t':'forever','body':[{'t':'follow','sd':'1','s':'kpa','lo':10,'hi':30,'d':'2','a':0,'b':10},{'t':'wait','v':0.05}]}");
            r.Kpa(20); Assert.True(Soon(() => r.Of(2).State.Output.Value == 5));
            r.Kpa(99); Assert.True(Soon(() => r.Of(2).State.Output.Value == 10)); Assert.Equal(0, r.Level);
            Assert.True(Soon(() => r.Shelf.Wires[2].Said.Any(x => x.StartsWith("B3-C8-C8"))));
            r.Shelf.Wires[1].Drop(); // without its sensor it would go on blindly
            Assert.True(r.Ends(1500)); Assert.Equal(0, r.Of(2).State.Output.Value); Assert.Contains("Civet", Json.Write(r.Auto.State));
        }
    }

    [Fact]
    public void TwoDevicesAtOnceAndStopEndsEverything()
    {
        using (var r = new Room(null, "47L127000", "47L129000"))
        {
            r.Run("{'t':'both','body':[{'t':'level','d':'1','v':3},{'t':'wait','v':60}],'other':[{'t':'level','d':'2','v':8},{'t':'wait','v':60}]}");
            Assert.True(Soon(() => r.Of(1).State.Output.Value == 3 && r.Of(2).State.Output.Value == 8));
            r.Of(2).Stop(); // a stop of one device by hand ends the program, and so the other
            Assert.True(r.Ends(1000)); Assert.Equal(0, r.Of(1).State.Output.Value);
            r.Run("{'t':'forever','body':[{'t':'level','d':'main','v':5}]}"); Assert.True(Soon(() => r.Level == 5));
            r.Engine.Stop(); Assert.True(r.Ends(1000)); Thread.Sleep(200); Assert.Equal(0, r.Level);
        }
    }

    [Fact]
    public void ConditionsVariablesAndCalls()
    {
        using (var r = new Room(null, "47L120300"))
        {
            r.Press(false);
            r.Save("{'t':'add','n':'A','v':1}", "q");
            r.Run("{'t':'repeat','v':4,'body':[{'t':'run','p':'q'}]},{'t':'if','if':{'c':'var','n':'A','op':'eq','v':4},'body':[{'t':'level','d':'main','v':6}],'other':[{'t':'level','d':'main','v':1}]},{'t':'until','most':0.4," + Pressed + "},{'t':'until','most':0,'if':{'c':'sense','d':'1','s':'z','op':'chg','v':20}}");
            Assert.True(Soon(() => r.Level == 6)); Thread.Sleep(700); Assert.True(r.Auto.Running("p"));
            r.Hear(1, 0xD0, 1, 0, 0, 0, 0, 0, 50, 0); Thread.Sleep(150); Assert.True(r.Auto.Running("p")); // 14 is not enough
            r.Hear(1, 0xD0, 1, 0, 0, 0, 0, 0, 30, 0); Assert.True(r.Ends(1000));
            r.Save("{'t':'run','p':'p'}"); Assert.True(r.Auto.Start("p")); Assert.True(r.Ends()); Assert.Contains("p", ((Dictionary<string, string>)r.Auto.State.GetType().GetProperty("errors").GetValue(r.Auto.State)).Keys);
        }
    }

    [Fact]
    public void ElectricityNeedsItsUnlockingHereToo()
    {
        using (var r = new Room(null, "47L121000"))
        {
            int Peak() => r.Shelf.Wires[1].Said.Where(x => x.StartsWith("B0")).Max(x => Convert.ToByte(x.Split('-')[11], 16));
            r.Run("{'t':'level','d':'1','v':10},{'t':'wait','v':5}"); Assert.True(r.Ends(1000)); Assert.Equal(0, Peak());
            var hub = r.Rack.Find("1").Hub; hub.SetElectric(true); Assert.True(hub.Electric);
            r.Run("{'t':'part','d':'1','f':'a','v':50},{'t':'wait','v':5}"); Assert.True(r.Ends(1000)); Assert.False(r.Of(1).Parts.ContainsKey("a")); // never the strength of a channel
            r.Run("{'t':'level','d':'1','v':10},{'t':'wait','v':5}"); Assert.True(Soon(() => Peak() == 100)); Assert.Equal(0, r.Shelf.Wires[1].Said.Where(x => x.StartsWith("B0")).Max(x => Convert.ToByte(x.Split('-')[2], 16)));
        }
    }

    [Fact]
    public void RefusesWhatCannotRun()
    {
        using (var r = new Room())
        {
            r.Save("{'t':'level','d':'77','v':5}"); Assert.False(r.Auto.Start("p")); Assert.False(r.Auto.Start("nobody"));
            string deep = ""; for (int i = 0; i < 30; i++) deep += "{\"t\":\"forever\",\"body\":["; for (int i = 0; i < 30; i++) deep += "]}";
            Assert.False(r.Auto.Save(Json.Read("{\"id\":\"d\",\"blocks\":[" + deep + "]}")));
            r.Run("{'t':'forever','body':[]}"); var cpu = Process.GetCurrentProcess().TotalProcessorTime; Thread.Sleep(500); Assert.True((Process.GetCurrentProcess().TotalProcessorTime - cpu).TotalMilliseconds < 400);
        }
    }

    [Fact]
    public void KeepsProgramsAndDevices()
    {
        string dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir); string file = Path.Combine(dir, "p.json"), devices = Path.Combine(dir, "d.json");
        try
        {
            using (var r = new Room(file)) { r.Save("{'t':'wait','v':0.5,'k':'あ'}"); r.Save("{'t':'end'}"); }
            using (var r = new Room(file)) { Assert.Single(r.Auto.Programs); Assert.Contains("end", Json.Write(r.Auto.Programs)); r.Auto.Delete("p"); Assert.Empty(r.Auto.Programs); }
            var s = new SwitchDriver(new FakeDriver());
            using (var e = new Engine(s)) using (var hub = new ToyHub(e, s, new Shelf()))
            {
                using (var rack = new Rack(hub, new Shelf("47L124000"), devices)) { rack.Scan(); Assert.True(rack.Add(1)); }
                using (var rack = new Rack(hub, new Shelf("47L124000"), devices)) { Assert.Null(rack.Find("1").Hub.Model); Assert.True(rack.Connect("1")); rack.Remove("1"); Assert.Empty(rack.Units); }
            }
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Sensors()
    {
        var civet = ToyModel.For(Brand.Sensor, "47L124000"); civet.Learn(new byte[] { 0xD0, 1, 0, 0, 0, 0, 0, 0, 0xC4, 0x09, 0, 0 }); Assert.Equal(25, civet.Senses[0].Value);
        Assert.Equal("50-01-D0-64-00-00-00-00-00-00-00-00-00-00-00-00-00", BitConverter.ToString(civet.Hello.Single().Data));
        var paw = ToyModel.For(Brand.Sensor, "47L120300"); Assert.Equal(44, paw.ReadBattery(new byte[] { 0x51, 0, 0, 44 }));
        var box = ToyModel.For(Brand.Sensor, "47L128000"); Assert.Empty(box.Hello); box.Learn(new byte[] { 9 }); Assert.Equal(1, box.Senses[0].Value); // nothing is ever written to a lock we do not know
        var pad = ToyModel.For(Brand.DgLab, "47L127000"); pad.Learn(new byte[] { 0xD0, 1, 0x20, 0x01, 0xFE, 0xFF, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0 });
        Assert.Equal(new[] { "SEL1", "A" }, pad.Senses.Where(s => s.Switch && s.Value == 1).Select(s => s.Tag)); Assert.Equal(-2, pad.Senses.First(s => s.Id == "aX").Value);
        foreach (var x in new[] { "47L120100", "47L120300", "47L120500", "47L124000", "47L128000" }) Assert.Equal(Brand.Sensor, GattRadio.Recognise(1, x, new Guid[0], 0).Brand);
    }
}
