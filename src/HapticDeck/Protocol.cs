using System;

namespace HapticDeck
{
    /// <summary>
    /// Builds the 11-byte manufacturer payload the toys listen for. This is the same
    /// encoding the official app uses, so any command byte can be generated.
    /// </summary>
    public static class Protocol
    {
        public const ushort CompanyId = 0x00FF;
        public const int MaxLevel = 10;
        public const int ModeCount = 9;

        static readonly byte[] Address = { 0x77, 0x62, 0x4D, 0x53, 0x45 };

        /// <summary>0x00 stops. Levels 1-9 are 0x11-0x19 and level 10 is 0x20.</summary>
        public static byte LevelCode(int level)
        {
            if (level <= 0) return 0x00;
            return level >= MaxLevel ? (byte)0x20 : (byte)(0x10 + level);
        }

        /// <summary>Built-in rhythms. Channel 0 = whole toy, 1 and 2 = separate functions.</summary>
        public static byte ModeCode(int channel, int mode)
        {
            if (mode < 1 || mode > ModeCount) throw new ArgumentOutOfRangeException(nameof(mode));
            return (byte)(ChannelStop(channel) + mode);
        }

        public static byte ChannelStop(int channel)
        {
            switch (channel)
            {
                case 0: return 0x00;
                case 1: return 0x30;
                case 2: return 0x40;
                default: throw new ArgumentOutOfRangeException(nameof(channel));
            }
        }

        public static byte[] Frame(byte command) => Encode(Address, new[] { command });

        // The toy only reacts when the encoded frame sits at the right offset in the advertisement. The
        // official app reaches that offset with an extra service-UUID element; broadcasting from a PC (and
        // the proven ReleaseV1.1 build) has no such element, so three leading zero bytes take its place.
        // Without them the toy ignores the packet — which is why plain Frame(...) alone drove nothing.
        public static byte[] Broadcast(byte command)
        {
            var frame = Frame(command);
            var data = new byte[3 + frame.Length];
            frame.CopyTo(data, 3);
            return data;
        }

        static byte[] Encode(byte[] address, byte[] payload)
        {
            int body = 18 + address.Length + payload.Length;
            var b = new byte[body + 2];
            b[15] = 0x71; b[16] = 0x0F; b[17] = 0x55;
            for (int i = 0; i < address.Length; i++) b[18 + i] = address[address.Length - 1 - i];
            payload.CopyTo(b, 18 + address.Length);
            for (int i = 15; i < 18 + address.Length; i++) b[i] = (byte)Reverse(b[i], 8);

            int crc = Crc(address, payload);
            b[body] = (byte)crc;
            b[body + 1] = (byte)(crc >> 8);
            Whiten(b, 18, address.Length + payload.Length + 2, 63);
            Whiten(b, 0, b.Length, 37);

            var result = new byte[b.Length - 15];
            Array.Copy(b, 15, result, 0, result.Length);
            return result;
        }

        static int Reverse(int value, int bits)
        {
            int r = 0;
            for (int i = 0; i < bits; i++) { r = (r << 1) | (value & 1); value >>= 1; }
            return r;
        }

        static int Crc(byte[] address, byte[] payload)
        {
            int crc = 0xFFFF;
            for (int i = address.Length - 1; i >= 0; i--) crc = Step(crc ^ (address[i] << 8));
            foreach (byte p in payload) crc = Step(crc ^ (Reverse(p, 8) << 8));
            return ~Reverse(crc, 16) & 0xFFFF;
        }

        static int Step(int crc)
        {
            for (int i = 0; i < 8; i++)
                crc = ((crc & 0x8000) != 0 ? (crc << 1) ^ 0x1021 : crc << 1) & 0xFFFF;
            return crc;
        }

        static void Whiten(byte[] buffer, int offset, int count, int seed)
        {
            // 7-bit LFSR (x^7 + x^4 + 1), register initialised to 1 followed by the seed bits.
            var s = new int[7];
            s[0] = 1;
            for (int i = 1; i < 7; i++) s[i] = (seed >> (6 - i)) & 1;
            for (int i = 0; i < count; i++)
            {
                int mask = 0;
                for (int bit = 0; bit < 8; bit++)
                {
                    int o = s[6];
                    mask |= o << bit;
                    s[6] = s[5]; s[5] = s[4]; s[4] = s[3] ^ o; s[3] = s[2]; s[2] = s[1]; s[1] = s[0]; s[0] = o;
                }
                buffer[offset + i] ^= (byte)mask;
            }
        }
    }
}
