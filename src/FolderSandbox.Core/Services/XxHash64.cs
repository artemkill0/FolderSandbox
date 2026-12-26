namespace FolderSandbox.Core.Services;

/// <summary>
/// Minimal xxHash64 implementation (no external deps). Used for content hashing.
/// </summary>
public static class XxHash64
{
    private const ulong Prime1 = 11400714785074694791UL;
    private const ulong Prime2 = 14029467366897019727UL;
    private const ulong Prime3 = 1609587929392839161UL;
    private const ulong Prime4 = 9650029242287828579UL;
    private const ulong Prime5 = 2870177450012600261UL;

    public static ulong ComputeHash(ReadOnlySpan<byte> data, ulong seed = 0)
    {
        ulong hash;
        int len = data.Length;
        int index = 0;

        if (len >= 32)
        {
            ulong v1 = seed + Prime1 + Prime2;
            ulong v2 = seed + Prime2;
            ulong v3 = seed;
            ulong v4 = seed - Prime1;

            int limit = len - 32;
            do
            {
                v1 = Round(v1, ReadUInt64(data, index)); index += 8;
                v2 = Round(v2, ReadUInt64(data, index)); index += 8;
                v3 = Round(v3, ReadUInt64(data, index)); index += 8;
                v4 = Round(v4, ReadUInt64(data, index)); index += 8;
            } while (index <= limit);

            hash = RotateLeft(v1, 1) + RotateLeft(v2, 7) + RotateLeft(v3, 12) + RotateLeft(v4, 18);
            hash = MergeRound(hash, v1);
            hash = MergeRound(hash, v2);
            hash = MergeRound(hash, v3);
            hash = MergeRound(hash, v4);
        }
        else
        {
            hash = seed + Prime5;
        }

        hash += (ulong)len;

        while (index + 8 <= len)
        {
            ulong k1 = Round(0, ReadUInt64(data, index));
            hash ^= k1;
            hash = RotateLeft(hash, 27) * Prime1 + Prime4;
            index += 8;
        }

        if (index + 4 <= len)
        {
            hash ^= (ulong)ReadUInt32(data, index) * Prime1;
            hash = RotateLeft(hash, 23) * Prime2 + Prime3;
            index += 4;
        }

        while (index < len)
        {
            hash ^= data[index] * Prime5;
            hash = RotateLeft(hash, 11) * Prime1;
            index++;
        }

        return Avalanche(hash);
    }

    public static ulong ComputeHash(Stream stream, ulong seed = 0)
    {
        if (stream is null) throw new ArgumentNullException(nameof(stream));

        var buffer = new byte[32 * 4096];
        ulong totalLen = 0;
        ulong v1 = seed + Prime1 + Prime2;
        ulong v2 = seed + Prime2;
        ulong v3 = seed;
        ulong v4 = seed - Prime1;
        bool large = false;

        var tail = new byte[32];
        int tailLen = 0;

        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            totalLen += (ulong)read;
            int offset = 0;

            if (tailLen > 0)
            {
                int need = 32 - tailLen;
                if (read < need)
                {
                    Buffer.BlockCopy(buffer, 0, tail, tailLen, read);
                    tailLen += read;
                    continue;
                }

                Buffer.BlockCopy(buffer, 0, tail, tailLen, need);
                v1 = Round(v1, ReadUInt64(tail, 0));
                v2 = Round(v2, ReadUInt64(tail, 8));
                v3 = Round(v3, ReadUInt64(tail, 16));
                v4 = Round(v4, ReadUInt64(tail, 24));
                large = true;
                offset += need;
                tailLen = 0;
            }

            int remaining = read - offset;
            while (remaining >= 32)
            {
                v1 = Round(v1, ReadUInt64(buffer, offset)); offset += 8;
                v2 = Round(v2, ReadUInt64(buffer, offset)); offset += 8;
                v3 = Round(v3, ReadUInt64(buffer, offset)); offset += 8;
                v4 = Round(v4, ReadUInt64(buffer, offset)); offset += 8;
                remaining -= 32;
                large = true;
            }

            if (remaining > 0)
            {
                Buffer.BlockCopy(buffer, offset, tail, 0, remaining);
                tailLen = remaining;
            }
        }

        ulong hash;
        if (large)
        {
            hash = RotateLeft(v1, 1) + RotateLeft(v2, 7) + RotateLeft(v3, 12) + RotateLeft(v4, 18);
            hash = MergeRound(hash, v1);
            hash = MergeRound(hash, v2);
            hash = MergeRound(hash, v3);
            hash = MergeRound(hash, v4);
        }
        else
        {
            hash = seed + Prime5;
        }

        hash += totalLen;

        int idx = 0;
        while (idx + 8 <= tailLen)
        {
            ulong k1 = Round(0, ReadUInt64(tail, idx));
            hash ^= k1;
            hash = RotateLeft(hash, 27) * Prime1 + Prime4;
            idx += 8;
        }
        if (idx + 4 <= tailLen)
        {
            hash ^= (ulong)ReadUInt32(tail, idx) * Prime1;
            hash = RotateLeft(hash, 23) * Prime2 + Prime3;
            idx += 4;
        }
        while (idx < tailLen)
        {
            hash ^= tail[idx] * Prime5;
            hash = RotateLeft(hash, 11) * Prime1;
            idx++;
        }

        return Avalanche(hash);
    }

    public static string ComputeHashHex(Stream stream, ulong seed = 0)
        => ComputeHash(stream, seed).ToString("x16");

    public static string ComputeHashHex(ReadOnlySpan<byte> data, ulong seed = 0)
        => ComputeHash(data, seed).ToString("x16");

    private static ulong Round(ulong acc, ulong input)
    {
        acc += input * Prime2;
        acc = RotateLeft(acc, 31);
        acc *= Prime1;
        return acc;
    }

    private static ulong MergeRound(ulong acc, ulong val)
    {
        val = Round(0, val);
        acc ^= val;
        acc = acc * Prime1 + Prime4;
        return acc;
    }

    private static ulong Avalanche(ulong hash)
    {
        hash ^= hash >> 33;
        hash *= Prime2;
        hash ^= hash >> 29;
        hash *= Prime3;
        hash ^= hash >> 32;
        return hash;
    }

    private static ulong RotateLeft(ulong value, int count) => (value << count) | (value >> (64 - count));

    private static ulong ReadUInt64(ReadOnlySpan<byte> data, int offset)
    {
        return (ulong)data[offset]
            | ((ulong)data[offset + 1] << 8)
            | ((ulong)data[offset + 2] << 16)
            | ((ulong)data[offset + 3] << 24)
            | ((ulong)data[offset + 4] << 32)
            | ((ulong)data[offset + 5] << 40)
            | ((ulong)data[offset + 6] << 48)
            | ((ulong)data[offset + 7] << 56);
    }

    private static uint ReadUInt32(ReadOnlySpan<byte> data, int offset)
    {
        return (uint)data[offset]
            | ((uint)data[offset + 1] << 8)
            | ((uint)data[offset + 2] << 16)
            | ((uint)data[offset + 3] << 24);
    }

    private static ulong ReadUInt64(byte[] data, int offset)
    {
        return (ulong)data[offset]
            | ((ulong)data[offset + 1] << 8)
            | ((ulong)data[offset + 2] << 16)
            | ((ulong)data[offset + 3] << 24)
            | ((ulong)data[offset + 4] << 32)
            | ((ulong)data[offset + 5] << 40)
            | ((ulong)data[offset + 6] << 48)
            | ((ulong)data[offset + 7] << 56);
    }

    private static uint ReadUInt32(byte[] data, int offset)
    {
        return (uint)data[offset]
            | ((uint)data[offset + 1] << 8)
            | ((uint)data[offset + 2] << 16)
            | ((uint)data[offset + 3] << 24);
    }
}
