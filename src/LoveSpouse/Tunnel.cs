using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using static LoveSpouse.Lang;

namespace LoveSpouse
{
    /// <summary>
    /// A Cloudflare quick tunnel: an outgoing connection that gives a local port a temporary
    /// https address. Needs no account, port forwarding or firewall change.
    /// </summary>
    public sealed class Tunnel : IDisposable
    {
        const string Release = "https://api.github.com/repos/cloudflare/cloudflared/releases/latest";
        const string Asset = "cloudflared-windows-amd64.exe";
        static readonly Regex Address = new Regex(@"https://[a-z0-9]+(?:-[a-z0-9]+)+\.trycloudflare\.com");

        readonly CancellationTokenSource _cancel = new CancellationTokenSource();
        Process _process;

        public event Action Exited;

        static string Installed => Path.Combine(Assets.DataDir, "cloudflared.exe");

        static string Find()
        {
            if (File.Exists(Installed)) return Installed;
            return (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')
                .Where(d => d.Length > 0 && Path.IsPathRooted(d) && d.IndexOfAny(Path.GetInvalidPathChars()) < 0)
                .Select(d => Path.Combine(d, "cloudflared.exe")).FirstOrDefault(File.Exists);
        }

        public static bool NeedsDownload => Find() == null;

        /// <summary>
        /// Blocks until the public address works. Returns it without a trailing slash.
        /// Progress is a stage name and a rough overall percentage.
        /// </summary>
        public string Open(int port, Action<string, int> progress)
        {
            string exe = Find() ?? Download(progress);
            _cancel.Token.ThrowIfCancellationRequested();
            progress(T("URLを発行中"), 32);

            // An empty config keeps a user's own cloudflared setup from interfering.
            Directory.CreateDirectory(Assets.DataDir);
            string config = Path.Combine(Assets.DataDir, "tunnel.yml");
            File.WriteAllText(config, "");

            var p = new Process
            {
                StartInfo = new ProcessStartInfo(exe,
                    $"tunnel --no-autoupdate --config \"{config}\" --url http://127.0.0.1:{port} --http-host-header 127.0.0.1:{port}")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true },
                EnableRaisingEvents = true,
            };
            string url = null, lastError = null;
            using (var ready = new ManualResetEventSlim())
            {
                void Signal() { try { ready.Set(); } catch (ObjectDisposedException) { } }
                p.ErrorDataReceived += (_, e) =>
                {
                    if (e.Data == null) return;
                    Log.Info("cloudflared: " + e.Data);
                    var m = Address.Match(e.Data);
                    if (m.Success && m.Value != "https://api.trycloudflare.com") url = m.Value;
                    if (e.Data.Contains(" ERR ")) lastError = e.Data;
                    if (e.Data.Contains("Registered tunnel connection")) Signal();
                };
                p.Exited += (_, e) => { Signal(); if (!_cancel.IsCancellationRequested) Exited?.Invoke(); };
                p.Start();
                _process = p;
                ChildJob.Add(p);
                if (_cancel.IsCancellationRequested) Kill();
                p.BeginErrorReadLine();
                ready.Wait(TimeSpan.FromSeconds(40), _cancel.Token);
            }
            if (url == null || p.HasExited)
            {
                Log.Warn("cloudflared: " + lastError);
                Kill();
                throw new IOException(T("リンクを作れませんでした。インターネット接続を確認して、少し待ってからもう一度試してください"));
            }
            WaitUntilLive(new Uri(url).Host, progress);
            return url;
        }

        /// <summary>
        /// Cloudflare announces the address up to a couple of minutes before it exists. Opening it
        /// too early makes the visitor's DNS remember "no such host", so hold it back until it works.
        /// Checks bypass the system resolver for the same reason.
        /// </summary>
        void WaitUntilLive(string host, Action<string, int> progress)
        {
            var clock = Stopwatch.StartNew();
            bool edge = false, dns = false;
            while (clock.Elapsed < TimeSpan.FromMinutes(4))
            {
                // How long this takes is unknown, so approach the end without reaching it.
                if (dns) progress(T("接続を確認中"), 96);
                else progress(T("URLを検証中"), 40 + (int)(54 * (1 - Math.Exp(-clock.Elapsed.TotalSeconds / 45))));
                if (!dns) dns = LiveCheck.InDns(host);
                if (dns && !edge) edge = LiveCheck.AtEdge(host);
                if (dns && edge) { Log.Info("share link live after " + (int)clock.Elapsed.TotalSeconds + " s"); return; }
                if (_process.HasExited) break;
                if (_cancel.Token.WaitHandle.WaitOne(1500)) _cancel.Token.ThrowIfCancellationRequested();
            }
            Kill();
            throw new IOException(T("URLが有効になりませんでした。少し待ってからもう一度試してください"));
        }

        string Download(Action<string, int> progress)
        {
            progress(T("共有用の部品をダウンロード中（初回だけ）"), 2);
            Directory.CreateDirectory(Assets.DataDir);
            string temp = Path.Combine(Assets.DataDir, "cloudflared." + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) })
                {
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("LoveSpouseController/3");
                    var release = Json.Read(http.GetStringAsync(Release).GetAwaiter().GetResult());
                    var asset = ((object[])release["assets"]).Cast<Dictionary<string, object>>().First(a => a.Str("name") == Asset);
                    string digest = asset.Str("digest"), link = asset.Str("browser_download_url");
                    if (digest == null || !digest.StartsWith("sha256:") || link == null || !link.StartsWith("https://github.com/cloudflare/cloudflared/"))
                        throw new IOException(T("ダウンロード元を確認できませんでした"));

                    using (var r = http.GetAsync(link, HttpCompletionOption.ResponseHeadersRead, _cancel.Token).GetAwaiter().GetResult())
                    {
                        r.EnsureSuccessStatusCode();
                        long total = r.Content.Headers.ContentLength ?? 0, done = 0;
                        int shown = -1;
                        using (var src = r.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                        using (var dst = File.Create(temp))
                        {
                            var buffer = new byte[1 << 16];
                            for (int n; (n = src.Read(buffer, 0, buffer.Length)) > 0;)
                            {
                                _cancel.Token.ThrowIfCancellationRequested();
                                dst.Write(buffer, 0, n);
                                done += n;
                                int percent = total > 0 ? (int)(done * 100 / total) : 0;
                                if (percent / 5 != shown) { shown = percent / 5; progress(T("共有用の部品をダウンロード中（初回だけ）"), 2 + percent * 28 / 100); }
                            }
                        }
                    }
                    string actual;
                    using (var sha = SHA256.Create())
                    using (var f = File.OpenRead(temp)) actual = BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
                    if (actual != digest.Substring(7).ToLowerInvariant()) throw new IOException(T("ダウンロードしたファイルが壊れています。もう一度試してください"));
                }
                if (!File.Exists(Installed)) File.Move(temp, Installed);
                return Installed;
            }
            catch (HttpRequestException e) { throw new IOException(T("ダウンロードできませんでした。インターネット接続を確認してください"), e); }
            finally { try { File.Delete(temp); } catch (IOException) { } }
        }

        void Kill()
        {
            var p = _process;
            try { if (p != null && !p.HasExited) p.Kill(); } catch (Exception e) when (e is InvalidOperationException || e is System.ComponentModel.Win32Exception) { }
        }

        public void Dispose() { _cancel.Cancel(); Kill(); }
    }

    static class LiveCheck
    {
        /// <summary>Asks Cloudflare's own name server, over UDP, whether the host exists yet.</summary>
        public static bool InDns(string host)
        {
            try
            {
                var q = new List<byte> { 0x4C, 0x53, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
                foreach (var label in host.Split('.')) { q.Add((byte)label.Length); q.AddRange(Encoding.ASCII.GetBytes(label)); }
                q.AddRange(new byte[] { 0, 0, 1, 0, 1 });
                using (var udp = new UdpClient(AddressFamily.InterNetwork))
                {
                    udp.Client.ReceiveTimeout = 2000;
                    udp.Connect(V4("marjory.ns.cloudflare.com"), 53);
                    udp.Send(q.ToArray(), q.Count);
                    IPEndPoint from = null;
                    var r = udp.Receive(ref from);
                    return r.Length > 8 && r[0] == 0x4C && r[1] == 0x53 && (r[3] & 15) == 0 && (r[6] | r[7]) != 0;
                }
            }
            catch (SocketException e)
            {
                Log.Info("DNS cannot be checked directly: " + e.SocketErrorCode);
                return true; // blocked network: rely on the edge check alone
            }
        }

        /// <summary>Loads the page through a Cloudflare edge server without looking the host up.</summary>
        public static bool AtEdge(string host)
        {
            try
            {
                using (var tcp = new TcpClient(AddressFamily.InterNetwork) { ReceiveTimeout = 5000, SendTimeout = 5000 })
                {
                    if (!tcp.ConnectAsync(V4("api.trycloudflare.com"), 443).Wait(5000)) return false;
                    using (var tls = new SslStream(tcp.GetStream()))
                    {
                        tls.AuthenticateAsClient(host);
                        var ask = Encoding.ASCII.GetBytes("HEAD / HTTP/1.1\r\nHost: " + host + "\r\nConnection: close\r\n\r\n");
                        tls.Write(ask, 0, ask.Length);
                        using (var r = new StreamReader(tls, Encoding.ASCII)) return (r.ReadLine() ?? "").Contains(" 200 ");
                    }
                }
            }
            catch (Exception e) when (e is IOException || e is SocketException || e is AggregateException || e is System.Security.Authentication.AuthenticationException) { return false; }
        }

        static IPAddress V4(string host) => Dns.GetHostAddresses(host).First(a => a.AddressFamily == AddressFamily.InterNetwork);
    }

    /// <summary>Windows closes the tunnel for us even if this app crashes.</summary>
    static class ChildJob
    {
        static readonly IntPtr Job = Create();

        public static void Add(Process p) { if (Job != IntPtr.Zero) AssignProcessToJobObject(Job, p.Handle); }

        static IntPtr Create()
        {
            var job = CreateJobObject(IntPtr.Zero, null);
            var info = new Extended();
            info.Basic.LimitFlags = 0x2000; // KILL_ON_JOB_CLOSE
            SetInformationJobObject(job, 9, ref info, Marshal.SizeOf(info));
            return job;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Basic { public long A, B; public uint LimitFlags; public UIntPtr C, D; public uint E; public UIntPtr F; public uint G, H; }
        [StructLayout(LayoutKind.Sequential)]
        struct Extended { public Basic Basic; public ulong I1, I2, I3, I4, I5, I6; public UIntPtr M1, M2, M3, M4; }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr a, string name);
        [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr job, int type, ref Extended info, int size);
        [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    }
}
