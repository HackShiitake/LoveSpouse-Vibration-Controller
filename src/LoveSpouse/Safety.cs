using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LoveSpouse
{
    /// <summary>
    /// The protective values, and developer mode, which is the only way to change them. Only the
    /// app's own window can do that: neither the HTTP API nor guests reach this class.
    /// </summary>
    public static class Safety
    {
        public sealed class Rule
        {
            public string Id, Label, Unit;
            public int Default, Min, Max;
            /// <summary>What 0 means, when it is special.</summary>
            public string Zero;
        }

        const int Day = 86400;
        const string NoStop = "0 = 自動で止めない";

        public static readonly Rule[] Rules =
        {
            new Rule { Id = "inflate", Label = "「ふくらませる」を自動で止める", Unit = "秒", Default = 3, Max = Day, Zero = NoStop },
            new Rule { Id = "deflate", Label = "「空気を抜く」を自動で止める", Unit = "秒", Default = 10, Max = Day, Zero = NoStop },
            new Rule { Id = "squirt", Label = "「噴射」を自動で止める", Unit = "秒", Default = 1, Max = Day, Zero = NoStop },
            new Rule { Id = "guestLost", Label = "相手の通信が切れてから止めるまで", Unit = "秒", Default = 8, Min = 1, Max = Day },
            new Rule { Id = "lockMax", Label = "停止ロックの最長時間", Unit = "分", Default = 30, Min = 1, Max = 1440 },
            new Rule { Id = "shareMax", Label = "共有URLの最長時間", Unit = "分", Default = 240, Min = 5, Max = 10080 },
            new Rule { Id = "guests", Label = "共有の最大人数", Unit = "人", Default = 10, Min = 1, Max = 100 },
            new Rule { Id = "wrong", Label = "パスワードを間違えられる回数", Unit = "回", Default = 5, Min = 1, Max = 1000000 },
            new Rule { Id = "wrongWait", Label = "間違えたあとの待ち時間", Unit = "秒", Default = 30, Max = Day },
            new Rule { Id = "api", Label = "HTTP APIの1回の最長時間", Unit = "秒", Default = 600, Min = 1, Max = Day },
            new Rule { Id = "reconnect", Label = "切れた玩具につなぎ直す時間", Unit = "秒", Default = 60, Max = Day },
            new Rule { Id = "extras", Label = "接続したら振動以外も確認なしで使う", Default = 0, Max = 1 },
        };

        static readonly object Gate = new object();
        static readonly Dictionary<string, int> Values = new Dictionary<string, int>();
        static bool _developer; static string _file;

        public static event Action Changed;
        public static bool Developer { get { lock (Gate) return _developer; } }

        public static int Get(string id)
        {
            lock (Gate) return _developer && Values.TryGetValue(id, out int v) ? v : Rules.First(r => r.Id == id).Default;
        }

        /// <summary>Milliseconds until a function switches itself off; 0 for never.</summary>
        public static int AutoOffMs(string function) => HasAutoOff(function) ? Get(function) * 1000 : 0;
        public static bool HasAutoOff(string function) => function == "inflate" || function == "deflate" || function == "squirt";

        /// <summary>Leaving developer mode puts every value back.</summary>
        public static void SetDeveloper(bool on)
        {
            lock (Gate) { if (_developer == on) return; _developer = on; Values.Clear(); Save(); }
            Log.Warn("developer mode " + (on ? "on" : "off"));
            Changed?.Invoke();
        }

        /// <returns>false when not in developer mode or unknown</returns>
        public static bool Set(string id, int value)
        {
            var rule = Rules.FirstOrDefault(r => r.Id == id);
            lock (Gate)
            {
                if (!_developer || rule == null) return false;
                Values[id] = Math.Max(rule.Min, Math.Min(rule.Max, value));
                Save();
            }
            Changed?.Invoke();
            return true;
        }

        public static void Reset() { lock (Gate) { Values.Clear(); Save(); } Changed?.Invoke(); }

        /// <summary>Reads the saved values and remembers where to keep them. Without this nothing is written.</summary>
        public static void Load(string file)
        {
            lock (Gate)
            {
                _file = file; _developer = false; Values.Clear();
                try
                {
                    if (!File.Exists(file)) return;
                    var saved = Json.Read(File.ReadAllText(file));
                    _developer = saved.Bool("developer");
                    foreach (var r in Rules.Where(r => saved.ContainsKey(r.Id))) Values[r.Id] = Math.Max(r.Min, Math.Min(r.Max, saved.Int(r.Id, r.Default)));
                }
                catch (Exception e) { Log.Warn("safety: " + e.Message); _developer = false; Values.Clear(); } // unreadable means protected
            }
        }

        static void Save()
        {
            if (_file == null) return;
            try
            {
                var all = Values.ToDictionary(v => v.Key, v => (object)v.Value);
                all["developer"] = _developer;
                Directory.CreateDirectory(Path.GetDirectoryName(_file));
                File.WriteAllText(_file, Json.Write(all));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Log.Warn(e.Message); }
        }

        public static object State => new
        {
            developer = Developer,
            rules = Rules.Select(r => new { id = r.Id, label = r.Label, unit = r.Unit, zero = r.Zero, min = r.Min, max = r.Max, normal = r.Default, value = Get(r.Id) }).ToArray(),
        };
    }
}
