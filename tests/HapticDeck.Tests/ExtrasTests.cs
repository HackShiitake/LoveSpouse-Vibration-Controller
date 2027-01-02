using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using HapticDeck;
using Xunit;

/// <summary>What Love Spouse toys can do besides moving, over broadcasts and over a connection.</summary>
public class ExtrasTests
{
    sealed class Rig : IDisposable
    {
        public readonly FakeDriver Air = new FakeDriver(); public readonly FakeRadio Radio = new FakeRadio();
        public readonly Engine Engine; public readonly ToyHub Hub;
        public Rig() { var s = new SwitchDriver(Air); Engine = new Engine(s); Hub = new ToyHub(Engine, s, Radio); }
        public void Dispose() { Hub.Dispose(); Engine.Dispose(); }
    }

    [Fact]
    public void NothingIsSentWithoutBeingAskedFor()
    {
        using (var r = new Rig())
        {
            foreach (var id in LoveSpouseModel.Ids) Assert.False(r.Hub.Set(id, 1, "local"));
            r.Hub.SetExtras(true);
            Assert.False(r.Hub.Set(LoveSpouseModel.Shock, 1, "local")); // that one has its own lock
            r.Engine.SetLevel(3, "local"); Assert.True(r.Air.WaitFor(0x13));
            r.Engine.Stop(); Assert.True(r.Engine.WaitIdle(4000));
            Assert.Subset(new HashSet<int> { 0x13, 0x00, -1 }, new HashSet<int>(r.Air.Codes));
        }
    }

    [Fact]
    public void AStrengthGoesOnAfterAnExtraAndAStopEndsBoth()
    {
        using (var r = new Rig())
        {
            r.Hub.SetExtras(true);
            r.Engine.SetLevel(5, "local"); Assert.True(r.Air.WaitFor(0x15));
            Assert.True(r.Hub.Set("ls-heat", 1, "local")); Assert.True(r.Air.WaitFor(0x25));
            Assert.True(r.Air.WaitFor(0x15, after: r.Air.Codes.ToList().IndexOf(0x25)));
            int from = r.Air.Codes.Length; r.Engine.Stop();
            Assert.True(r.Air.WaitFor(0x24, 3000, from));
            var codes = r.Air.Codes.Skip(from).ToArray();
            Assert.True(Array.IndexOf(codes, 0) < Array.IndexOf(codes, 0x24)); // the motor first
            Assert.True(r.Engine.WaitIdle(3000));
        }
    }

    [Fact]
    public void SettingsSurviveAStopAndEveryStepHasItsCode()
    {
        using (var r = new Rig())
        {
            r.Hub.SetExtras(true);
            r.Hub.Set("ls-power", 5, "local"); Assert.True(r.Air.WaitFor(0x55));
            r.Hub.Set("ls-voice", 1, "local"); Assert.True(r.Air.WaitFor(0x29));
            r.Engine.Stop(); Assert.True(r.Engine.WaitIdle(4000));
            Assert.DoesNotContain(0x28, r.Air.Codes);
            r.Hub.Set("ls-voice", 0, "local"); Assert.True(r.Air.WaitFor(0x28));
            Assert.Equal(new byte[] { 0x51, 0x51, 0x52, 0x53, 0x54, 0x55 }, Enumerable.Range(0, 6).Select(n => LoveSpouseModel.Code("ls-power", n)));
        }
    }

    [Fact]
    public void AShockNeedsUnlockingAndEndsFirst()
    {
        using (var r = new Rig())
        {
            r.Hub.SetElectric(true); Assert.True(r.Hub.Electric);
            Assert.True(r.Hub.Set(LoveSpouseModel.Shock, 1, "local")); Assert.True(r.Air.WaitFor(0x27));
            int from = r.Air.Codes.Length; r.Engine.Stop();
            Assert.True(r.Air.WaitFor(0x00, 3000, from));
            Assert.Equal(0x26, r.Air.Codes.Skip(from).First(c => c >= 0));
            r.Hub.Set(LoveSpouseModel.Shock, 1, "local"); from = r.Air.Codes.Length;
            Assert.True(r.Air.WaitFor(0x27, 4000, from));
            r.Hub.SetElectric(false);
            Assert.True(r.Air.WaitFor(0x26, 3000, from)); Assert.False(r.Hub.Electric);
            Assert.False(r.Hub.Set(LoveSpouseModel.Shock, 1, "local"));
        }
    }

    [Fact]
    public void AStopDoesNotWaitForAnExtraAndWhatItCutShortIsRepeated()
    {
        using (var r = new Rig())
        {
            r.Hub.SetExtras(true);
            r.Engine.SetLevel(5, "local"); Assert.True(r.Air.WaitFor(0x15));
            r.Hub.Set("ls-power", 3, "local"); Assert.True(r.Air.WaitFor(0x53));
            long t = r.Air.Clock.ElapsedMilliseconds; r.Engine.Stop(); Assert.True(r.Air.WaitFor(0x00));
            Assert.InRange(r.Air.Log.First(x => x.Code == 0).At - t, 0, 200);
            Assert.True(r.Air.WaitFor(0x53, 3000, r.Air.Codes.ToList().IndexOf(0)));
        }
    }

    [Fact]
    public void ABrokenRadioIsNotAskedForever()
    {
        using (var r = new Rig())
        {
            r.Hub.SetExtras(true); r.Air.Broken = true;
            r.Hub.Set("ls-heat", 1, "local"); Assert.True(r.Air.WaitFor(0x25));
            r.Air.Broken = false;
            Assert.True(r.Air.WaitFor(0x25, 3000, r.Air.Codes.Length)); // and is tried again
            r.Engine.SetLevel(2, "local"); Assert.True(r.Air.WaitFor(0x12, 2000));
        }
    }

    [Fact]
    public void ConnectingAnotherToyTurnsEverythingOffFirst()
    {
        using (var r = new Rig())
        {
            r.Hub.SetExtras(true); r.Hub.SetElectric(true);
            r.Hub.Set("ls-heat", 1, "local"); r.Hub.Set(LoveSpouseModel.Shock, 1, "local");
            Assert.True(r.Air.WaitFor(0x25, 3000)); Assert.True(r.Air.WaitFor(0x27, 3000));
            r.Hub.Scan(); Assert.True(r.Hub.Connect(7));
            Assert.Contains(0x24, r.Air.Codes); Assert.Contains(0x26, r.Air.Codes);
            Assert.False(r.Hub.Extras); Assert.False(r.Hub.Electric);
            Assert.False(r.Hub.Set("ls-heat", 1, "local"));
        }
    }

    static string[] Say(string name, params (string, int)[] now) => ToyModel.For(Brand.LoveSpouseLink, name)
        .Commands(now.ToDictionary(x => x.Item1, x => x.Item2), new Dictionary<string, int>(), false).Select(c => (c.Port > 0 ? c.Port + ">" : "") + BitConverter.ToString(c.Data)).ToArray();

    [Theory]
    [InlineData("WB-KGL", "v", 10, "0A-01")] [InlineData("KGL1", "v", 1, "01-01")]
    [InlineData("KGL1", "beat", 9, "39-00")] [InlineData("KGL1", "beat2", 1, "41-00")]
    [InlineData("KGL1", "heat", 1, "1>01-01,25-00")] [InlineData("KGL1", "zap", 1, "27-00")] [InlineData("KGL1", "voice", 1, "29-00")] [InlineData("KGL1", "voice", 0, "28-00")]
    [InlineData("KGL1", "power", 0, "51-00")] [InlineData("KGL1", "power", 5, "55-00")]
    [InlineData("omysky01", "v", 1, "AA-01-01-10")] [InlineData("omysky01", "v", 10, "AA-01-01-42")]
    [InlineData("omysky01", "beat", 1, "AA-01-01-3C")] [InlineData("omysky01", "beat", 2, "AA-01-02-50")] [InlineData("omysky01", "beat", 9, "AA-01-09-64")] [InlineData("omysky01", "beat2", 4, "AA-05-04-64")]
    [InlineData("XY-2502", "e", 1, "AA-09-01-10")]
    public void ConnectedCommands(string name, string id, int value, string expected) => Assert.Equal(expected.Split(','), Say(name, (id, value)));

    [Fact]
    public void ConnectedOnesAreRecognised()
    {
        var aaa0 = new[] { new Guid("0000aaa0-0000-1000-8000-00805f9b34fb") }; var second = new[] { new Guid("00008ac0-0000-1000-8000-00805f9b34fb") };
        Found Look(string name, params Guid[] services) => GattRadio.Recognise(1, name, services, 0);
        foreach (var name in new[] { "WB-KGL", "KGL2", "ls0012", "omysky01", "XY-2502" }) Assert.Equal(Brand.LoveSpouseLink, Look(name).Brand);
        Assert.Equal(Brand.LoveSpouseLink, Look("Something", aaa0).Brand);
        Assert.Equal("AA-01-01-42", Say(Look("Something", second).Kind, ("v", 10)).Single());
        Assert.Equal(Brand.Lovense, Look("LVS-B11", aaa0).Brand); Assert.Null(Look("LSpeaker")); Assert.Null(Look("SoundWB"));
        foreach (var f in new[] { "beat2", "zap" }) Assert.True(ToyModel.For(Brand.LoveSpouseLink, "KGL").Find(f).Electric);
        Assert.True(ToyModel.For(Brand.LoveSpouseLink, "XY-2502").Find("e").Electric);
    }

    [Theory]
    [InlineData("LVS-C15", "Mission 2")] [InlineData("LVS-Mission2", "Mission 2")] [InlineData("LVS-B12", "Solace Pro")] [InlineData("LVS-Hush", "Hush")] [InlineData("LVS-Edge36", "Edge")]
    [InlineData("B:12:0082059AD3BD;", "Max")] [InlineData("C:15:0082059AD3BD;", "Nora")] [InlineData("LVS-B11", "Max")] [InlineData("LVS-Z36", "Hush")]
    public void LovenseNames(string type, string title) => Assert.Equal(title, ToyModel.For(Brand.Lovense, type).Title);
}
