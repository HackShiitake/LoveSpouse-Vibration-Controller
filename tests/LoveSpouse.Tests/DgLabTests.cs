using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using LoveSpouse;
using Xunit;

public class DgLabTests
{
    static string[] Tick(ToyModel m, bool stopping, params (string, int)[] now)
    {
        var c = new List<Cmd>(); m.Tick(now.ToDictionary(p => p.Item1, p => p.Item2), stopping, false, c);
        return c.Select(x => BitConverter.ToString(x.Data)).ToArray();
    }

    [Theory]
    [InlineData(3, "B3-64-C8", "B3-00-00")]
    [InlineData(4, "B3-01-11-64-11-C8", "B3-02-11-00-11-00")]
    public void OpossumBothFirmwares(int version, string on, string off)
    {
        var m = ToyModel.For(Brand.DgLab, "47L127000"); m.Version = version;
        Assert.Equal("50-FF-01", BitConverter.ToString(m.Hello.Single().Data));
        string full = "B0-00-00-00-00-00-00-00-64-64-64-64-00-00-00-00-64-64-64-64";
        Assert.Equal(new[] { full, on }, Tick(m, false, ("v1", 10), ("v2", 20)));
        Assert.Equal(new[] { full }, Tick(m, false, ("v1", 10), ("v2", 20))); // keeps going, the strength stays
        Assert.Equal(new[] { full.Replace("64", "00"), off }, Tick(m, true, ("v1", 10), ("v2", 20)));
        for (int i = 0; i < 6; i++) Tick(m, false);
        Assert.Empty(Tick(m, false));
    }

    [Fact]
    public void WandSettingsKeepTheRest()
    {
        var m = ToyModel.For(Brand.DgLab, "47L129000-x");
        Assert.Equal(new[] { "B0-C0-64-64-64-64", "B1-13-00-64" }, Tick(m, false, ("v1", 50)));
        Assert.Single(Tick(m, false, ("v1", 50), ("touch", 0))); // not before the wand has said what it has
        m.Learn(new byte[] { 0x66, 0, 0, 0, 0, 2, 1, 188, 9, 30, 1, 2, 80, 80, 40, 1, 94, 7, 254, 60, 200, 10, 55, 2 });
        Assert.Equal(1, m.Find("touch").Initial); Assert.Equal(80, m.Find("brake").Initial); Assert.Equal(140, m.Find("press").Initial);
        Assert.Equal("66-00-00-00-00-00-00-00-00-FF-00-00-00-00-00-00-5E-07-FF-00-00-00-37-02", Tick(m, false, ("v1", 50), ("touch", 0))[0]);
        Assert.Single(Tick(m, false, ("v1", 50), ("touch", 0))); // once
        Assert.Equal("66-00-00-00-00-00-00-00-00-FF-00-00-14-00-CE-00-5E-07-FF-00-00-00-37-02", Tick(m, false, ("v1", 50), ("touch", 0), ("brake", 20), ("press", 50))[0]);
    }

    [Fact]
    public void DrivesLikeAnyOtherToy()
    {
        var radio = new FakeRadio { Name = "47L129000", Brand = Brand.DgLab }; var s = new SwitchDriver(new FakeDriver());
        using (var e = new Engine(s)) using (var hub = new ToyHub(e, s, radio))
        {
            hub.Scan(); Assert.True(hub.Connect(7)); var w = radio.Wires.Last();
            e.SetLevel(10, "local"); Assert.True(SpinWait.SpinUntil(() => w.Said.Any(x => x.StartsWith("B1") && x.EndsWith("-C8")), 2000)); // no unlocking: it only vibrates
            Thread.Sleep(300); int n = w.Said.Length; Thread.Sleep(2000); Assert.InRange(w.Said.Length - n, 18, 22);
            e.Stop(); Assert.True(SpinWait.SpinUntil(() => w.Said.Last(x => x.StartsWith("B1")).EndsWith("-00"), 1000));
            Thread.Sleep(900); n = w.Said.Length; Thread.Sleep(400); Assert.Equal(n, w.Said.Length);
        }
    }

    [Fact]
    public void Names()
    {
        foreach (var x in new[] { "47L127000", "47L129000" }) Assert.Equal(Brand.DgLab, GattRadio.Recognise(1, x, new Guid[0], 0).Brand);
    }
}
