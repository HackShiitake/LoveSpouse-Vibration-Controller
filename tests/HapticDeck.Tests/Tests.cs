using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using HapticDeck;
using Xunit;

sealed class FakeDriver : IDriver
{
    public readonly List<(long At, int Code)> Log = new List<(long, int)>();
    public readonly Stopwatch Clock = Stopwatch.StartNew();
    public volatile bool Broken;
    public int DelayMs;
    public void Show(byte c)
    {
        if (DelayMs > 0) Thread.Sleep(DelayMs);
        lock (Log) Log.Add((Clock.ElapsedMilliseconds, c));
        if (Broken) throw new InvalidOperationException("radio off");
    }
    public void Clear() { lock (Log) Log.Add((Clock.ElapsedMilliseconds, -1)); }
    public void Dispose() { }
    public int[] Codes { get { lock (Log) return Log.Select(x => x.Code).ToArray(); } }
    public bool WaitFor(int code, int ms = 1500, int after = 0) => SpinWait.SpinUntil(() => Codes.Skip(after).Contains(code), ms);
}

static class Make
{
    public static Pattern Pattern(string key, string body) => HapticDeck.Pattern.Parse(key, body);
    public static PatternStore Store(params (string, string)[] files)
    {
        var dir = Path.Combine(Path.GetTempPath(), "ls-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        foreach (var (n, t) in files) File.WriteAllText(Path.Combine(dir, n + ".vibepattern"), t);
        var s = new PatternStore(dir);
        s.Load();
        Directory.Delete(dir, true);
        return s;
    }
}

public class ProtocolTests
{
    static string Tail(byte c) => BitConverter.ToString(Protocol.Frame(c)).Replace("-", "").Substring(16);

    [Fact]
    public void MatchesTheOfficialApp()
    {
        Assert.Equal("6DB643CE97FE427CE5157D", BitConverter.ToString(Protocol.Frame(0)).Replace("-", ""));
        Assert.Equal("E5157D F41D7C F7864E F60F5F F1B02B F0393A F3A208 F22B19 FDDCE1 FC55F0 C5175C".Split(' '),
            Enumerable.Range(0, 11).Select(l => Tail(Protocol.LevelCode(l))));
        var modes = new[]
        {
            "E49C6C E7075E E68E4F E1313B E0B82A E32318 E2AA09 ED5DF1 ECD4E0",
            "D41F5D D7846F D60D7E D1B20A D03B1B D3A029 D22938 DDDEC0 DC57D1",
            "A4982E A7031C A68A0D A13579 A0BC68 A3275A A2AE4B AD59B3 ACD0A2",
        };
        for (int c = 0; c < 3; c++)
            Assert.Equal(modes[c].Split(' '), Enumerable.Range(1, 9).Select(m => Tail(Protocol.ModeCode(c, m))));
        Assert.Equal("D5964C", Tail(Protocol.ChannelStop(1)));
        Assert.Equal("A5113F", Tail(Protocol.ChannelStop(2)));
    }

    // The broadcast the toy actually reacts to: three leading zero bytes, then the frame. These are the exact
    // manufacturer-data bytes the proven ReleaseV1.1 build transmitted (its level 1 = 0x11, stop = 0x00).
    [Fact]
    public void BroadcastCarriesTheV11Lead()
    {
        string Hex(byte[] b) => BitConverter.ToString(b).Replace("-", "");
        Assert.Equal("0000006DB643CE97FE427CE5157D", Hex(Protocol.Broadcast(0)));               // stop
        Assert.Equal("0000006DB643CE97FE427CF41D7C", Hex(Protocol.Broadcast(Protocol.LevelCode(1)))); // weakest
        Assert.Equal("0000006DB643CE97FE427CC5175C", Hex(Protocol.Broadcast(Protocol.LevelCode(10)))); // strongest
        Assert.Equal(Protocol.Frame(0x11), Protocol.Broadcast(0x11).Skip(3));                   // lead, then the frame
    }
}

public class SohimiTests
{
    static string Hex(byte[] b) => BitConverter.ToString(b).Replace("-", "");
    static IReadOnlyDictionary<string, int> D(params (string, int)[] kv) => kv.ToDictionary(x => x.Item1, x => x.Item2);

    [Fact]
    public void SpeaksTheA0Family()
    {
        var m = (SohimiModel)ToyModel.For(Brand.Sohimi, "cherlyTouch", new[] { "suck" });
        var none = D();
        // Vibration: A0 01 00 00 <level> 80 to move, A0 01 00 00 00 00 to stop.
        Assert.Equal("A00100000580", Hex(m.Encode(D(("v", 5)), none, false).Single()));
        Assert.Equal("A00100000A80", Hex(m.Encode(D(("v", 10)), none, false).Single()));
        Assert.Equal("A00100000000", Hex(m.Encode(D(("v", 0)), D(("v", 5)), false).Single()));
        // Suction: A0 07 <level> 00 03 00, the same frame stops it with level 0.
        Assert.Equal("A00705000300", Hex(m.Encode(D(("suck", 5)), none, false).Single(b => b[1] == 0x07)));
        Assert.Equal("A00700000300", Hex(m.Encode(D(("suck", 0)), D(("suck", 5)), false).Single(b => b[1] == 0x07)));
        // Battery: last byte of an A0 00 … notify reply.
        Assert.Equal(77, m.ReadBattery(new byte[] { 0xA0, 0x00, 0x01, 77 }));
        Assert.Null(m.ReadBattery(new byte[] { 0xA0, 0x03, 0x00, 50 }));
    }
}

public class PatternTests
{
    [Theory]
    [InlineData("5-250ms", 5, 250)] [InlineData("3-1.5s", 3, 1500)] [InlineData("10-10m", 10, 600000)] [InlineData("99-1h", 10, 3600000)]
    public void ParsesStrength(string text, int level, long ms)
    {
        var s = Step.Parse(text);
        Assert.Equal(Output.Level(level), s.Output);
        Assert.Equal(ms, s.Ms);
    }

    [Fact] public void ParsesRhythm() => Assert.Equal(Output.Mode(3), Step.Parse("M3-10s").Output);

    [Theory]
    [InlineData("oops")] [InlineData("M0-1s")] [InlineData("M10-1s")] [InlineData("5-1x")] [InlineData("-5-1s")] [InlineData("5-999999h")]
    public void RejectsBadSteps(string text) => Assert.Throws<FormatException>(() => Step.Parse(text));

    [Fact]
    public void ReadsOldFilesAndSkipsBadLines()
    {
        var p = Make.Pattern("f", "{\"name\":\"波\",\"author\":\"me\"}\r\n1-100ms\r\n\r\nbad\r\nM2-1s");
        Assert.Equal(("波", "me", 2, 1100L), (p.Name, p.Author, p.Steps.Length, p.TotalMs));
        Assert.Equal(Output.Level(1), p.At(1150, true, out _));
        Assert.Equal(Output.Off, p.At(1150, false, out _));
    }
}

public class EngineTests
{
    [Fact]
    public void StopIsImmediateEvenDuringLongPulse()
    {
        var d = new FakeDriver();
        using (var e = new Engine(d))
        {
            e.Pulse(Output.Level(9), 600000);
            Assert.True(d.WaitFor(0x19));
            long t = d.Clock.ElapsedMilliseconds;
            e.Stop();
            Assert.True(d.WaitFor(0x00));
            Assert.InRange(d.Log.First(x => x.Code == 0).At - t, 0, 150);
        }
    }

    [Fact]
    public void NothingQueuesUpBehindASlowRadio()
    {
        var d = new FakeDriver { DelayMs = 50 };
        using (var e = new Engine(d))
        {
            for (int i = 0; i < 400; i++) { e.SetLevel(1 + i % 10, "local"); Thread.Sleep(1); }
            long t = d.Clock.ElapsedMilliseconds;
            e.Stop();
            Assert.True(d.WaitFor(0x00));
            Assert.InRange(d.Log.First(x => x.Code == 0).At - t, 0, 250);
            Thread.Sleep(200);
            Assert.DoesNotContain(d.Codes.SkipWhile(c => c != 0), c => c > 0);
        }
    }

    [Fact]
    public void PulseEndsWithARealStopCommand()
    {
        var d = new FakeDriver();
        using (var e = new Engine(d))
        {
            e.Pulse(Output.Level(5), 150);
            Assert.True(d.WaitFor(0x00));
            Assert.Equal(new[] { 0x15, 0x00 }, d.Codes.Take(2));
        }
    }

    [Fact]
    public void PulseReturnsToWhatWasPlaying()
    {
        var d = new FakeDriver();
        using (var e = new Engine(d))
        {
            e.SetLevel(2, "local");
            Assert.True(d.WaitFor(0x12));
            e.Pulse(Output.Level(8), 150);
            Assert.True(d.WaitFor(0x18));
            Assert.True(d.WaitFor(0x12, after: d.Codes.ToList().IndexOf(0x18)));
        }
    }

    [Fact]
    public void SwitchingPatternsLeavesNothingOfTheFirst()
    {
        var d = new FakeDriver();
        using (var e = new Engine(d))
        {
            e.Play(Make.Pattern("a", "1-100ms\n2-100ms"), "local");
            Assert.True(d.WaitFor(0x12));
            e.Play(Make.Pattern("b", "7-100ms\n8-100ms"), "local");
            Assert.True(d.WaitFor(0x18));
            Assert.DoesNotContain(d.Codes.SkipWhile(c => c != 0x17), c => c == 0x11 || c == 0x12);
        }
    }

    [Fact]
    public void PatternPlayedOnceStops()
    {
        var d = new FakeDriver();
        using (var e = new Engine(d))
        {
            e.SetLoop(false);
            e.Play(Make.Pattern("a", "4-150ms"), "local");
            Assert.True(d.WaitFor(0x00));
            Assert.Null(e.State.PatternKey);
        }
    }

}

public class EngineOutputTests // separate class so xunit runs it in parallel
{
    [Fact]
    public void LimitCapsStrengthEverywhere()
    {
        var d = new FakeDriver();
        using (var e = new Engine(d))
        {
            e.SetLimit(3);
            e.SetLevel(10, "local"); Assert.True(d.WaitFor(0x13));
            e.Pulse(Output.Level(9), 100); e.Play(Make.Pattern("a", "8-1s"), "local");
            Thread.Sleep(300);
            Assert.DoesNotContain(d.Codes, c => c > 0x13);
        }
    }

    [Fact]
    public void RhythmIsABurstAndSplitChannelsGetTheirOwnStop()
    {
        var d = new FakeDriver();
        using (var e = new Engine(d))
        {
            Assert.Equal(1, e.State.Channel); // never function 2 unless asked
            e.SetMode(3, "local");
            Assert.True(d.WaitFor(0x33));
            Assert.True(d.WaitFor(-1, 2000, d.Codes.ToList().IndexOf(0x33)));
            int n = d.Codes.Length;
            e.Stop();
            Assert.True(d.WaitFor(0x00, after: n));
            Assert.Equal(new[] { 0x30, 0x00 }, d.Codes.Skip(n).Where(c => c >= 0).Take(2));
        }
    }

    [Fact]
    public void StopIsRetriedUntilTheRadioComesBack()
    {
        var d = new FakeDriver();
        using (var e = new Engine(d))
        {
            e.SetLevel(5, "local"); Assert.True(d.WaitFor(0x15));
            d.Broken = true; e.Stop();
            Assert.True(SpinWait.SpinUntil(() => e.State.Error != null, 1000));
            d.Broken = false;
            int n = d.Codes.Length;
            Assert.True(d.WaitFor(0x00, 2500, n));
            Assert.True(SpinWait.SpinUntil(() => e.State.Error == null, 1000));
        }
    }

    [Fact]
    public void ClosingSendsStop()
    {
        var d = new FakeDriver();
        var e = new Engine(d);
        e.SetLevel(6, "local"); Assert.True(d.WaitFor(0x16));
        e.Dispose();
        Assert.Contains(0x00, d.Codes);
    }
}

public class RemoteTests : IDisposable
{
    readonly FakeDriver _d = new FakeDriver();
    readonly Engine _e;
    readonly PatternStore _p = Make.Store(("plain", "9-1s"), ("rhythm", "M2-1s"));
    DateTime _now = new DateTime(2030, 1, 1);
    public RemoteTests() { _e = new Engine(_d); }
    public void Dispose() => _e.Dispose();

    RemoteSession New(int cap = 4, bool modes = false) => new RemoteSession(_e, _p, TimeSpan.FromMinutes(30), cap, modes, () => _now);
    static int Do(RemoteSession s, string a, object v = null, string client = "me") =>
        s.Handle(new Dictionary<string, object> { ["a"] = a, ["v"] = v, ["client"] = client }, out _);

    [Fact]
    public void GuestCannotExceedCapOrUseForbiddenRhythms()
    {
        var s = New();
        Do(s, "join");
        Do(s, "level", 10); Assert.Equal(Output.Level(4), _e.State.Output);
        Do(s, "pattern", "plain"); Assert.Equal(Output.Level(4), _e.State.Output);
        Do(s, "mode", 3); Assert.Equal("plain", _e.State.PatternKey);
        Do(s, "pattern", "rhythm"); Assert.Equal("plain", _e.State.PatternKey);
        Do(s, "level", -5); Assert.Equal(Output.Off, _e.State.Output);
    }

    [Fact]
    public void HostCanChangeTheRulesOfALiveLink()
    {
        var s = New(cap: 8);
        Do(s, "join"); Do(s, "level", 8);
        s.Change(3, false); Assert.Equal(Output.Level(3), _e.State.Output);
        s.Change(9, true); Do(s, "level", 10); Assert.Equal(Output.Level(9), _e.State.Output);
        Do(s, "mode", 2); Assert.Equal(Output.Mode(2), _e.State.Output);
        s.Change(9, false); Assert.Equal(Output.Off, _e.State.Output);
        s.Change(9, true); Do(s, "pattern", "rhythm"); s.Change(9, false); Assert.Equal(Output.Off, _e.State.Output);
        _e.SetMode(5, "local"); s.Change(2, false); Assert.Equal(Output.Mode(5), _e.State.Output);
    }

    RemoteSession With(string password, int guests) => new RemoteSession(_e, _p, TimeSpan.FromMinutes(60), 5, false, () => _now, password, guests);
    static int Join(RemoteSession s, string client, string password = null) =>
        s.Handle(new Dictionary<string, object> { ["a"] = "join", ["client"] = client, ["password"] = password }, out _);

    [Fact]
    public void PasswordIsNeededToJoinAndGuessingIsSlowedDown()
    {
        var s = With("himitsu", 2);
        Assert.Equal(403, Join(s, "a")); Assert.Equal(409, Do(s, "level", 3, "a"));
        for (int i = 0; i < 5; i++) Assert.Equal(403, Join(s, "a", "wrong"));
        Assert.Equal(429, Join(s, "a", "himitsu"));
        _now = _now.AddSeconds(31);
        Assert.Equal(200, Join(s, "a", "himitsu")); Assert.Equal(200, Do(s, "level", 3, "a"));
        Assert.Equal(403, Join(s, "b", "himitsU"));
    }

    [Fact]
    public void GuestLimitIsKeptAndLosingTheActiveGuestStops()
    {
        var s = With(null, 2);
        Assert.Equal(200, Join(s, "a")); Assert.Equal(200, Join(s, "b")); Assert.Equal(409, Join(s, "c"));
        Do(s, "level", 5, "b"); Assert.Equal(Output.Level(5), _e.State.Output); // both can act, newest wins
        Do(s, "level", 3, "a"); Assert.Equal(Output.Level(3), _e.State.Output);
        _now = _now.AddSeconds(9); Do(s, "poll", client: "b"); s.Tick();
        Assert.Equal(Output.Off, _e.State.Output); Assert.Equal(1, s.Guests);
        Do(s, "level", 2, "b"); s.Tick(); Assert.Equal(Output.Level(2), _e.State.Output);
        _now = _now.AddSeconds(22); Assert.Equal(200, Join(s, "c"));
    }

    [Fact]
    public void NamesShowWhoIsInControl()
    {
        var s = With(null, 3);
        void Enter(string client, string name) => s.Handle(new Dictionary<string, object> { ["a"] = "join", ["client"] = client, ["name"] = name }, out _);
        Enter("a", " あや\u202E\n "); Enter("b", "あや"); Enter("c", new string('x', 50));
        Assert.Equal(new[] { "あや", "あや (2)", new string('x', 20) }, s.Names);
        Assert.Null(s.PlayerName);
        Do(s, "level", 3, "b"); Assert.Equal("あや (2)", s.PlayerName);
        Do(s, "level", 2, "a"); Assert.Equal("あや", s.PlayerName);
        _e.SetLevel(4, "local"); Assert.Null(s.PlayerName);
        Do(s, "level", 2, "a"); Do(s, "stop", client: "c"); Assert.Null(s.PlayerName);
    }

    [Fact]
    public void LockAlwaysEnds()
    {
        var s = With(null, 1);
        Assert.False(s.Lock(5)); // nobody there
        Join(s, "me"); _e.SetChannel(2);
        Assert.True(s.Lock(999)); Assert.Equal(1, _e.State.Channel); Assert.Equal(30 * 60, s.LockLeft);
        Do(s, "level", 3); s.Pause(); // the window failed
        Assert.False(s.Locked); Assert.Equal(Output.Off, _e.State.Output); Assert.False(s.Lock(5));

        s.Resume(); Do(s, "level", 3); Assert.True(s.Lock(1));
        for (int i = 0; i < 12; i++) { _now = _now.AddSeconds(5); Do(s, "poll"); s.Tick(); }
        Assert.False(s.Locked); Assert.Equal(Output.Off, _e.State.Output); // time is up

        Do(s, "level", 3); s.Lock(5); _now = _now.AddSeconds(9); s.Tick();
        Assert.False(s.Locked); Assert.Equal(Output.Off, _e.State.Output); // guest vanished

        Do(s, "level", 3); s.Lock(5); Do(s, "unlock"); Assert.False(s.Locked); // guest releases
    }

    [Fact]
    public void HostStopLocksTheGuestOutUntilResumed()
    {
        var s = New();
        Do(s, "join"); Do(s, "level", 3);
        _e.Stop(); s.Pause();
        Do(s, "level", 3); Assert.Equal(Output.Off, _e.State.Output);
        s.Resume(); Do(s, "level", 3); Assert.Equal(Output.Level(3), _e.State.Output);
    }

    [Fact]
    public void LostGuestStopsOnlyTheirOwnOutput()
    {
        var s = New();
        Do(s, "join"); Do(s, "level", 3);
        _now = _now.AddSeconds(5); s.Tick(); Assert.Equal(Output.Level(3), _e.State.Output);
        _now = _now.AddSeconds(5); s.Tick(); Assert.Equal(Output.Off, _e.State.Output);
        _e.SetLevel(2, "local"); s.Tick(); Assert.Equal(Output.Level(2), _e.State.Output);
    }

    [Fact]
    public void OneGuestAtATimeAndLinksExpire()
    {
        var s = New();
        Assert.Equal(409, Do(s, "level", 3));
        Assert.Equal(200, Do(s, "join"));
        Assert.Equal(409, Do(s, "join", client: "other"));
        _now = _now.AddSeconds(31); Assert.Equal(200, Do(s, "join", client: "other"));
        Do(s, "level", 3, "other");
        _now = _now.AddMinutes(30); Assert.Equal(410, Do(s, "level", 4, "other"));
        s.Tick(); Assert.Equal(Output.Off, _e.State.Output);
    }

    [Fact]
    public async System.Threading.Tasks.Task GuestServerNeedsTheTokenAndServesNothingElse()
    {
        var s = New();
        using (var g = new GuestServer(s))
        using (var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{g.Port}/") })
        {
            foreach (var file in new[] { "", "app.css", "common.js", "remote.js", "i18n.js", "i18n.json" }) Assert.True((await http.GetAsync(file)).IsSuccessStatusCode, file);
            async System.Threading.Tasks.Task<HttpStatusCode> Post(string token, string body)
            {
                var m = new HttpRequestMessage(HttpMethod.Post, "r") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
                if (token != null) m.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
                return (await http.SendAsync(m)).StatusCode;
            }
            Assert.Equal(HttpStatusCode.Unauthorized, await Post(null, "{}"));
            Assert.Equal(HttpStatusCode.Unauthorized, await Post(new string('A', s.Token.Length), "{}"));
            Assert.Equal(HttpStatusCode.OK, await Post(s.Token, "{\"a\":\"join\",\"client\":\"x\"}"));
            Assert.Equal(HttpStatusCode.BadRequest, await Post(s.Token, "[1"));
            Assert.Equal((HttpStatusCode)413, await Post(s.Token, new string(' ', 3000)));
            Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("")).StatusCode);
            foreach (var path in new[] { "API/5-1s", "API/stop", "index.html", "app.js", "lib/x" })
                Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync(path)).StatusCode);
            Assert.False((await http.GetAsync("..%2fapp.js")).IsSuccessStatusCode);
        }
    }
}

public class LanguageTests
{
    [Fact]
    public void EveryTextIsTranslated()
    {
        var table = Json.Read(System.Text.Encoding.UTF8.GetString(typeof(Lang).Assembly.GetManifestResourceStream("web/i18n.json").ToBytes()));
        string root = AppDomain.CurrentDomain.BaseDirectory;
        while (!System.IO.Directory.Exists(System.IO.Path.Combine(root, "src", "HapticDeck"))) root = System.IO.Path.GetDirectoryName(root);
        root = System.IO.Path.Combine(root, "src", "HapticDeck");
        var missing = new List<string>();
        foreach (var file in System.IO.Directory.GetFiles(root, "*.cs").Concat(System.IO.Directory.GetFiles(System.IO.Path.Combine(root, "web"))))
        {
            string name = System.IO.Path.GetFileName(file), text = System.IO.File.ReadAllText(file);
            if (name == "i18n.json" || name == "i18n.js" || name.EndsWith(".css")) continue;
            // Quoted strings in code; text between tags, data-t blocks and attributes in pages.
            string pattern = name.EndsWith(".html") ? @"data-t[^>]*>(?<t>.+?)</(?:p|li|span)>|""(?<t>[^""<>]*)""|>\s*(?<t>[^<>]+?)\s*<" : @"['""`](?<t>[^'""`\n]*)['""`]";
            if (name.EndsWith(".html")) text = text.Replace("<span id=\"ask-what\"></span> ", "");
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text, pattern))
            {
                string s = m.Groups["t"].Value;
                if (s.Any(c => c >= '\u3040' && c <= '\u9fff' && c != '・') && !table.ContainsKey(s)) missing.Add(name + ": " + s);
            }
        }
        Assert.Empty(missing);
        Assert.All(table, row => Assert.Equal(5, ((object[])row.Value).Count(x => (string)x != "")));
    }

    [Fact]
    public void TextsFollowTheLanguage()
    {
        string before = Lang.Code;
        Assert.False(Lang.Set("xx", save: false));
        Lang.Set("en", save: false); Assert.Equal("Port 80 is in use. Minecraft and other apps cannot take control", Lang.T("ポート{port}は使用中です。Minecraftなどからの操作は使えません", "port", 80));
        Lang.Set("ja", save: false); Assert.Equal("準備中", Lang.T("準備中"));
        Lang.Set(before, save: false);
    }
}

public class LicenseTests
{
    [Fact]
    public void TheExeCarriesTheNoticesOfWhatItIncludes()
    {
        string s = System.Text.Encoding.UTF8.GetString(Assets.Read("web/licenses.txt"));
        Assert.Contains("Copyright (C) Microsoft Corporation", s);
        Assert.Contains("Nonpolynomial Labs", s);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(s, "POSSIBILITY OF SUCH DAMAGE").Count);
    }
}

public class SystemCheckTests
{
    static SystemCheck Good() => new SystemCheck { Build = 22631, Windows = "Windows 11 23H2", Cpu = "x", MemoryGb = 16, Adapter = true, LowEnergy = true, RadioOn = true, SendError = "" };
    static string States(SystemCheck c) => string.Join(" ", c.Judge().Select(i => i.state));

    [Fact]
    public void JudgesWhatIsMissing()
    {
        Assert.Equal("ok ok ok ok ok", States(Good()));
        var c = Good(); c.Build = 17134; c.MemoryGb = 2; Assert.Equal("warn ok warn ok ok", States(c));
        c = Good(); c.Build = 9600; Assert.StartsWith("bad", States(c));
        c = Good(); c.Adapter = c.LowEnergy = c.RadioOn = false; c.SendError = null; Assert.Equal("ok ok ok bad warn", States(c));
        c = Good(); c.LowEnergy = false; c.SendError = null; Assert.Equal("ok ok ok bad warn", States(c));
        c = Good(); c.RadioOn = false; c.SendError = null; Assert.Equal("ok ok ok bad warn", States(c));
        c = Good(); c.BluetoothKnown = false; c.SendError = null; Assert.Equal("ok ok ok warn warn", States(c));
        c = Good(); c.SendError = "NotSupported"; Assert.Equal("ok ok ok ok bad", States(c)); Assert.Equal("NotSupported", c.Judge().Last().values["value"]);
    }
}

static class StreamExtensions
{
    public static byte[] ToBytes(this System.IO.Stream s) { using (s) { var m = new System.IO.MemoryStream(); s.CopyTo(m); return m.ToArray(); } }
}

public class LocalApiTests
{
    [Fact]
    public async System.Threading.Tasks.Task CommandsAndBrowserProtection()
    {
        var d = new FakeDriver();
        using (var e = new Engine(d))
        using (new LocalApi(e, Make.Store(("W", "6-1s")), "127.0.0.1", 45873))
        using (var http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:45873/") })
        {
            async System.Threading.Tasks.Task<int> Get(string path, string header = null, string value = null)
            {
                var m = new HttpRequestMessage(HttpMethod.Get, path);
                if (header != null) m.Headers.TryAddWithoutValidation(header, value);
                return (int)(await http.SendAsync(m)).StatusCode;
            }
            Assert.Equal(200, await Get("API/"));
            Assert.Equal(200, await Get("API/5-1s")); Assert.Equal(Output.Level(5), e.State.Output);
            Assert.Equal(200, await Get("API/M4-1s")); Assert.Equal(Output.Mode(4), e.State.Output);
            Assert.Equal(200, await Get("API/stop")); Assert.Equal(Output.Off, e.State.Output);
            Assert.Equal(200, await Get("API/mode/2")); Assert.Equal(Output.Mode(2), e.State.Output);
            Assert.Equal(200, await Get("API/pattern/w")); Assert.Equal("W", e.State.PatternKey);
            Assert.Equal(200, await Get("API/0-50ms")); Assert.Equal(Output.Off, e.State.Output);
            foreach (var bad in new[] { "API/9-9999h", "API/9-11m", "API/abc", "API/mode/0", "API/mode/x" }) Assert.Equal(400, await Get(bad));
            Assert.Equal(404, await Get("API/pattern/none")); Assert.Equal(404, await Get("other"));
            Assert.Equal(403, await Get("API/9-1s", "Origin", "https://evil.example"));
            Assert.Equal(403, await Get("API/9-1s", "Sec-Fetch-Site", "cross-site"));
            Assert.Equal(200, await Get("API/stop", "Sec-Fetch-Site", "none"));
            Assert.Equal(403, await Get("API/9-1s", "Host", "evil.example"));
            Assert.Equal(Output.Off, e.State.Output);
        }
    }
}
