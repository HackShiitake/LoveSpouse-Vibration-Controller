using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using LoveSpouse;
using Xunit;

public class ShockTests
{
    static Dictionary<string, int> Map(params (string, int)[] x) => x.ToDictionary(p => p.Item1, p => p.Item2);
    static byte[][] Tick(ToyModel m, bool stopping, params (string, int)[] now) { var c = new List<Cmd>(); m.Tick(Map(now), stopping, false, c); return c.Select(x => x.Data).ToArray(); }
    static string[] Text(byte[][] b) => b.Select(Encoding.UTF8.GetString).ToArray();

    [Fact]
    public void CoyoteRisesSlowlyAndFallsAtOnce()
    {
        var m = ToyModel.For(Brand.Coyote, "47L121000");
        var first = Tick(m, false).Single();
        Assert.Equal(20, first.Length); Assert.Equal(new byte[] { 0xB0, 0x1F, 0, 0 }, first.Take(4)); // says 0 outright, whatever it was before
        Tick(m, false);
        int last = 0, wave = 0;
        for (int i = 1; i <= 30; i++)
        {
            var b = Tick(m, false, ("wave", 20), ("a", 100)).Single();
            Assert.InRange(b[2] - last, 0, 1); last = b[2]; Assert.Equal(0, b[3]); // a slip of the slider cannot jump
            Assert.InRange(b[11] - wave, 0, 25); wave = b[11]; Assert.True(b[8] <= b[11]);
        }
        Assert.Equal(30, last); Assert.Equal(100, wave);
        var down = Tick(m, false, ("wave", 20), ("a", 5)).Single(); Assert.Equal(5, down[2]); Assert.Equal(0x0C, down[1] & 0x0F);
        var stop = Tick(m, true, ("wave", 20), ("a", 5)).Single(); Assert.All(stop.Skip(8).Take(4).Concat(stop.Skip(16)), x => Assert.Equal(0, x));
        for (int i = 0; i < 20; i++) Tick(m, false, ("a", 5));
        Assert.Empty(Tick(m, false, ("a", 5))); // nothing to say at rest
    }

    [Fact]
    public void TheWheelOnTheDeviceWins()
    {
        var m = ToyModel.For(Brand.Coyote, "47L121000");
        for (int i = 0; i < 40; i++) Tick(m, false, ("wave", 20), ("a", 20));
        m.Learn(new byte[] { 0xB1, 0, 3, 0 });
        for (int i = 0; i < 5; i++) Assert.Equal(0, Tick(m, false, ("wave", 20), ("a", 20)).Single()[1]); // leaves it alone
        Assert.Equal(4, Tick(m, false, ("wave", 20), ("a", 21)).Single()[2]); // and goes on from there
    }

    [Fact]
    public void TheOlderCoyoteRisesSlowlyToo()
    {
        var m = ToyModel.For(Brand.Coyote, "D-LAB ESTIM01");
        Assert.Equal(new byte[] { 0x0A, 0xD0, 0x07 }, m.Hello.Single().Data); Assert.Equal(3, m.Hello.Single().Port);
        List<Cmd> Go(bool stop, params (string, int)[] now) { var c = new List<Cmd>(); m.Tick(Map(now), stop, false, c); return c; }
        int Value(Cmd c) => c.Data[0] | c.Data[1] << 8 | c.Data[2] << 16;
        Assert.Equal(0, Value(Go(false).Single(c => c.Port == 0))); // says 0 outright
        int last = 0, wave = 0;
        for (int i = 1; i <= 30; i++)
        {
            var c = Go(false, ("wave", 20), ("a", 100), ("hz", 100));
            int power = Value(c.Single(x => x.Port == 0)), a = power >> 11, w = Value(c.Single(x => x.Port == 1));
            Assert.InRange(a - last, 0, 10); last = a; Assert.Equal(0, power & 2047);
            Assert.InRange((w >> 15) - wave, 0, 5); wave = w >> 15; Assert.Equal(1, w & 31); Assert.Equal(9, w >> 5 & 1023); // 10 ms in all
            Assert.Equal(w, Value(c.Single(x => x.Port == 2)));
        }
        Assert.Equal(300, last); Assert.Equal(20, wave);
        for (int i = 0; i < 80; i++) Go(false, ("wave", 20), ("a", 100));
        m.Learn(new byte[] { 0, 0x50, 0 }); // the wheel: A at 1
        Assert.DoesNotContain(Go(false, ("wave", 20), ("a", 100)), c => c.Port == 0);
        Assert.Equal(20, Value(Go(false, ("wave", 20), ("a", 99)).Single(c => c.Port == 0)) >> 11);
        Assert.All(Go(true, ("wave", 20), ("a", 99)).Where(c => c.Port > 0), c => Assert.Equal(0, Value(c) >> 15));
        for (int i = 0; i < 110; i++) Go(false, ("a", 99));
        Assert.Empty(Go(false, ("a", 99)));
    }

    [Fact]
    public void TheOlderCoyoteNeedsTheSameUnlocking()
    {
        using (var r = new Rig("D-LAB ESTIM01", Brand.Coyote))
        {
            Assert.True(r.Wire.WaitFor("3>0A-D0-07")); Assert.Equal("3>0A-D0-07", r.Wire.Said[0]);
            r.Hub.SetExtras(true); Assert.False(r.Hub.Set("a", 50, "local")); r.Engine.SetLevel(10, "local"); Thread.Sleep(500);
            var b = r.Wire.Said.Skip(1).Where(x => !x.StartsWith("3>")).Select(x => Rig.Hex(x.Substring(x.IndexOf('>') + 1))).ToArray();
            Assert.NotEmpty(b); Assert.All(b.Where(x => x.Length == 3), x => Assert.Equal(0, (x[0] | x[1] << 8 | x[2] << 16) >> 15));
            r.Engine.Stop(); r.Hub.SetElectric(true); Assert.True(r.Hub.Set("a", 3, "local")); r.Engine.SetLevel(10, "local"); Thread.Sleep(700);
            Assert.Contains("00-F0-00", r.Wire.Said); Assert.Contains(r.Wire.Said, x => x.StartsWith("1>") && Rig.Hex(x.Substring(2))[2] == 0x0A);
        }
    }

    [Fact]
    public void LinxNeedsItsNumber()
    {
        var m = ToyModel.For(Brand.Linx, "Linx 01");
        Assert.Null(m.Serial("12345")); Assert.Null(m.Serial("12345\"7")); Assert.Empty(Tick(m, false, ("wave", 20), ("a", 20)));
        Assert.Equal("{\"connect\":1234567}", Encoding.UTF8.GetString(m.Serial("1234567")));
        m.Learn(Encoding.UTF8.GetBytes("{\"result\":\"fail\",\"last_command\":\"connect\"}")); Assert.Equal("no", m.SerialState);
        m.Serial("1234567"); m.Learn(Encoding.UTF8.GetBytes("{\"result\":\"pa")); m.Learn(Encoding.UTF8.GetBytes("ss\",\"last_command\":\"connect\"}")); Assert.Equal("ok", m.SerialState);
        var start = Text(Tick(m, false, ("wave", 20), ("a", 20)));
        Assert.Contains("flick", start[0]); Assert.Contains("\"freq\":50", start[1]); Assert.Contains("\"stream_pw\":20,", start[2]);
        Assert.Contains("{\"channel\":1,\"amp\":1}", start); Assert.Contains("{\"channel\":2,\"amp\":0}", start);
        Assert.Contains("\"stream_pw\":52,", Text(Tick(m, false, ("wave", 20), ("a", 20)))[0]);
        Assert.Equal(new[] { "{\"mode\":\"menu\"}" }, Text(Tick(m, true, ("wave", 20), ("a", 20))));
        Assert.Contains("{\"channel\":1,\"amp\":1}", Text(Tick(m, false, ("wave", 20), ("a", 20)))); // from the bottom again
        m.Learn(Encoding.UTF8.GetBytes("{\"info\":{\"battery\":64,\"lim_1\":10}}")); Assert.Equal(64, m.ReadBattery(new byte[0]));
    }

    sealed class Rig : IDisposable
    {
        public readonly Engine Engine; public readonly ToyHub Hub; public readonly FakeRadio Radio;
        public FakeRadio.Wire Wire => Radio.Wires.Last();
        public Rig(string name, Brand brand)
        {
            var s = new SwitchDriver(new FakeDriver()); Engine = new Engine(s); Hub = new ToyHub(Engine, s, Radio = new FakeRadio { Name = name, Brand = brand });
            Hub.Scan(); Assert.True(Hub.Connect(7));
        }
        public static byte[] Hex(string s) => s.Split('-').Select(x => Convert.ToByte(x, 16)).ToArray();
        /// <summary>The strongest strength and wave in what was said.</summary>
        public (int, int) Peak(int after = 0) { var b = Wire.Said.Skip(after).Where(x => x.StartsWith("B0")).Select(Hex).ToArray(); return (b.Max(x => Math.Max(x[2], x[3])), b.Max(x => x[11])); }
        public void Dispose() { Hub.Dispose(); Engine.Dispose(); }
    }

    [Fact]
    public void NothingComesOutBeforeItIsUnlocked()
    {
        using (var r = new Rig("47L121000", Brand.Coyote))
        {
            r.Hub.SetExtras(true); // the ordinary yes is not enough
            Assert.False(r.Hub.Set("a", 50, "local")); r.Engine.SetLevel(10, "local"); Thread.Sleep(700);
            Assert.Equal((0, 0), r.Peak());
            r.Hub.SetElectric(true); Thread.Sleep(300); Assert.Equal((0, 0), r.Peak()); // what was running does not come through
            Assert.False(r.Hub.Set("a", 50, "api")); Assert.False(r.Hub.Set("a", 50, "remote"));
            Assert.True(r.Hub.Set("a", 5, "local")); r.Engine.SetLevel(10, "local"); Thread.Sleep(1200);
            Assert.Equal((5, 100), r.Peak());
            int n = r.Wire.Said.Length; r.Hub.SetElectric(false); Thread.Sleep(500);
            Assert.Equal((0, 0), r.Peak(n + 1)); Assert.False(r.Hub.Set("a", 5, "local"));
        }
    }

    [Fact]
    public void AnEvenBeatWithoutGaps()
    {
        using (var r = new Rig("47L121000", Brand.Coyote))
        {
            r.Hub.SetElectric(true); r.Hub.Set("a", 3, "local"); r.Engine.SetLevel(5, "local"); Thread.Sleep(400);
            int n = r.Wire.Said.Length; Thread.Sleep(3000); Assert.InRange(r.Wire.Said.Length - n, 28, 32);
        }
    }

    [Fact]
    public void ANewConnectionIsLockedAgainAndALostOneStartsFromZero()
    {
        using (var r = new Rig("47L121000", Brand.Coyote))
        {
            r.Hub.SetElectric(true); r.Hub.Set("a", 5, "local"); r.Engine.SetLevel(10, "local"); Thread.Sleep(900);
            r.Wire.Drop(); Assert.True(SpinWait.SpinUntil(() => r.Radio.Wires.Count == 2 && r.Hub.Model != null, 6000));
            r.Engine.SetLevel(10, "local"); Thread.Sleep(600); Assert.Equal(0, r.Peak().Item1);
            var w = r.Wire; r.Hub.UseLoveSpouse(); Assert.Equal("00-00", w.Said.Last().Substring(6, 5));
            r.Hub.Scan(); Assert.True(r.Hub.Connect(7)); Assert.False(r.Hub.Electric);
        }
    }

    [Fact]
    public void GuestsNeverSetTheChannelsAndTheStopLockTurnsItOff()
    {
        using (var r = new Rig("47L121000", Brand.Coyote))
        {
            var s = new RemoteSession(r.Engine, Make.Store(), TimeSpan.FromMinutes(30), 10, false) { Toys = r.Hub }; object reply;
            void Do(string a, string id = null, int v = 0) => s.Handle(new Dictionary<string, object> { ["a"] = a, ["id"] = id, ["v"] = v, ["client"] = "me", ["name"] = "x" }, out reply);
            Do("join"); r.Hub.SetElectric(true); r.Hub.Set("a", 5, "local");
            Do("level", v: 9); Thread.Sleep(400); Assert.Equal(0, r.Peak().Item2); // the host has not allowed it
            s.Change(10, false, true); Do("part", "a", 90); Assert.Equal(5, r.Engine.Parts["a"]);
            Do("level", v: 9); Thread.Sleep(900); Assert.True(r.Peak().Item2 > 50);
            Assert.True(s.Lock(5)); Assert.False(r.Hub.Electric); Thread.Sleep(300);
            int n = r.Wire.Said.Length; Do("level", v: 9); Thread.Sleep(400); Assert.True(r.Wire.Said.Length == n || r.Peak(n) == (0, 0));
        }
    }

    /// <summary>No listed vibrator has one today, but the Joyhub tables reserve a number for it.</summary>
    [Fact]
    public void AnElectricFunctionOfAnyToyNeedsTheSame()
    {
        var m = ToyModel.For(Brand.Joyhub, "j-vbarbie3S"); m.Find("c1").Electric = true;
        var set = Map(("c1", 5), ("c3", 5));
        Assert.Equal(0, ToyDriver.Mix(m, 0, set, true)["c1"]); Assert.Equal(5, ToyDriver.Mix(m, 0, set, true)["c3"]);
        Assert.Equal(5, ToyDriver.Mix(m, 0, set, false, true)["c1"]); Assert.Equal(0, ToyDriver.Mix(m, 0, set, false, true)["c3"]);
    }

    [Fact]
    public void Names()
    {
        Assert.Equal(Brand.Coyote, GattRadio.Recognise(1, "47L121000", new Guid[0], 0).Brand);
        Assert.Equal(Brand.Coyote, GattRadio.Recognise(1, "D-LAB ESTIM01", new Guid[0], 0).Brand);
        Assert.Equal(Brand.Linx, GattRadio.Recognise(1, "Linx 07", new Guid[0], 0).Brand); Assert.Null(GattRadio.Recognise(1, "Linx Speaker", new Guid[0], 0));
    }
}
