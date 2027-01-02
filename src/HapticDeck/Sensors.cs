using System;
using System.Collections.Generic;
using System.Linq;

namespace HapticDeck
{
    /// <summary>Something a device reports. Programs wait for it and compare it with numbers.</summary>
    public sealed class Sense
    {
        /// <summary>Tag: shown after the label as it is, such as the letter on a button.</summary>
        public string Id, Label, Tag, Unit;
        /// <summary>Pressed or not, 1 or 0.</summary>
        public bool Switch;
        /// <summary>What a graph should span.</summary>
        public double Min, Max = 1;
        /// <summary>null until the device has said it.</summary>
        public double? Value { get { lock (this) return _value; } set { lock (this) _value = value; } }
        double? _value;
    }

    /// <summary>
    /// DG-Lab devices that only report: Pawprints (button and movement), Civet (pressure) and the key box.
    /// No commands are known for the key box and Pawprints 2.0, so nothing is ever written to
    /// those two; they are connected, their battery is read, and a message from them counts as a reaction.
    /// </summary>
    public sealed class SensorModel : ToyModel
    {
        static readonly Dictionary<string, string> Titles = new Dictionary<string, string>
        {
            ["47L120100"] = "DG-Lab Pawprints 1.0", ["47L120300"] = "DG-Lab Pawprints 1.1", ["47L120500"] = "DG-Lab Pawprints 2.0",
            ["47L124000"] = "DG-Lab Civet", ["47L128000"] = "DG-Lab Key Box",
        };
        static string KeyOf(string name) => Titles.Keys.FirstOrDefault(name.StartsWith);
        public static bool Knows(string name) => KeyOf(name ?? "") != null;

        readonly Sense[] _senses; readonly bool _paw, _civet, _speaks;
        int? _battery;

        public SensorModel(string name)
        {
            Brand = Brand.Sensor; Key = name; Known = true;
            string key = KeyOf(name); Title = Titles[key];
            _paw = key == "47L120100" || key == "47L120300"; _civet = key == "47L124000"; _speaks = _paw || _civet;
            var all = new List<Sense>();
            if (_paw)
            {
                all.Add(new Sense { Id = "btn", Label = "ボタン", Switch = true });
                all.Add(new Sense { Id = "acc", Label = "動きの大きさ", Max = 255 });
                foreach (var axis in new[] { "X", "Y", "Z" }) all.Add(new Sense { Id = axis.ToLowerInvariant(), Label = "傾き", Tag = axis, Min = -128, Max = 127 });
            }
            if (_civet) all.Add(new Sense { Id = "kpa", Label = "圧力", Unit = "kPa", Max = 60 });
            if (!_speaks) all.Add(new Sense { Id = "msg", Label = "受信した回数", Max = 100, Value = 0 });
            _senses = all.ToArray();
            Finish(new Func[0], null);
        }

        static readonly Link[] Only = { new Link { Service = Link.Id("180c"), Ports = new[] { Link.Id("150a") }, BatteryService = Link.Id("180a"), Battery = Link.Id("1500") } };
        public override Link[] Links => Only;
        public override Sense[] Senses => _senses;
        public override IEnumerable<Func> Catalog => new Func[0];
        public override IEnumerable<byte[]> Encode(IReadOnlyDictionary<string, int> now, IReadOnlyDictionary<string, int> sent, bool force) => new byte[0][];
        public override byte[] ActionCommand(string id) => null;
        public override byte[] BatteryQuery => null;

        /// <summary>Report ten times a second; the light stays yellow as it is from the factory.</summary>
        public override Cmd[] Hello
        {
            get
            {
                if (!_speaks) return new Cmd[0];
                var b = new byte[17]; b[0] = 0x50; b[1] = 1; b[2] = 0xD0; b[3] = (byte)(_civet ? 100 : 1);
                return new[] { new Cmd(b) };
            }
        }

        public override int? ReadBattery(byte[] r)
        {
            if (!_civet && r.Length >= 4 && r[0] == 0x51 && r[3] <= 100) _battery = r[3];
            return _battery;
        }

        public override void Learn(byte[] r)
        {
            if (!_speaks) { _senses[0].Value++; return; }
            if (r.Length < 9 || r[0] != 0xD0) return;
            if (_civet) { if (r.Length >= 10) _senses[0].Value = (short)(r[8] | r[9] << 8) / 100.0; return; }
            _senses[0].Value = r[3] != 0 ? 1 : 0; _senses[1].Value = r[4];
            for (int i = 0; i < 3; i++) _senses[2 + i].Value = (sbyte)r[5 + i];
        }
    }
}
