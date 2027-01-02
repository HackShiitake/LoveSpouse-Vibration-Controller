using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using HapticDeck;
using Xunit;

public class TableToyModelTests
{
    static Dictionary<string, int> Map(params (string, int)[] x) => x.ToDictionary(p => p.Item1, p => p.Item2);
    static string[] Say(ToyModel m, bool force, params (string, int)[] now) => m.Commands(Map(now), Map(), force).Select(c => (c.Port > 0 ? c.Port + ">" : "") + BitConverter.ToString(c.Data)).ToArray();
    static ToyModel Named(string name) => ToyModel.For(TableModel.BrandOf(name).Value, name);

    /// <summary>Packets from the makers' apps and from the test data of the public Buttplug project.</summary>
    [Theory]
    [InlineData("Chorus", "v1", 13, "0F-03-00-13-00-01-00-00")] // 19 of 30
    [InlineData("Vector", "v1", 1, "0F-03-00-03-04-01-00-00")] [InlineData("Vector", "v2", 1, "0F-03-00-04-03-02-00-00")]
    [InlineData("Pivot", "v1", 5, "0F-03-00-88-00-03-00-00")] [InlineData("Moxie", "v1", 6, "0F-03-00-09-09-03-00-00")]
    [InlineData("4 Plus", "v1", 15, "0F-03-00-F0-00-03-00-00")] [InlineData("4 Plus", "v2", 15, "0F-03-00-0F-00-03-00-00")]
    [InlineData("Chorus Pro", "v1", 17, "E0-00-1E-00-00-00-00-00-00-AA-03-AA-00-00-00-00")]
    [InlineData("Magic Cell", "v", 20, "0B-FF-04-0A-32-32-00-04-08-64-64-00")] [InlineData("Krush", "v", 20, "0B-FF-04-0A-46-46-00-04-08-4D-64-00")]
    [InlineData("Eidolon", "v2", 10, "10-FF-04-0A-32-0A-00-04-08-00-64-00-04-08-32-64-01")] [InlineData("nyx", "v1", 20, "10-FF-04-0A-32-32-00-04-08-64-64-00-04-08-64-64-01")]
    [InlineData("Pearl2.1", "v", 20, "01-64")] [InlineData("Pulse Interactive", "v", 9, "02-02-09")] [InlineData("Fuse", "v1", 20, "64-64-00")]
    [InlineData("PowerShot", "v2", 20, "01-00-00-00-64-00")] [InlineData("ProWand", "v", 20, "00-00-64-FF-FF-FF")] [InlineData("Julio", "o", 5, "1>05")] [InlineData("SPOT W1", "v", 20, "00-FF-00-00-00-64")]
    [InlineData("OhMiBod Sly", "v", 1, "01-2C")] [InlineData("OhMiBod Foxy", "v", 20, "01-64")]
    [InlineData("MV Poco     ", "v1", 20, "38-00")] [InlineData("CycSA", "r", 20, "01-01-64")]
    [InlineData("ERICA", "v1", 10, "55-03-01-00-01-0A-00")] [InlineData("ERICA", "v2", 4, "55-03-02-00-01-04-00")]
    [InlineData("Pulse Union", "s", 9, "55-03-03-00-01-0A")] [InlineData("Jordan", "t", 20, "55-04-00-00-00-FF-AA,55-03-00-00-00-00-00")]
    [InlineData("Sam Neo", "v", 10, "12-01-03-00-04-0A")] [InlineData("Alex NEO", "t", 3, "12-01-03-00-03-00")]
    public void Commands(string name, string id, int value, string expected)
    {
        var m = Named(name);
        Assert.True(m.Known); Assert.NotNull(m.Find(id));
        Assert.Equal(expected.Split(','), Say(m, false, (id, value)));
    }

    [Fact]
    public void EveryModelCanBeBuiltMovedAndStopped()
    {
        var all = TableModel.Names.Select(n => Named(n.TrimEnd('*')))
            .Concat(TableModel.SvakomNumbers.Select(n => ToyModel.For(Brand.Svakom, "x|SVA2:" + n)))
            .Concat(TableModel.SatisfyerNumbers.Select(n => ToyModel.For(Brand.Satisfyer, "SF x|SF:" + n))).ToArray();
        Assert.True(all.Length > 400);
        foreach (var m in all)
        {
            Assert.Contains(m.Funcs, f => f.Main);
            Assert.Equal(m.Funcs.Length, m.Funcs.Select(f => f.Id).Distinct().Count());
            Assert.Equal(m.Funcs.Length, m.Funcs.Select(f => f.Label + f.No).Distinct().Count());
            Assert.NotEmpty(m.Links);
            var still = Say(m, true);
            foreach (var f in m.Funcs.Where(f => !(m.Strokes && (f.Id == "stroke" || f.Setting))))
            {
                Assert.InRange(f.Max, 1, 20);
                var top = Say(m, false, (f.Id, f.Max)); Assert.NotEmpty(top);
                if (!f.Setting) Assert.False(top.Length == 1 && still.Contains(top[0])); // moving differs from resting
                // off again says exactly what the stop says
                if (!f.Setting) Assert.Subset(new HashSet<string>(still), new HashSet<string>(m.Commands(Map((f.Id, 0)), Map((f.Id, f.Max)), false).Select(c => (c.Port > 0 ? c.Port + ">" : "") + BitConverter.ToString(c.Data))));
            }
        }
    }

    [Fact]
    public void SvakomProducts()
    {
        var m = ToyModel.For(Brand.Svakom, "x|SVA2:333"); // flapping, thrusting, vibration, heat
        Assert.True(m.Known); Assert.Equal(new[] { "o", "t", "v", "heat" }, m.Funcs.Select(f => f.Id)); Assert.Equal("v", m.Funcs.Single(f => f.Main).Id);
        Assert.Equal(new[] { "55-08-00-00-01-05-00" }, Say(m, false, ("t", 5)));
        Assert.Equal(new[] { "55-05-01-37-00-00-00" }, Say(m, false, ("heat", 1)));
        Assert.Equal(new[] { "55-A1-00-FF-00-00-00" }, Say(ToyModel.For(Brand.Svakom, "x|SVA2:7"), false, ("color", 1)));
        var old = ToyModel.For(Brand.Svakom, "x|SVA1:99:34"); // bits: heat and suction
        Assert.False(old.Known); Assert.Equal(new[] { "v", "heat", "s" }, old.Funcs.Select(f => f.Id));
        var unknown = ToyModel.For(Brand.Svakom, "x|SVA2:99999", new[] { "t" });
        Assert.False(unknown.Known); Assert.Equal(new[] { "55-08-00-00-01-03-00" }, Say(unknown, false, ("t", 3)));
        Assert.Equal(77, unknown.ReadBattery(new byte[] { 0x55, 2, 77, 0, 0, 0, 0 })); Assert.Null(unknown.ReadBattery(new byte[] { 0x55, 3, 77, 0, 0, 0, 0 }));
    }

    static string Move(string name, int link, double from, double to, int ms) { var m = Named(name); m.Linked = link; return BitConverter.ToString(m.Move(from, to, ms, 1).Data); }

    [Fact]
    public void Strokes()
    {
        Assert.Equal("03-00-64-63", Move("Keon R2", 0, 0, 1, 280)); Assert.Equal("03-00-11-00", Move("KEON", 0, 1, 0, 2000));
        Assert.Equal("03-00-64-63", Move("Onyx+", 0, 0, 1, 200));
        Assert.Equal("03-E8-01-F4", Move("LOOB", 0, 0, 1, 500)); Assert.Equal("00-01-01-F4", Move("LOOB", 0, 1, 0, 500));
        Assert.Equal("0F-27-F4-01", Move("OSR-ESP32", 0, 0, 1, 500)); Assert.Equal("03-C8-0B", Move("VorzePiston", 0, 0, 1, 1100));
        Assert.Equal("0A-11-9A-19-0E-1A-0C-10-F4-03-19-00-00-00-00-00-00-F0-3F", Move("The Handy", 0, 0, 1, 500));
        Assert.Equal("08-01-12-0F-10-01-C2-2E-0A-0D-00-00-80-3F-10-F4-03-18-01", Move("OHD_hw3_x", 1, 0, 1, 500));
        var blow = Named("PowerBlow_1");
        var suck = blow.Move(0, 1, 1000, 1); Assert.Equal((0, "FF-14"), (suck.Port, BitConverter.ToString(suck.Data)));
        var free = blow.Halt(1); Assert.Equal((1, "FF-0A"), (free.Port, BitConverter.ToString(free.Data)));
        Assert.Equal(new[] { "stroke" }, blow.Funcs.Select(f => f.Id)); Assert.Equal("吸引", blow.Funcs[0].Label);
        Assert.Equal(new[] { "stroke", "low", "high", "site" }, Named("KEON").Funcs.Select(f => f.Id));
    }

    [Fact]
    public void Advertisements()
    {
        var none = new Guid[0];
        KeyValuePair<int, byte[]>[] Maker(int id, params byte[] d) => new[] { new KeyValuePair<int, byte[]>(id, d) };
        var two = new byte[16]; "SVA".Select(c => (byte)c).ToArray().CopyTo(two, 0); two[3] = 2; two[14] = 1; two[15] = 0x4D;
        var f = GattRadio.Recognise(1, "ABC", none, 0, Maker(1, two));
        Assert.Equal(Brand.Svakom, f.Brand); Assert.Equal("ABC|SVA2:333", f.Kind);
        f = GattRadio.Recognise(1, "", none, 0, Maker(93, 0, 0, 0x27, 0x15));
        Assert.Equal(Brand.Satisfyer, f.Brand); Assert.Equal("Satisfyer|SF:10005", f.Kind);
        foreach (var (name, brand) in new[] { ("KEON", Brand.Kiiroo), ("PowerBlow 12", Brand.Kiiroo), ("The Handy", Brand.Handy), ("OHD_x", Brand.Handy), ("LOOB", Brand.Loob), ("MEL-1", Brand.Melody),
            ("VorzePiston", Brand.Vorze), ("Chorus", Brand.WeVibe), ("MV Crescendo", Brand.MysteryVibe), ("SF Curvy", Brand.Satisfyer), ("OhMiBod New", Brand.OhMiBod), ("J-Viball", Brand.Joyhub), ("LVS-Z36", Brand.Lovense) })
            Assert.Equal(brand, GattRadio.Recognise(1, name, none, 0).Brand);
        foreach (var name in new[] { "", "JBL Flip", "Galaxy Buds", "Keyboard K380" }) Assert.Null(GattRadio.Recognise(1, name, none, 0, Maker(76, 1, 2, 3, 4)));
    }
}

public class StrokerTests
{
    static byte[] Hex(string s) => s.Substring(s.IndexOf('>') + 1).Split('-').Select(x => Convert.ToByte(x, 16)).ToArray();

    sealed class Rig : IDisposable
    {
        public readonly Engine Engine; public readonly ToyHub Hub; public readonly FakeRadio.Wire Wire; public readonly FakeRadio Radio;
        public Rig(string name, int link = 0)
        {
            var s = new SwitchDriver(new FakeDriver()); Engine = new Engine(s);
            Hub = new ToyHub(Engine, s, Radio = new FakeRadio { Name = name, Brand = TableModel.BrandOf(name).Value, Link = link });
            Hub.Scan(); Assert.True(Hub.Connect(7)); Wire = Radio.Wires.Last();
        }
        public void Dispose() { Hub.Dispose(); Engine.Dispose(); }
    }

    /// <summary>LOOB says position and time in every move, so the whole movement can be checked from outside.</summary>
    [Fact]
    public void ItGoesUpAndDownUntilStopped()
    {
        using (var r = new Rig("LOOB"))
        {
            r.Engine.SetLevel(10, "local"); Thread.Sleep(400);
            Assert.Empty(r.Wire.Said); // not confirmed yet
            r.Hub.SetExtras(true); Thread.Sleep(2500);
            KeyValuePair<long, string>[] moves; lock (r.Wire.Log) moves = r.Wire.Times.Skip(1).ToArray();
            var at = moves.Select(m => Hex(m.Value)).Select(b => (Pos: b[0] << 8 | b[1], Ms: b[2] << 8 | b[3])).ToArray();
            Assert.InRange(at.Length, 6, 10);
            for (int i = 0; i < at.Length; i++)
            {
                Assert.Equal(i % 2 == 0 ? 1000 : 1, at[i].Pos); Assert.InRange(at[i].Ms, 280, 300);
                if (i > 0) Assert.InRange(moves[i].Key - moves[i - 1].Key, 285, 400); // never before the last one is done
            }
            int n = r.Wire.Said.Length; r.Engine.Stop(); Thread.Sleep(700); int after = r.Wire.Said.Length;
            Assert.InRange(after - n, 3, 5); Thread.Sleep(700); Assert.Equal(after, r.Wire.Said.Length); // stays still
            Assert.Single(r.Wire.Said.Skip(after - 3).Distinct());
        }
    }

    [Fact]
    public void RangeSpeedAndPosition()
    {
        using (var r = new Rig("LOOB"))
        {
            r.Hub.SetExtras(true); r.Hub.Set("low", 40, "local"); r.Hub.Set("high", 50, "local"); // too close together: 20 apart at least
            r.Engine.SetLevel(1, "local"); Thread.Sleep(2600);
            var pos = r.Wire.Said.Skip(1).Select(Hex).Select(b => b[0] << 8 | b[1]).Distinct().ToArray();
            Assert.Equal(new[] { 600, 400 }, pos);
            int n = r.Wire.Said.Length; r.Engine.SetLevel(10, "local"); Thread.Sleep(900);
            Assert.True(r.Wire.Said.Length - n >= 6); // short strokes at full speed
            r.Engine.Stop(); Thread.Sleep(500); n = r.Wire.Said.Length;
            r.Hub.Set("site", 90, "local"); Thread.Sleep(400);
            var b2 = Hex(r.Wire.Said.Skip(n).Single()); Assert.Equal(900, b2[0] << 8 | b2[1]); Assert.InRange(b2[2] << 8 | b2[3], 400, 800);
            r.Hub.Set("site", 20, "local"); Assert.True(SpinWait.SpinUntil(() => r.Wire.Said.Length > n + 1, 1000));
        }
    }

    [Fact]
    public void SuctionAlwaysEndsWithLettingTheAirIn()
    {
        var r = new Rig("PowerBlow");
        r.Hub.SetExtras(true); r.Engine.SetLevel(10, "local"); Thread.Sleep(1700);
        var said = r.Wire.Said.Where(s => s != "1>FF-0A").ToArray();
        Assert.Contains(said, s => !s.StartsWith("1>")); Assert.Contains(r.Wire.Said, s => s.StartsWith("1>"));
        Assert.All(r.Wire.Said.Where(s => !s.StartsWith("1>")), s => Assert.InRange(Hex(s)[1] * 50, 50, 2500));
        r.Dispose(); Assert.Equal("1>FF-0A", r.Wire.Said.Last()); Assert.True(r.Wire.Gone);
    }

    [Fact]
    public void TheWakingMovesComeOnceAndOnlyWithTheFirstStroke()
    {
        using (var r = new Rig("Onyx+"))
        {
            r.Hub.SetExtras(true); Thread.Sleep(200); Assert.Empty(r.Wire.Said);
            r.Engine.SetLevel(3, "local"); Assert.True(r.Wire.WaitFor("03-00-64-00"));
            r.Engine.Stop(); Thread.Sleep(400); r.Engine.SetLevel(3, "local"); Thread.Sleep(300);
            Assert.Equal(1, r.Wire.Said.Count(s => s == "03-00-64-19"));
        }
    }

    [Fact]
    public void KeepAliveRepeatsOnlyWhileMoving()
    {
        using (var r = new Rig("MV Poco"))
        {
            Assert.True(r.Wire.WaitFor("1>43-02-00"));
            r.Engine.SetLevel(10, "local"); Thread.Sleep(1000);
            Assert.True(r.Wire.Said.Count(s => s == "38-38") is int c && c >= 7 && c <= 12, string.Join(" ", r.Wire.Said));
            r.Engine.Stop(); Thread.Sleep(600); int n = r.Wire.Said.Length; Assert.Equal("00-00", r.Wire.Said.Last());
            Thread.Sleep(500); Assert.Equal(n, r.Wire.Said.Length);
            Assert.True(SpinWait.SpinUntil(() => Json.Write(r.Hub.State).Contains("\"battery\":55"), 2000));
        }
    }
}
