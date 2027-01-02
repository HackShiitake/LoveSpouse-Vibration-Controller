using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace HapticDeck
{
    public enum OutputKind { Off, Level, Mode }

    public struct Output : IEquatable<Output>
    {
        public readonly OutputKind Kind;
        public readonly int Value;

        Output(OutputKind kind, int value) { Kind = kind; Value = value; }

        public static readonly Output Off = default;
        public static Output Level(int v) => v <= 0 ? Off : new Output(OutputKind.Level, Math.Min(v, Protocol.MaxLevel));
        public static Output Mode(int n)
        {
            if (n < 1 || n > Protocol.ModeCount) throw new FormatException("rhythms are numbered 1 to 9");
            return new Output(OutputKind.Mode, n);
        }

        public Output Capped(int cap) => Kind == OutputKind.Level ? Level(Math.Min(Value, cap)) : this;
        public bool Equals(Output o) => Kind == o.Kind && Value == o.Value;
        public override bool Equals(object o) => o is Output x && Equals(x);
        public override int GetHashCode() => (int)Kind * 100 + Value;
    }

    /// <summary>One line of a pattern: "7-1.5s" (strength) or "M3-10s" (built-in rhythm).</summary>
    public struct Step
    {
        static readonly Regex Syntax = new Regex(@"^(?<m>[Mm])?(?<v>\d{1,3})-(?<d>\d{1,9}(?:\.\d{1,6})?)(?<u>ms|s|m|h)$",
            RegexOptions.CultureInvariant);

        public readonly Output Output;
        public readonly long Ms;

        public Step(Output output, long ms) { Output = output; Ms = ms; }

        public static Step Parse(string text)
        {
            var m = Syntax.Match(text.Trim());
            if (!m.Success) throw new FormatException("expected strength-duration or M<rhythm>-duration, for example 5-1.5s or M3-10s");
            double n = double.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture);
            string u = m.Groups["u"].Value;
            double ms = n * (u == "ms" ? 1 : u == "s" ? 1000 : u == "m" ? 60000 : 3600000);
            if (ms > 24 * 3600000.0) throw new FormatException("the duration is too long");
            int v = int.Parse(m.Groups["v"].Value, CultureInfo.InvariantCulture);
            return new Step(m.Groups["m"].Success ? Output.Mode(v) : Output.Level(v), (long)Math.Round(ms));
        }
    }

    public sealed class Pattern
    {
        public string Key, Name, Author;
        public Step[] Steps;
        public long TotalMs;

        public bool HasModes => Steps.Any(s => s.Output.Kind == OutputKind.Mode);

        public static Pattern Parse(string key, string text)
        {
            var p = new Pattern { Key = key, Name = key, Author = "" };
            var steps = new List<Step>();
            bool first = true;
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim().TrimStart('\uFEFF');
                if (line.Length == 0) continue;
                if (first && line[0] == '{')
                {
                    first = false;
                    try
                    {
                        var h = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(line);
                        if (h.TryGetValue("name", out var n) && n is string ns && ns.Length > 0) p.Name = ns;
                        if (h.TryGetValue("author", out var a) && a is string s) p.Author = s;
                    }
                    catch (Exception e) when (e is ArgumentException || e is InvalidOperationException)
                    {
                        Log.Warn(key + ": the JSON on the first line cannot be read");
                    }
                    continue;
                }
                first = false;
                try { var s = Step.Parse(line); if (s.Ms > 0) steps.Add(s); }
                catch (FormatException) { Log.Warn(key + ": skipped an unreadable line: " + line); }
            }
            p.Steps = steps.ToArray();
            p.TotalMs = steps.Sum(s => s.Ms);
            return p;
        }

        /// <summary>What plays at <paramref name="elapsed"/>, and how long until the next step.</summary>
        public Output At(long elapsed, bool loop, out long untilNext)
        {
            if (elapsed >= TotalMs && !loop) { untilNext = long.MaxValue; return Output.Off; }
            long t = elapsed % TotalMs;
            foreach (var s in Steps)
            {
                if (t < s.Ms) { untilNext = s.Ms - t; return s.Output; }
                t -= s.Ms;
            }
            untilNext = 1;
            return Output.Off;
        }
    }

    public sealed class PatternStore
    {
        readonly string _dir;
        volatile Pattern[] _all = new Pattern[0];

        public PatternStore(string dir) { _dir = dir; }
        public string Folder => _dir;
        public Pattern[] All => _all;
        public Pattern Find(string key) => _all.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase));

        /// <summary>First run: write the bundled patterns next to the exe so they can be edited.</summary>
        public void EnsureFolder()
        {
            if (Directory.Exists(_dir)) return;
            Directory.CreateDirectory(_dir);
            var asm = Assembly.GetExecutingAssembly();
            foreach (var name in asm.GetManifestResourceNames().Where(n => n.StartsWith("pattern/")))
                using (var src = asm.GetManifestResourceStream(name))
                using (var dst = File.Create(Path.Combine(_dir, name.Substring(8))))
                    src.CopyTo(dst);
        }

        public void Load()
        {
            var list = new List<Pattern>();
            if (Directory.Exists(_dir))
                foreach (var file in Directory.GetFiles(_dir, "*.vibepattern").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                    try
                    {
                        var p = Pattern.Parse(Path.GetFileNameWithoutExtension(file), File.ReadAllText(file));
                        if (p.Steps.Length > 0) list.Add(p);
                    }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Log.Warn(file + ": " + e.Message); }
            _all = list.ToArray();
        }
    }
}
