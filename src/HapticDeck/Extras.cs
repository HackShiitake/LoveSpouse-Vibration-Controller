using System;
using System.Collections.Generic;

namespace HapticDeck
{
    /// <summary>
    /// What some Love Spouse toys can do besides moving. These toys never answer, so nobody can know which
    /// of them a toy has: everything is offered, and a toy without the function ignores it.
    /// </summary>
    public sealed class LoveSpouseModel : ToyModel
    {
        public const string Shock = "ls-zap";
        /// <summary>Ids of their own: no function of another toy may ever end up on air.</summary>
        public static readonly string[] Ids = { Shock, "ls-heat", "ls-voice", "ls-power" };

        public LoveSpouseModel()
        {
            Brand = Brand.LoveSpouse; Key = Title = "Love Spouse"; Known = true;
            Funcs = new[]
            {
                new Func { Id = "ls-heat", Label = "加熱", Max = 1, Free = true },
                new Func { Id = "ls-voice", Label = "音声", Max = 1, Free = true, Setting = true },
                new Func { Id = "ls-power", Label = "強弱の段階", Max = 5, Free = true, Setting = true },
                // The same command is a shock on some toys and a beating part on others, so it is treated as a shock.
                new Func { Id = Shock, Label = "電気刺激・たたき（機種による）", Max = 1, Free = true, Electric = true },
            };
        }

        public static bool IsSetting(string id) => id == "ls-voice" || id == "ls-power";

        public static byte Code(string id, int value)
        {
            switch (id)
            {
                case "ls-heat": return (byte)(value > 0 ? 0x25 : 0x24);
                case Shock: return (byte)(value > 0 ? 0x27 : 0x26);
                case "ls-voice": return (byte)(value > 0 ? 0x29 : 0x28);
                case "ls-power": return (byte)(0x50 + Math.Max(1, Math.Min(5, value)));
                default: throw new ArgumentOutOfRangeException(nameof(id));
            }
        }

        public override IEnumerable<Func> Catalog => new Func[0];
        public override IEnumerable<byte[]> Encode(IReadOnlyDictionary<string, int> now, IReadOnlyDictionary<string, int> sent, bool force) => new byte[0][];
        public override byte[] ActionCommand(string id) => null;
        public override byte[] BatteryQuery => null;
        public override int? ReadBattery(byte[] reply) => null;
    }
}
