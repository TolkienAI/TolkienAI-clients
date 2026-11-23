using System.Text;

namespace TolkienAI.Client;

/// <summary>
/// Pure-C# ISO/IEC 18004 QR Code encoder (Byte mode, Error Correction Level M, Versions 1..10).
/// Encodes pairing payloads (&lt;baseUrl&gt;/?code=ABCD-2345&amp;name=Phone) entirely in memory — never writes to disk or logs.
/// </summary>
public static class QrCodeEncoder
{
    // Level M specs for versions 1..10: (totalCodewords, ecPerBlock, numBlocksGroup1, dataPerBlock1, numBlocksGroup2, dataPerBlock2)
    private static readonly (int Total, int Ec, int B1, int D1, int B2, int D2)[] SpecsM =
    {
        default,
        (26, 10, 1, 16, 0, 0),    // v1  (21x21)
        (44, 16, 1, 28, 0, 0),    // v2  (25x25)
        (70, 26, 1, 44, 0, 0),    // v3  (29x29)
        (100, 18, 2, 32, 0, 0),   // v4  (33x33)
        (134, 24, 2, 43, 0, 0),   // v5  (37x37)
        (172, 16, 4, 27, 0, 0),   // v6  (41x41)
        (196, 18, 4, 31, 0, 0),   // v7  (45x45)
        (242, 22, 2, 38, 2, 39),  // v8  (49x49)
        (292, 22, 3, 36, 2, 37),  // v9  (53x53)
        (346, 26, 4, 43, 1, 44),  // v10 (57x57)
    };

    private static readonly int[][] AlignCenters =
    {
        Array.Empty<int>(),
        Array.Empty<int>(),
        new[] { 6, 18 },
        new[] { 6, 22 },
        new[] { 6, 26 },
        new[] { 6, 30 },
        new[] { 6, 34 },
        new[] { 6, 22, 38 },
        new[] { 6, 24, 42 },
        new[] { 6, 26, 46 },
        new[] { 6, 28, 50 },
    };

    /// <summary>Builds the pairing URL scanned by the Android app's PairingPayloadParser.</summary>
    public static string PairingUrl(string baseUrl, string code, string? deviceName = null)
    {
        var origin = (baseUrl ?? "").Trim().TrimEnd('/');
        var cleanCode = (code ?? "").Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(origin)) return cleanCode;
        var sb = new StringBuilder(origin).Append("/?code=").Append(Uri.EscapeDataString(cleanCode));
        var name = (deviceName ?? "").Trim();
        if (name.Length > 0) sb.Append("&name=").Append(Uri.EscapeDataString(name));
        return sb.ToString();
    }

    /// <summary>Encodes UTF-8 text into a square boolean QR module matrix (true = dark module, no quiet zone).</summary>
    public static bool[,] Encode(string text)
    {
        if (string.IsNullOrEmpty(text)) throw new ArgumentException("QR text must not be empty.", nameof(text));
        var bytes = Encoding.UTF8.GetBytes(text);

        int version = -1;
        for (int v = 1; v <= 10; v++)
        {
            var s = SpecsM[v];
            int dataBytes = s.B1 * s.D1 + s.B2 * s.D2;
            int countBits = v <= 9 ? 8 : 16;
            int neededBits = 4 + countBits + bytes.Length * 8;
            if (neededBits <= dataBytes * 8) { version = v; break; }
        }
        if (version < 0) throw new ArgumentException("Payload is too long for QR versions 1..10.", nameof(text));

        var spec = SpecsM[version];
        int dataCodewords = spec.B1 * spec.D1 + spec.B2 * spec.D2;
        var bits = new List<bool>(dataCodewords * 8);
        void Push(int val, int len) { for (int i = len - 1; i >= 0; i--) bits.Add(((val >> i) & 1) != 0); }

        Push(0b0100, 4);                                    // Byte mode
        Push(bytes.Length, version <= 9 ? 8 : 16);
        foreach (var b in bytes) Push(b, 8);
        int rem = dataCodewords * 8 - bits.Count;
        Push(0, Math.Min(4, rem));                          // Terminator
        while (bits.Count % 8 != 0) bits.Add(false);        // Byte align

        var data = new byte[dataCodewords];
        for (int i = 0; i < bits.Count / 8; i++)
        {
            int v = 0;
            for (int b = 0; b < 8; b++) v = (v << 1) | (bits[i * 8 + b] ? 1 : 0);
            data[i] = (byte)v;
        }
        byte[] pads = { 0xEC, 0x11 };
        for (int i = bits.Count / 8, p = 0; i < dataCodewords; i++, p ^= 1) data[i] = pads[p];

        var interleaved = InterleaveWithEcc(data, spec);
        int size = 17 + 4 * version;
        var baseModules = new bool[size, size];
        var isFunction = new bool[size, size];

        DrawFunctionPatterns(baseModules, isFunction, version, size);
        DrawCodewords(baseModules, isFunction, interleaved, size);

        // Pick best mask 0..7 by standard penalty score
        bool[,]? best = null;
        int bestPenalty = int.MaxValue;
        for (int mask = 0; mask < 8; mask++)
        {
            var candidate = (bool[,])baseModules.Clone();
            ApplyMask(candidate, isFunction, mask, size);
            DrawFormatBits(candidate, mask, size);
            int score = PenaltyScore(candidate, size);
            if (score < bestPenalty) { bestPenalty = score; best = candidate; }
        }
        return best!;
    }

    private static byte[] InterleaveWithEcc(byte[] data, (int Total, int Ec, int B1, int D1, int B2, int D2) s)
    {
        var blocks = new List<byte[]>();
        var eccs = new List<byte[]>();
        var gen = RsGenerator(s.Ec);
        int offset = 0;
        for (int i = 0; i < s.B1 + s.B2; i++)
        {
            int len = i < s.B1 ? s.D1 : s.D2;
            var block = new byte[len];
            Array.Copy(data, offset, block, 0, len);
            offset += len;
            blocks.Add(block);
            eccs.Add(RsRemainder(block, gen));
        }

        var result = new List<byte>(s.Total);
        int maxData = Math.Max(s.D1, s.D2);
        for (int i = 0; i < maxData; i++)
            foreach (var b in blocks)
                if (i < b.Length) result.Add(b[i]);
        for (int i = 0; i < s.Ec; i++)
            foreach (var e in eccs)
                result.Add(e[i]);
        return result.ToArray();
    }

    private static byte GfMul(int x, int y)
    {
        int z = 0;
        for (int i = 7; i >= 0; i--)
        {
            z = (z << 1) ^ ((z >> 7) * 0x11D);
            z ^= ((y >> i) & 1) * x;
        }
        return (byte)z;
    }

    private static byte[] RsGenerator(int degree)
    {
        var res = new byte[degree];
        res[degree - 1] = 1;
        int root = 1;
        for (int i = 0; i < degree; i++)
        {
            for (int j = 0; j < degree; j++)
            {
                res[j] = GfMul(res[j], root);
                if (j + 1 < degree) res[j] ^= res[j + 1];
            }
            root = GfMul(root, 0x02);
        }
        return res;
    }

    private static byte[] RsRemainder(byte[] data, byte[] gen)
    {
        var rem = new byte[gen.Length];
        foreach (var b in data)
        {
            byte factor = (byte)(b ^ rem[0]);
            Array.Copy(rem, 1, rem, 0, rem.Length - 1);
            rem[rem.Length - 1] = 0;
            for (int i = 0; i < gen.Length; i++)
                rem[i] ^= GfMul(gen[i], factor);
        }
        return rem;
    }

    private static void SetFn(bool[,] m, bool[,] fn, int x, int y, bool dark)
    {
        m[y, x] = dark;
        fn[y, x] = true;
    }

    private static void DrawFunctionPatterns(bool[,] m, bool[,] fn, int version, int size)
    {
        // Timing patterns
        for (int i = 0; i < size; i++)
        {
            SetFn(m, fn, 6, i, i % 2 == 0);
            SetFn(m, fn, i, 6, i % 2 == 0);
        }

        // Finder patterns + separators
        void Finder(int cx, int cy)
        {
            for (int dy = -4; dy <= 4; dy++)
                for (int dx = -4; dx <= 4; dx++)
                {
                    int x = cx + dx, y = cy + dy;
                    if (x < 0 || x >= size || y < 0 || y >= size) continue;
                    int d = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    SetFn(m, fn, x, y, d != 2 && d != 4);
                }
        }
        Finder(3, 3);
        Finder(size - 4, 3);
        Finder(3, size - 4);

        // Alignment patterns
        var centers = AlignCenters[version];
        foreach (int cy in centers)
            foreach (int cx in centers)
            {
                if ((cx == 6 && cy == 6) || (cx == 6 && cy == size - 7) || (cx == size - 7 && cy == 6)) continue;
                for (int dy = -2; dy <= 2; dy++)
                    for (int dx = -2; dx <= 2; dx++)
                        SetFn(m, fn, cx + dx, cy + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
            }

        // Reserve format areas + dark module
        for (int i = 0; i <= 5; i++) SetFn(m, fn, 8, i, false);
        SetFn(m, fn, 8, 7, false);
        SetFn(m, fn, 8, 8, false);
        SetFn(m, fn, 7, 8, false);
        for (int i = 0; i <= 5; i++) SetFn(m, fn, i, 8, false);
        for (int i = size - 8; i < size; i++) SetFn(m, fn, i, 8, false);
        for (int i = size - 7; i < size; i++) SetFn(m, fn, 8, i, false);
        SetFn(m, fn, 8, size - 8, true);

        // Version info (v7..10)
        if (version >= 7)
        {
            int rem = version;
            for (int i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
            int bits = (version << 12) | rem;
            for (int i = 0; i < 18; i++)
            {
                bool dark = ((bits >> i) & 1) != 0;
                int a = size - 11 + i % 3, b = i / 3;
                SetFn(m, fn, a, b, dark);
                SetFn(m, fn, b, a, dark);
            }
        }
    }

    private static void DrawFormatBits(bool[,] m, int mask, int size)
    {
        // Level M = 00
        int data = (0b00 << 3) | mask;
        int rem = data;
        for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
        int bits = ((data << 10) | rem) ^ 0x5412;

        for (int i = 0; i <= 5; i++) m[i, 8] = ((bits >> i) & 1) != 0;
        m[7, 8] = ((bits >> 6) & 1) != 0;
        m[8, 8] = ((bits >> 7) & 1) != 0;
        m[8, 7] = ((bits >> 8) & 1) != 0;
        for (int i = 9; i < 15; i++) m[8, 14 - i] = ((bits >> i) & 1) != 0;

        for (int i = 0; i < 8; i++) m[8, size - 1 - i] = ((bits >> i) & 1) != 0;
        for (int i = 8; i < 15; i++) m[size - 15 + i, 8] = ((bits >> i) & 1) != 0;
        m[size - 8, 8] = true;
    }

    private static void DrawCodewords(bool[,] m, bool[,] fn, byte[] data, int size)
    {
        int i = 0;
        for (int right = size - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            for (int vert = 0; vert < size; vert++)
            {
                int y = (((right + 1) & 2) == 0) ? size - 1 - vert : vert;
                for (int j = 0; j < 2; j++)
                {
                    int x = right - j;
                    if (!fn[y, x] && i < data.Length * 8)
                    {
                        m[y, x] = ((data[i >> 3] >> (7 - (i & 7))) & 1) != 0;
                        i++;
                    }
                }
            }
        }
    }

    private static void ApplyMask(bool[,] m, bool[,] fn, int mask, int size)
    {
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                if (fn[y, x]) continue;
                bool inv = mask switch
                {
                    0 => (x + y) % 2 == 0,
                    1 => y % 2 == 0,
                    2 => x % 3 == 0,
                    3 => (x + y) % 3 == 0,
                    4 => (x / 3 + y / 2) % 2 == 0,
                    5 => (x * y) % 2 + (x * y) % 3 == 0,
                    6 => ((x * y) % 2 + (x * y) % 3) % 2 == 0,
                    7 => ((x + y) % 2 + (x * y) % 3) % 2 == 0,
                    _ => false,
                };
                if (inv) m[y, x] = !m[y, x];
            }
    }

    private static int PenaltyScore(bool[,] m, int size)
    {
        int score = 0;
        for (int y = 0; y < size; y++)
        {
            int run = 1;
            for (int x = 1; x < size; x++)
            {
                if (m[y, x] == m[y, x - 1]) { run++; if (run == 5) score += 3; else if (run > 5) score++; }
                else run = 1;
            }
        }
        for (int x = 0; x < size; x++)
        {
            int run = 1;
            for (int y = 1; y < size; y++)
            {
                if (m[y, x] == m[y - 1, x]) { run++; if (run == 5) score += 3; else if (run > 5) score++; }
                else run = 1;
            }
        }
        for (int y = 0; y < size - 1; y++)
            for (int x = 0; x < size - 1; x++)
                if (m[y, x] == m[y, x + 1] && m[y, x] == m[y + 1, x] && m[y, x] == m[y + 1, x + 1])
                    score += 3;
        return score;
    }
}