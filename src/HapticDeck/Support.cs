using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Text.Json;
using System.Text.Encodings.Web;

namespace HapticDeck
{
    public static class Log
    {
        public static bool Verbose;
        public static void Info(string m) { if (Verbose) Write("INFO", m); }
        public static void Warn(string m) => Write("WARN", m);
        static void Write(string level, string m)
        {
            try { Console.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff") + " " + level + " " + m); }
            catch (IOException) { }
        }
    }

    public static class Json
    {
        // Keep non-ASCII (Japanese and the like) and characters such as < > & readable, as the old serializer did.
        static readonly JsonSerializerOptions WriteOptions = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        public static string Write(object value) => JsonSerializer.Serialize(value, WriteOptions);

        public static Dictionary<string, object> Read(string text, int longest = 2 << 20)
        {
            try
            {
                using (var doc = JsonDocument.Parse(text))
                    return Node(doc.RootElement) as Dictionary<string, object> ?? new Dictionary<string, object>();
            }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException || e is JsonException) { return new Dictionary<string, object>(); }
        }

        /// <summary>Turns parsed JSON into the same shapes the old serializer produced: maps, object[] arrays and int/bool/string values.</summary>
        static object Node(JsonElement e)
        {
            switch (e.ValueKind)
            {
                case JsonValueKind.Object:
                    var map = new Dictionary<string, object>();
                    foreach (var p in e.EnumerateObject()) map[p.Name] = Node(p.Value);
                    return map;
                case JsonValueKind.Array:
                    var list = new List<object>();
                    foreach (var x in e.EnumerateArray()) list.Add(Node(x));
                    return list.ToArray();
                case JsonValueKind.String: return e.GetString();
                case JsonValueKind.True: return true;
                case JsonValueKind.False: return false;
                case JsonValueKind.Number:
                    if (e.TryGetInt32(out int i)) return i;
                    if (e.TryGetInt64(out long l)) return l;
                    return e.GetDouble();
                default: return null;
            }
        }

        public static string Str(this Dictionary<string, object> d, string key) => d.TryGetValue(key, out var v) ? v as string : null;
        public static int Int(this Dictionary<string, object> d, string key, int fallback = 0) => d.TryGetValue(key, out var v) && v is int i ? i : fallback;
        public static bool Bool(this Dictionary<string, object> d, string key) => d.TryGetValue(key, out var v) && v is bool b && b;
    }

    /// <summary>Texts for the user. The Japanese text is the key into web/i18n.json, shared with the pages.</summary>
    public static class Lang
    {
        static readonly string[] Codes = { "ja", "en", "zh", "ko", "es", "tl" };
        static readonly Dictionary<string, object> Table = Json.Read(System.Text.Encoding.UTF8.GetString(Assets.Read("web/i18n.json")));
        static string Saved => Path.Combine(Assets.DataDir, "language.txt");
        static volatile string _code = Load();

        public static string Code => _code;

        static string Load()
        {
            string code = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            try { if (File.Exists(Saved)) code = File.ReadAllText(Saved).Trim(); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            if (code == "fil") code = "tl"; // how Windows calls Tagalog
            return Array.IndexOf(Codes, code) < 0 ? "en" : code;
        }

        /// <returns>false for an unknown language</returns>
        public static bool Set(string code, bool save = true)
        {
            if (Array.IndexOf(Codes, code) < 0) return false;
            _code = code;
            if (!save) return true;
            try { Directory.CreateDirectory(Assets.DataDir); File.WriteAllText(Saved, code); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Log.Warn(e.Message); }
            return true;
        }

        public static string T(string text, string name = null, object value = null)
        {
            int column = Array.IndexOf(Codes, _code) - 1;
            string s = column >= 0 && Table.TryGetValue(text, out var row) ? (string)((object[])row)[column] : text;
            return name == null ? s : s.Replace("{" + name + "}", Convert.ToString(value));
        }
    }

    /// <summary>Whether the user has accepted the disclaimer. Raise the number when its meaning changes.</summary>
    public static class Consent
    {
        static string Saved => Path.Combine(Assets.DataDir, "agreed-1");
        static volatile bool _given = File.Exists(Saved);
        public static bool Given => _given;

        public static void Give()
        {
            _given = true;
            try { Directory.CreateDirectory(Assets.DataDir); File.WriteAllText(Saved, ""); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Log.Warn(e.Message); }
        }
    }

    public static class Assets
    {
        public static byte[] Read(string name)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (s == null) return null;
                var m = new MemoryStream();
                s.CopyTo(m);
                return m.ToArray();
            }
        }

        public static string TypeOf(string name) =>
            name.EndsWith(".html") ? "text/html; charset=utf-8" :
            name.EndsWith(".css") ? "text/css; charset=utf-8" :
            name.EndsWith(".js") ? "text/javascript; charset=utf-8" :
            name.EndsWith(".txt") ? "text/plain; charset=utf-8" :
            name.EndsWith(".json") ? "application/json; charset=utf-8" : "application/octet-stream";

        /// <summary>Named before the app was called HapticDeck. Kept, so that everybody keeps their settings and programs.</summary>
        public static readonly string DataDir =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HapticDeckController");
    }

    /// <summary>Minimal request loop shared by the local API and the guest page.</summary>
    public abstract class HttpHost : IDisposable
    {
        readonly HttpListener _listener = new HttpListener { IgnoreWriteExceptions = true };

        protected void Listen(params string[] prefixes)
        {
            foreach (var p in prefixes) _listener.Prefixes.Add(p);
            _listener.Start();
            new Thread(() =>
            {
                while (_listener.IsListening)
                {
                    HttpListenerContext c;
                    try { c = _listener.GetContext(); }
                    catch (Exception e) when (e is HttpListenerException || e is ObjectDisposedException || e is InvalidOperationException) { return; }
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        try { Handle(c); }
                        catch (Exception e)
                        {
                            Log.Warn("HTTP: " + e.Message);
                            try { c.Response.Abort(); } catch (Exception) { }
                        }
                    });
                }
            }) { IsBackground = true, Name = "http" }.Start();
        }

        protected abstract void Handle(HttpListenerContext c);

        protected static void Reply(HttpListenerContext c, int status, object json) =>
            Reply(c, status, Encoding.UTF8.GetBytes(Json.Write(json)), "application/json; charset=utf-8");

        protected static void Reply(HttpListenerContext c, int status, byte[] body, string type)
        {
            var r = c.Response;
            r.StatusCode = status;
            r.ContentType = type;
            r.Headers["Cache-Control"] = "no-store";
            r.Headers["X-Content-Type-Options"] = "nosniff";
            r.ContentLength64 = body.Length;
            if (c.Request.HttpMethod != "HEAD") r.OutputStream.Write(body, 0, body.Length);
            r.Close();
        }

        public void Dispose() { try { _listener.Close(); } catch (Exception) { } }
    }
}
