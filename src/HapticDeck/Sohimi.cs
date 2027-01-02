using System;
using System.Collections.Generic;
using System.Linq;

namespace HapticDeck
{
    /// <summary>
    /// SOHIMI toys. They speak the same A0 family as Joyhub over the FFA0 service (write FFA1, notify FFA2),
    /// in plaintext with no cipher, so the radio finds the characteristics the same way (<see cref="ToyModel.Links"/>
    /// stays null). The packets differ from Joyhub, though: a single motor per frame, ending in 0x80, where Joyhub
    /// packs its motor channels into one 0x03..0xAA frame.
    ///
    /// Only the plain vibration is enabled by default; the product catalogue that would list every motor of every
    /// model lives in the maker's cloud, not the app, so the rest (suction, touch channels) is offered to be added
    /// by hand and confirmed on the toy.
    /// </summary>
    public sealed class SohimiModel : ToyModel
    {
        // A0 <code> <a> <b> <level> <trailer>. The primary motor is code 0x01; suction is its own 0x07 frame.
        const byte Head = 0xA0, Run = 0x80;

        public SohimiModel(string name, IEnumerable<string> added)
        {
            Brand = Brand.Sohimi; Key = name;
            Title = string.IsNullOrEmpty(name) ? "SOHIMI" : name;
            Finish(new[] { new Func { Id = "v", Label = "振動", Vibe = true, Max = 10 } }, added);
        }

        public override IEnumerable<Func> Catalog => new[]
        {
            new Func { Id = "v", Label = "振動", Vibe = true, Max = 10 },
            new Func { Id = "suck", Label = "吸引", Max = 10 },
        };

        public override IEnumerable<byte[]> Encode(IReadOnlyDictionary<string, int> now, IReadOnlyDictionary<string, int> sent, bool force)
        {
            foreach (var f in Funcs.Where(f => !f.Action))
            {
                int v = Get(now, f.Id);
                if (!force && v == Get(sent, f.Id)) continue;
                switch (f.Id)
                {
                    case "suck":
                        // A0 07 <level> 00 03 00 (the same frame stops it, with level 0).
                        yield return new byte[] { Head, 0x07, (byte)v, 0x00, 0x03, 0x00 };
                        break;
                    default:
                        // A0 01 00 00 <level> 80 to move, A0 01 00 00 00 00 to stop.
                        yield return new byte[] { Head, 0x01, 0x00, 0x00, (byte)v, v > 0 ? Run : (byte)0x00 };
                        break;
                }
            }
        }

        public override byte[] ActionCommand(string id) => null;

        // The toy reports its battery, last byte of an "A0 00 …" notify packet, after an A0 00 poll.
        public override byte[] BatteryQuery => new byte[] { Head, 0x00 };
        public override int? ReadBattery(byte[] r) =>
            r != null && r.Length >= 3 && r[0] == Head && r[1] == 0x00 && r[r.Length - 1] <= 100 ? r[r.Length - 1] : (int?)null;
    }
}
