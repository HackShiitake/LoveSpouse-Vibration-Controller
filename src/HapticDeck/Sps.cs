using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace HapticDeck
{
    /// <summary>The little of Open Sound Control that VRChat uses.</summary>
    public static class Osc
    {
        /// <summary>Every message in a packet with its first argument: double, bool, string or null. Broken input ends quietly.</summary>
        public static IEnumerable<KeyValuePair<string, object>> Parse(byte[] d, int from = 0, int to = -1, int depth = 0)
        {
            if (to < 0) to = d.Length;
            int at = from;
            string head = Text(d, ref at, to);
            if (head == "#bundle" && depth < 4)
            {
                at += 8; // time tag
                while (at + 4 <= to)
                {
                    int size = Int(d, at); at += 4;
                    if (size <= 0 || size > to - at) yield break;
                    foreach (var m in Parse(d, at, at + size, depth + 1)) yield return m;
                    at += size;
                }
            }
            else if (head != null && head.StartsWith("/"))
            {
                string types = Text(d, ref at, to);
                object value = null;
                if (types != null && types.Length > 1)
                    switch (types[1])
                    {
                        case 'T': value = true; break;
                        case 'F': value = false; break;
                        case 'i': if (at + 4 <= to) value = (double)Int(d, at); break;
                        case 'f': if (at + 4 <= to) value = (double)BitConverter.ToSingle(new[] { d[at + 3], d[at + 2], d[at + 1], d[at] }, 0); break;
                        case 's': value = Text(d, ref at, to); break;
                    }
                yield return new KeyValuePair<string, object>(head, value);
            }
        }

        static int Int(byte[] d, int i) => d[i] << 24 | d[i + 1] << 16 | d[i + 2] << 8 | d[i + 3];
        static string Text(byte[] d, ref int at, int to)
        {
            int end = at; while (end < to && d[end] != 0) end++;
            if (at >= to || end >= to) return null;
            string s = Encoding.UTF8.GetString(d, at, end - at);
            at = from4(end + 1 - at) + at;
            return s;
            int from4(int n) => (n + 3) / 4 * 4;
        }

        static void Add(List<byte> to, string s) { to.AddRange(Encoding.UTF8.GetBytes(s)); do to.Add(0); while (to.Count % 4 != 0); }
        public static byte[] Message(string path, object value)
        {
            var b = new List<byte>(); Add(b, path);
            if (value is bool t) Add(b, t ? ",T" : ",F");
            else if (value is string s) { Add(b, ",s"); Add(b, s); }
            else { Add(b, ",f"); var fb = BitConverter.GetBytes(Convert.ToSingle(value)); Array.Reverse(fb); b.AddRange(fb); } // OSC floats are big-endian
            return b.ToArray();
        }
    }

    /// <summary>
    /// A socket, plug or touch zone that VRCFury puts on an avatar (SPS). VRChat reports how near things are to it;
    /// how deep they are in has to be worked out. Distances are metres.
    /// </summary>
    public sealed class SpsZone
    {
        public readonly string Kind, Name;
        /// <summary>SPS 3 reports distances ("OGB/Socket", "OGB/Plug"); older avatars only nearness ("OGB/Orf", "OGB/Pen").</summary>
        readonly bool _distances;
        readonly Dictionary<string, double> _v = new Dictionary<string, double>();
        readonly Dictionary<string, double> _length = new Dictionary<string, double>();
        readonly Dictionary<bool, List<double>> _seen = new Dictionary<bool, List<double>> { [true] = new List<double>(), [false] = new List<double>() };

        readonly Dictionary<bool, int> _fresh = new Dictionary<bool, int> { [true] = 0, [false] = 0 };

        SpsZone(string kind, string name, bool distances) { Kind = kind; Name = name; _distances = distances; }
        public string Id => Kind + "/" + Name;

        /// <summary>Splits "OGB/Orf/Hips/PenOthers" into a zone and the name of the value.</summary>
        public static SpsZone For(string parameter, out string value)
        {
            value = null;
            var p = parameter.Split('/'); int i = p[0] == "OGB" ? 1 : p[0] == "VFH" && p.Length > 1 && p[1] == "Zone" ? 2 : 0;
            if (i == 0 || p.Length < i + 3 || p[i + 1] == "") return null;
            string kind = p[i] == "Orf" || p[i] == "Socket" ? "socket" : p[i] == "Pen" || p[i] == "Plug" ? "plug" : p[i] == "Touch" ? "touch" : null;
            if (kind == null) return null;
            value = string.Join("/", p.Skip(i + 2));
            return new SpsZone(kind, p[i + 1], p[i] == "Socket" || p[i] == "Plug");
        }

        /// <summary>Values that say something about shapes rather than about what is going on now.</summary>
        public static bool IsShape(string value) => value == "DepthRadius" || value == "LengthMult1" || value == "LengthMult2" || value.EndsWith("_SenderLossyScaleZ") || value.Contains("_CollisionTag_");

        double Get(string key, double missing = 0) => _v.TryGetValue(key, out double v) ? v : missing;

        public void Set(string key, double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return;
            _v[key] = value;
            foreach (bool self in new[] { true, false })
            {
                string who = self ? "Self" : "Others";
                if (_distances) { if (Kind == "socket" && (key == "DepthRadius" || key.StartsWith("Depth" + who))) Measure("Depth" + who); }
                else if (key == "Pen" + who + "NewRoot" || key == "Pen" + who + "NewTip") Measure(self, key.EndsWith("Tip") ? 2 : 1, Get("Pen" + who + "NewRoot"), Get("Pen" + who + "NewTip"));
            }
        }

        /// <summary>
        /// Older avatars: root and tip are each seen by a sphere of 1 m, so their difference is the length, as long as
        /// neither has reached the middle. The two values arrive one after the other, so only a
        /// pair in which both are new counts, and the median of several pairs.
        /// </summary>
        void Measure(bool self, int which, double root, double tip)
        {
            var seen = _seen[self]; int fresh = _fresh[self] |= which;
            if (root < 0.01 || tip < 0.01) { seen.Clear(); _length.Remove(self ? "s" : "o"); return; }
            double length = tip - root;
            if (root > 0.95 || length < 0.02) return;
            string key = self ? "s" : "o";
            if (tip <= 0.99)
            {
                if (fresh != 3) return;
                _fresh[self] = 0;
                seen.Add(length); if (seen.Count > 7) seen.RemoveAt(0);
                _length[key] = seen.OrderBy(x => x).ElementAt(seen.Count / 2);
            }
            else if (seen.Count == 0) _length[key] = Math.Max(length, _length.TryGetValue(key, out double was) ? was : 0); // it was inside from the start: at least this long
        }

        bool Modern(string contact) => _v.Any(v => v.Value > 0 && v.Key.StartsWith(contact + "_CollisionTag_SPS/Plug/"));

        /// <summary>Plugs of older avatars in a new socket: their length is hidden in how near they are when first touched.</summary>
        void Measure(string contact)
        {
            double near = Get(contact), apart = Get(contact + "_PointSeparation", -1), radius = Get("DepthRadius");
            if (near <= 0 || apart < 0) { _length.Remove(contact); return; }
            if (radius <= 0 || near >= 1 && _length.ContainsKey(contact)) return;
            double length = apart - radius * (1 - near);
            if (length > 0 && length <= 3) _length[contact] = length;
        }

        static double Clamp(double v) => Math.Max(0, Math.Min(1, v));

        /// <summary>0 to 1: how much of the plug is inside.</summary>
        public double Depth(bool self)
        {
            string who = self ? "Self" : "Others";
            if (Kind == "touch") return 0;
            if (_distances)
            {
                string c = "Depth" + who; double apart = Get(c + "_PointSeparation", -1);
                if (Get(c) <= 0 || apart < 0) return 0;
                double length = Kind == "plug" ? Get("LengthMult1") * Get("LengthMult2") : Modern(c) ? Get(c + "_SenderLossyScaleZ") : _length.TryGetValue(c, out double l) ? l : 0;
                return length <= 0 ? 0 : Clamp(1 - apart / length);
            }
            double root = Get("Pen" + who + "NewRoot"), tip = Get("Pen" + who + "NewTip");
            if (Kind == "socket" && (root > 0 || tip > 0)) return tip > 0.99 && _length.TryGetValue(self ? "s" : "o", out double long_) ? Clamp(1 - (1 - root) / long_) : 0;
            return !self && Get("PenOthersClose", 1) == 0 ? 0 : Clamp(Get("Pen" + who));
        }

        /// <summary>0 to 1: hands and the like, or the same kind of zone of somebody else.</summary>
        public double Touch(bool self)
        {
            string who = self ? "Self" : "Others";
            if (Kind == "touch") return Clamp(Get(who));
            double hand = _distances || Get("Touch" + who + "Close") > 0 ? Get("Touch" + who) : 0;
            double rub = !self && (_distances || Kind == "socket" || Get("FrotOthersClose") > 0) ? Get("FrotOthers") : 0;
            return Clamp(Math.Max(hand, rub));
        }
    }
}
