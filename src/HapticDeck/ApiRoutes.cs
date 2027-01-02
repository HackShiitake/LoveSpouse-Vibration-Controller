using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace HapticDeck
{
    /// <summary>
    /// Where calls of the HTTP API go: "main", "all", "d:" + a device of the rack, or "p:" + a program.
    /// A target that no longer exists is kept and moves nothing; it never falls back to another device.
    /// </summary>
    public sealed class ApiRoutes
    {
        public static readonly string[] Kinds = { "level", "mode", "pattern" };
        readonly object _gate = new object();
        readonly Dictionary<string, string> _to = Kinds.ToDictionary(k => k, k => "main");
        readonly string _file;

        public event Action Changed;

        /// <param name="file">Where the choice is kept; null to forget it.</param>
        public ApiRoutes(string file = null)
        {
            _file = file;
            try
            {
                if (_file == null || !File.Exists(_file)) return;
                var saved = Json.Read(File.ReadAllText(_file));
                foreach (var k in Kinds) if (Valid(saved.Str(k))) _to[k] = saved.Str(k);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Log.Warn(e.Message); }
        }

        static bool Valid(string t) => t == "main" || t == "all" || t != null && t.Length > 2 && t.Length <= 42 && (t.StartsWith("d:") || t.StartsWith("p:"));

        public string this[string kind] { get { lock (_gate) return _to[kind]; } }

        public bool Set(string kind, string target)
        {
            if (!Kinds.Contains(kind) || !Valid(target)) return false;
            lock (_gate)
            {
                _to[kind] = target;
                if (_file != null)
                    try { Directory.CreateDirectory(Path.GetDirectoryName(_file)); File.WriteAllText(_file, Json.Write(_to)); }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Log.Warn(e.Message); }
            }
            Changed?.Invoke();
            return true;
        }

        public object State { get { lock (_gate) return new Dictionary<string, string>(_to); } }
    }
}
