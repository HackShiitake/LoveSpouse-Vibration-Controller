using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using LoveSpouse;
using Xunit;

public class SpsTests
{
    static SpsZone Zone(string prefix, params (string, double)[] v)
    {
        var z = SpsZone.For("OGB/" + prefix + "/x/y", out _); foreach (var (k, n) in v) z.Set(k, n); return z;
    }

    [Fact]
    public void Names()
    {
        Assert.Equal("socket/Hips", SpsZone.For("OGB/Orf/Hips/PenOthersNewRoot", out var v).Id); Assert.Equal("PenOthersNewRoot", v);
        Assert.Equal("plug/A", SpsZone.For("OGB/Pen/A/PenOthers", out _).Id); Assert.Equal("plug/A", SpsZone.For("OGB/Plug/A/DepthSelf", out _).Id);
        Assert.Equal("socket/B", SpsZone.For("OGB/Socket/B/DepthOthers_CollisionTag_SPS/Plug/Public", out v).Id); Assert.Equal("DepthOthers_CollisionTag_SPS/Plug/Public", v);
        Assert.Equal("touch/T", SpsZone.For("VFH/Zone/Touch/T/Self", out _).Id);
        foreach (var no in new[] { "OGB/Version/11", "OGB/Enabled", "VFH/Version/9", "OGB/Orf/x", "Viseme", "OGB/Other/x/y", "" }) Assert.Null(SpsZone.For(no, out _));
    }

    [Fact]
    public void OlderAvatars()
    {
        Assert.Equal(0.4, Zone("Pen", ("PenOthers", 0.4)).Depth(false)); Assert.Equal(0, Zone("Pen", ("PenOthers", 0.4)).Depth(true));
        Assert.Equal(0, Zone("Orf", ("PenOthers", 0.4), ("PenOthersClose", 0)).Depth(false)); Assert.Equal(0.4, Zone("Orf", ("PenOthers", 0.4), ("PenOthersClose", 1)).Depth(false));

        var z = Zone("Orf"); // 20 cm long, coming nearer; the two values never arrive together
        void At(double tip) { z.Set("PenOthersNewRoot", Math.Max(0, 1 - (tip + 0.2))); z.Set("PenOthersNewTip", Math.Max(0, Math.Min(1, 1 - tip))); }
        for (double tip = 0.5; tip > 0.02; tip -= 0.04) { At(tip); Assert.Equal(0, z.Depth(false)); }
        At(-0.05); Assert.InRange(z.Depth(false), 0.15, 0.35); At(-0.1); Assert.InRange(z.Depth(false), 0.4, 0.6); At(-0.2); Assert.InRange(z.Depth(false), 0.95, 1);
        z.Set("PenOthersNewRoot", 0); z.Set("PenOthersNewTip", 0); Assert.Equal(0, z.Depth(false));

        Assert.Equal(0, Zone("Orf", ("TouchOthers", 0.7)).Touch(false)); Assert.Equal(0.7, Zone("Orf", ("TouchOthers", 0.7), ("TouchOthersClose", 1)).Touch(false));
        Assert.Equal(0.3, Zone("Orf", ("FrotOthers", 0.3)).Touch(false)); Assert.Equal(0, Zone("Pen", ("FrotOthers", 0.3)).Touch(false));
    }

    [Fact]
    public void NewerAvatars()
    {
        Assert.Equal(0.75, Zone("Socket", ("DepthOthers", 1), ("DepthOthers_PointSeparation", 0.05), ("DepthOthers_SenderLossyScaleZ", 0.2), ("DepthOthers_CollisionTag_SPS/Plug/P", 1)).Depth(false), 6);
        Assert.Equal(0, Zone("Socket", ("DepthOthers", 0), ("DepthOthers_PointSeparation", -1), ("DepthOthers_SenderLossyScaleZ", 0.2), ("DepthOthers_CollisionTag_SPS/Plug/P", 1)).Depth(false));
        Assert.Equal(0.5, Zone("Plug", ("LengthMult1", 0.1), ("LengthMult2", 2), ("DepthSelf", 0.5), ("DepthSelf_PointSeparation", 0.1)).Depth(true), 6);
        var old = Zone("Socket", ("DepthRadius", 0.4), ("DepthOthers", 0.5), ("DepthOthers_PointSeparation", 0.4)); // an older plug of 20 cm
        Assert.Equal(0, old.Depth(false)); old.Set("DepthOthers", 1); old.Set("DepthOthers_PointSeparation", 0.05); Assert.Equal(0.75, old.Depth(false), 6);
        Assert.Equal(0.6, Zone("Touch", ("Others", 0.6)).Touch(false));
    }

    [Fact]
    public void Packets()
    {
        var one = Osc.Parse(Osc.Message("/avatar/parameters/x", 0.5)).Single(); Assert.Equal("/avatar/parameters/x", one.Key); Assert.Equal(0.5, one.Value);
        Assert.Equal(true, Osc.Parse(Osc.Message("/a", true)).Single().Value); Assert.Equal("avtr_1", Osc.Parse(Osc.Message("/avatar/change", "avtr_1")).Single().Value);
        byte[] a = Osc.Message("/a", 1.0), b = Osc.Message("/bcd", false), head = Encoding.ASCII.GetBytes("#bundle\0").Concat(new byte[8]).ToArray();
        var bundle = head.Concat(new byte[] { 0, 0, 0, (byte)a.Length }).Concat(a).Concat(new byte[] { 0, 0, 0, (byte)b.Length }).Concat(b).ToArray();
        Assert.Equal(new[] { "/a", "/bcd" }, Osc.Parse(bundle).Select(m => m.Key));
        var random = new Random(1); // nothing a stranger sends may throw
        for (int i = 0; i < 20000; i++) { var d = bundle.Take(random.Next(bundle.Length + 1)).ToArray(); for (int k = 0; k < 3 && d.Length > 0; k++) d[random.Next(d.Length)] = (byte)random.Next(256); Osc.Parse(d).Count(); }
        var p = Mdns.Packet("X", 4660); Assert.Equal(1, p[7]); Assert.Equal(3, p[11]); Assert.Contains("_oscjson", Encoding.ASCII.GetString(p)); Assert.Equal(new byte[] { 127, 0, 0, 1 }, p.Skip(p.Length - 4));
    }
}

public class MdnsTests
{
    [Fact]
    public void AnnouncementNamesThePort() // on the loopback network only
    {
        using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
        {
            s.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true); s.Bind(new IPEndPoint(IPAddress.Any, 5353)); s.ReceiveTimeout = 3000;
            s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.AddMembership, new MulticastOption(IPAddress.Parse("224.0.0.251"), IPAddress.Loopback));
            Mdns.Announce(4661, IPAddress.Loopback); var d = new byte[1500]; int n;
            do n = s.Receive(d); while (!Encoding.ASCII.GetString(d, 0, n).Contains("OSCApp-4661"));
            int at = 12; string Name() { var p = new List<string>(); while (d[at] != 0) { p.Add(Encoding.ASCII.GetString(d, at + 1, d[at])); at += d[at] + 1; } at++; return string.Join(".", p); }
            int Short() => d[at++] << 8 | d[at++];
            var seen = new List<string>();
            while (at < n)
            {
                string name = Name(); int type = Short(); Short(); Short(); Short(); int end = Short(); end += at;
                if (type == 33) { Short(); Short(); name += ":" + Short(); }
                string data = type == 12 || type == 33 ? Name() : type == 1 ? string.Join(".", d.Skip(at).Take(4)) : Encoding.ASCII.GetString(d, at + 1, d[at]);
                seen.Add(type + " " + name + " " + data); if (type == 1 || type == 16) at = end; Assert.Equal(end, at);
            }
            Assert.Equal(new[] { "12 _oscjson._tcp.local OSCApp-4661._oscjson._tcp.local", "33 OSCApp-4661._oscjson._tcp.local:4661 OSCApp-4661.local", "16 OSCApp-4661._oscjson._tcp.local txtvers=1", "1 OSCApp-4661.local 127.0.0.1" }, seen);
        }
    }
}

public class VrchatLinkTests : IDisposable
{
    /// <summary>The game: a log, an OSCQuery page and OSC.</summary>
    sealed class Game : HttpHost
    {
        public readonly string Folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")); public readonly UdpClient Osc = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)); public string Tree = "{}";
        public Game()
        {
            var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); int port = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop(); Listen($"http://127.0.0.1:{port}/");
            Directory.CreateDirectory(Folder); File.WriteAllText(Path.Combine(Folder, "output_log_1.txt"), "x\nAdvertising Service VRChat-Client-1 of type OSCQuery on " + port + "\n");
        }
        protected override void Handle(HttpListenerContext c)
        {
            if (c.Request.Url.Query == "?HOST_INFO") Reply(c, 200, new { NAME = "VRChat-Client-1", OSC_IP = "127.0.0.1", OSC_PORT = ((IPEndPoint)Osc.Client.LocalEndPoint).Port });
            else Reply(c, 200, Encoding.UTF8.GetBytes(Tree), "application/json");
        }
        public void Close() { Dispose(); Osc.Close(); Directory.Delete(Folder, true); }
    }

    readonly Game _game = new Game(); readonly AutomationTests.Room _r = new AutomationTests.Room(null, "47L127000"); readonly VrchatLink _v; readonly UdpClient _out = new UdpClient();
    public VrchatLinkTests() { _v = new VrchatLink(_r.Engine, _r.Main, _r.Rack, null, _game.Folder, false); _r.Auto.Vrchat = _v; }
    public void Dispose() { _v.Dispose(); _r.Dispose(); _out.Close(); try { _game.Close(); } catch (ObjectDisposedException) { } }
    void Say(string name, object value) { var b = Osc.Message(name.StartsWith("/") ? name : "/avatar/parameters/" + name, value); _out.Send(b, b.Length, new IPEndPoint(IPAddress.Loopback, _v.Port)); }
    static bool Soon(Func<bool> f, int ms = 2000) => SpinWait.SpinUntil(f, ms);
    static Dictionary<string, object> D(string json) => Json.Read(json.Replace('\'', '"'));
    string Phase => Json.Read(Json.Write(_v.State)).Str("phase");

    [Fact]
    public void ContactsDriveTheChosenDevices()
    {
        Assert.Equal(0, _v.Port); // closed until it is wanted
        _v.Set("1", D("{'zone':'plug/P','react':'depth','low':2,'high':6}")); _v.Set("main", D("{'zone':'socket','low':1,'high':10}")); _v.Set(D("{'enabled':true}"));
        Say("OGB/Pen/P/PenOthers", 1.0); Assert.True(Soon(() => _r.Of(1).State.Output.Value == 6)); Assert.Equal(0, _r.Level);
        Say("OGB/Pen/P/PenOthers", 0.5); Assert.True(Soon(() => _r.Of(1).State.Output.Value == 4)); Assert.Equal("vrchat", _r.Of(1).State.Source);
        Say("OGB/Orf/S/PenSelf", 1.0); Thread.Sleep(200); Assert.Equal(0, _r.Level); _v.Set(D("{'self':true}")); Assert.True(Soon(() => _r.Level == 10));
        _r.Engine.SetLimit(3); Assert.True(Soon(() => _r.Level == 3)); _r.Engine.SetLimit(10);

        // A stop stays a stop, even though the contact goes on and changes.
        _v.Pause(); Assert.Equal(0, _r.Level); Assert.Equal(0, _r.Of(1).State.Output.Value);
        Say("OGB/Pen/P/PenOthers", 0.9); Thread.Sleep(250); Assert.Equal(0, _r.Of(1).State.Output.Value);
        _v.Resume(); Assert.True(Soon(() => _r.Of(1).State.Output.Value > 4));
        Say("/avatar/change", "avtr_x"); Assert.True(Soon(() => _r.Of(1).State.Output.Value == 0 && _r.Level == 0));

        _r.Engine.SetLevel(5, "local"); Say("OGB/Pen/P/PenOthers", 1.0); Assert.True(Soon(() => _r.Of(1).State.Output.Value == 6)); _v.Set(D("{'enabled':false}"));
        Assert.Equal(0, _r.Of(1).State.Output.Value); Assert.Equal(5, _r.Level); Assert.Equal(0, _v.Port); // what somebody else plays is left alone
    }

    [Fact]
    public void MovementFades()
    {
        _v.Set("main", D("{'zone':'*','react':'move','low':1,'high':10}")); _v.Set(D("{'enabled':true}"));
        Say("OGB/Pen/P/PenOthers", 0.5); Assert.True(Soon(() => _r.Level > 2)); Assert.True(Soon(() => _r.Level == 0)); // resting inside
        for (int i = 0; i < 12; i++) { Say("OGB/Pen/P/PenOthers", i % 2 == 0 ? 1.0 : 0.0); Thread.Sleep(60); }
        Assert.Equal(10, _r.Level);
    }

    [Fact]
    public async System.Threading.Tasks.Task FindsTheGameAndNoticesWhenItIsGone()
    {
        _game.Tree = "{\"FULL_PATH\":\"/\",\"CONTENTS\":{\"avatar\":{\"FULL_PATH\":\"/avatar\",\"CONTENTS\":{\"a\":{\"FULL_PATH\":\"/avatar/parameters/OGB/Plug/P/LengthMult2\",\"VALUE\":[0.2]},\"b\":{\"FULL_PATH\":\"/avatar/parameters/OGB/Plug/P/LengthMult1\",\"VALUE\":[1]},\"c\":{\"FULL_PATH\":\"/avatar/parameters/OGB/Plug/P/DepthOthers\",\"VALUE\":[1]},\"d\":{\"FULL_PATH\":\"/avatar/parameters/OGB/Plug/P/DepthOthers_PointSeparation\",\"VALUE\":[0]}}}}}";
        _v.Set(D("{'enabled':true}")); Assert.True(Soon(() => Phase == "found", 4000)); Assert.True(Soon(() => Json.Write(_v.State).Contains("plug/P"))); Assert.Equal(0, _r.Level); // the list may be out of date
        _game.Osc.Client.ReceiveTimeout = 6000; var from = new IPEndPoint(IPAddress.Any, 0); var hello = Osc.Parse(_game.Osc.Receive(ref from)).Single();
        Assert.Equal("/avatar/parameters/OGB/Enabled", hello.Key); Assert.Equal(true, hello.Value);
        using (var http = new HttpClient())
        {
            Assert.Equal(_v.Port, Json.Read(await http.GetStringAsync($"http://127.0.0.1:{_v.Port}/?HOST_INFO")).Int("OSC_PORT")); Assert.Contains("/avatar/change", await http.GetStringAsync($"http://127.0.0.1:{_v.Port}/"));
        }
        Say("OGB/Plug/P/DepthOthers", 1.0); Say("OGB/Plug/P/DepthOthers_PointSeparation", 0.1); Assert.True(Soon(() => _r.Level >= 5)); Assert.Equal("live", Phase);
        _game.Dispose(); Assert.True(Soon(() => _r.Level == 0, 9000)); // long before the 15 seconds of silence
    }

    [Fact]
    public void ProgramsSeeItAsASensor()
    {
        _r.Save("{'t':'until','most':0,'if':{'c':'sense','d':'vrchat','s':'depth','op':'gt','v':40}},{'t':'level','d':'1','v':7},{'t':'wait','v':60}");
        Assert.False(_r.Auto.Start("p")); Assert.Contains("VRChat", _r.Auto.ErrorOf("p"));
        _v.Set("main", D("{'zone':''}")); _v.Set(D("{'enabled':true}")); Assert.True(_r.Auto.Start("p"));
        Say("OGB/Pen/P/PenOthers", 0.3); Thread.Sleep(200); Assert.Equal(0, _r.Of(1).State.Output.Value); Assert.Contains("\"plug/P\":30", Json.Write(_r.Auto.Live));
        Say("OGB/Pen/P/PenOthers", 0.5); Assert.True(Soon(() => _r.Of(1).State.Output.Value == 7)); Assert.Equal(0, _r.Level);
        _v.Set(D("{'enabled':false}")); Assert.True(Soon(() => !_r.Auto.Running("p") && _r.Of(1).State.Output.Value == 0));
    }

    [Fact]
    public void SettingsAreKept()
    {
        string file = Path.Combine(_game.Folder, "v.json");
        using (var v = new VrchatLink(_r.Engine, _r.Main, _r.Rack, file, _game.Folder, false)) { v.Set(D("{'self':true,'touch':false}")); v.Set("1", D("{'zone':'touch','react':'nonsense','low':-4,'high':99}")); }
        using (var v = new VrchatLink(_r.Engine, _r.Main, _r.Rack, file, _game.Folder, false)) { string s = Json.Write(v.State); Assert.Contains("\"self\":true,\"touch\":false", s); Assert.Contains("\"zone\":\"touch\",\"react\":\"depth\",\"low\":0,\"high\":10", s); }
    }
}
