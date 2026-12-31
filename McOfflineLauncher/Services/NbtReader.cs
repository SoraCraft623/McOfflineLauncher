using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace McOfflineLauncher.Services;

public sealed class NbtCompound
{
    public Dictionary<string, object?> Tags { get; } = new(StringComparer.Ordinal);

    public NbtCompound? GetCompound(string key) =>
        Tags.TryGetValue(key, out object? val) ? val as NbtCompound : null;

    public string? GetString(string key) =>
        Tags.TryGetValue(key, out object? val) ? val as string : null;

    public int? GetInt(string key) =>
        Tags.TryGetValue(key, out object? val) && val is int i ? i : null;

    public long? GetLong(string key) =>
        Tags.TryGetValue(key, out object? val) && val is long l ? l : null;

    public sbyte? GetByte(string key) =>
        Tags.TryGetValue(key, out object? val) && val is sbyte b ? b : null;
}

/// <summary>
/// Pure zero-dependency Big-Endian Minecraft NBT reader (supports both GZip-compressed and raw NBT files,
/// such as saves/&lt;world&gt;/level.dat).
/// </summary>
public static class NbtReader
{
    private const int MaxNestingDepth = 64;

    private const byte TagEnd = 0;
    private const byte TagByte = 1;
    private const byte TagShort = 2;
    private const byte TagInt = 3;
    private const byte TagLong = 4;
    private const byte TagFloat = 5;
    private const byte TagDouble = 6;
    private const byte TagByteArray = 7;
    private const byte TagString = 8;
    private const byte TagList = 9;
    private const byte TagCompound = 10;
    private const byte TagIntArray = 11;
    private const byte TagLongArray = 12;

    public static NbtCompound? ReadFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return null;
        }

        using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return ReadStream(fs);
    }

    public static NbtCompound? ReadStream(Stream input)
    {
        byte[] header = new byte[2];
        int headerRead = ReadExactOrLess(input, header, 2);
        if (headerRead < 2)
        {
            return null;
        }

        bool isGzip = header[0] == 0x1F && header[1] == 0x8B;
        using var combined = new MemoryStream();
        combined.Write(header, 0, headerRead);
        input.CopyTo(combined);
        combined.Position = 0;

        Stream dataStream = combined;
        GZipStream? gzip = null;
        try
        {
            if (isGzip)
            {
                gzip = new GZipStream(combined, CompressionMode.Decompress, leaveOpen: true);
                var decompressed = new MemoryStream();
                gzip.CopyTo(decompressed);
                decompressed.Position = 0;
                dataStream = decompressed;
            }

            try
            {
                int rootTagType = dataStream.ReadByte();
                if (rootTagType != TagCompound)
                {
                    return null;
                }

                // Root compound name (usually empty "")
                _ = ReadString(dataStream);
                return ReadCompound(dataStream, depth: 0);
            }
            finally
            {
                if (!ReferenceEquals(dataStream, combined))
                {
                    dataStream.Dispose();
                }
            }
        }
        finally
        {
            gzip?.Dispose();
        }
    }

    private static NbtCompound ReadCompound(Stream s, int depth)
    {
        if (depth > MaxNestingDepth)
        {
            throw new InvalidDataException("NBT compound nesting depth exceeded.");
        }

        var compound = new NbtCompound();
        while (true)
        {
            int tagType = s.ReadByte();
            if (tagType < 0 || tagType == TagEnd)
            {
                break;
            }

            string name = ReadString(s);
            object? value = ReadPayload(s, (byte)tagType, depth + 1);
            compound.Tags[name] = value;
        }

        return compound;
    }

    private static object? ReadPayload(Stream s, byte tagType, int depth)
    {
        switch (tagType)
        {
            case TagByte:
                return unchecked((sbyte)ReadByteChecked(s));
            case TagShort:
                return ReadInt16BigEndian(s);
            case TagInt:
                return ReadInt32BigEndian(s);
            case TagLong:
                return ReadInt64BigEndian(s);
            case TagFloat:
                return BitConverter.Int32BitsToSingle(ReadInt32BigEndian(s));
            case TagDouble:
                return BitConverter.Int64BitsToDouble(ReadInt64BigEndian(s));
            case TagByteArray:
            {
                int len = ReadInt32BigEndian(s);
                if (len < 0 || len > 32 * 1024 * 1024)
                {
                    throw new InvalidDataException($"Invalid NBT byte array length: {len}");
                }
                SkipBytes(s, len);
                return null;
            }
            case TagString:
                return ReadString(s);
            case TagList:
            {
                byte itemType = ReadByteChecked(s);
                int count = ReadInt32BigEndian(s);
                if (count < 0 || count > 1_000_000)
                {
                    throw new InvalidDataException($"Invalid NBT list length: {count}");
                }
                if (depth > MaxNestingDepth)
                {
                    throw new InvalidDataException("NBT list nesting depth exceeded.");
                }

                var list = new List<object?>(Math.Min(count, 64));
                for (int i = 0; i < count; i++)
                {
                    list.Add(ReadPayload(s, itemType, depth + 1));
                }
                return list;
            }
            case TagCompound:
                return ReadCompound(s, depth);
            case TagIntArray:
            {
                int len = ReadInt32BigEndian(s);
                if (len < 0 || len > 8 * 1024 * 1024)
                {
                    throw new InvalidDataException($"Invalid NBT int array length: {len}");
                }
                SkipBytes(s, (long)len * 4);
                return null;
            }
            case TagLongArray:
            {
                int len = ReadInt32BigEndian(s);
                if (len < 0 || len > 4 * 1024 * 1024)
                {
                    throw new InvalidDataException($"Invalid NBT long array length: {len}");
                }
                SkipBytes(s, (long)len * 8);
                return null;
            }
            default:
                throw new InvalidDataException($"Unknown NBT tag type: {tagType}");
        }
    }

    private static string ReadString(Stream s)
    {
        ushort len = ReadUInt16BigEndian(s);
        if (len == 0)
        {
            return string.Empty;
        }

        byte[] buf = new byte[len];
        ReadExactly(s, buf);
        return Encoding.UTF8.GetString(buf);
    }

    private static byte ReadByteChecked(Stream s)
    {
        int b = s.ReadByte();
        if (b < 0)
        {
            throw new EndOfStreamException("Unexpected end of NBT stream.");
        }
        return (byte)b;
    }

    private static ushort ReadUInt16BigEndian(Stream s)
    {
        Span<byte> buf = stackalloc byte[2];
        ReadExactly(s, buf);
        return BinaryPrimitives.ReadUInt16BigEndian(buf);
    }

    private static short ReadInt16BigEndian(Stream s)
    {
        Span<byte> buf = stackalloc byte[2];
        ReadExactly(s, buf);
        return BinaryPrimitives.ReadInt16BigEndian(buf);
    }

    private static int ReadInt32BigEndian(Stream s)
    {
        Span<byte> buf = stackalloc byte[4];
        ReadExactly(s, buf);
        return BinaryPrimitives.ReadInt32BigEndian(buf);
    }

    private static long ReadInt64BigEndian(Stream s)
    {
        Span<byte> buf = stackalloc byte[8];
        ReadExactly(s, buf);
        return BinaryPrimitives.ReadInt64BigEndian(buf);
    }

    private static void SkipBytes(Stream s, long count)
    {
        if (count <= 0)
        {
            return;
        }

        if (s.CanSeek)
        {
            long target = s.Position + count;
            if (target > s.Length)
            {
                throw new EndOfStreamException("Unexpected end of NBT stream.");
            }
            s.Position = target;
            return;
        }

        byte[] scratch = new byte[4096];
        long remaining = count;
        while (remaining > 0)
        {
            int toRead = (int)Math.Min(scratch.Length, remaining);
            int read = s.Read(scratch, 0, toRead);
            if (read <= 0)
            {
                throw new EndOfStreamException("Unexpected end of NBT stream.");
            }
            remaining -= read;
        }
    }

    private static void ReadExactly(Stream s, Span<byte> buffer)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int read = s.Read(buffer[offset..]);
            if (read <= 0)
            {
                throw new EndOfStreamException("Unexpected end of NBT stream.");
            }
            offset += read;
        }
    }

    private static int ReadExactOrLess(Stream s, byte[] buffer, int count)
    {
        int total = 0;
        while (total < count)
        {
            int read = s.Read(buffer, total, count - total);
            if (read <= 0)
            {
                break;
            }
            total += read;
        }
        return total;
    }
}
