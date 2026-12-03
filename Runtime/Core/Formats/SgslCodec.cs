using System.Buffers.Binary;

namespace Edf3Koreanizer.Core.Formats;

/// <summary>
/// Decompresses the SGSL wrapper used by Earth Defense Force 2017 / EDF3.
/// SGSL is an LZSS variant with a 4096-byte history buffer whose cursor
/// advances by 16 physical slots for every logical byte.
/// </summary>
public static class SgslCodec
{
    private const int HeaderSize = 8;
    private const int HistorySize = 4096;
    private const int InitialHistoryPosition = 3823;

    public static bool IsSgsl(ReadOnlySpan<byte> data) =>
        data.Length >= 4 &&
        data[0] == (byte)'S' &&
        data[1] == (byte)'G' &&
        data[2] == (byte)'S' &&
        data[3] == (byte)'L';

    public static byte[] Decompress(ReadOnlySpan<byte> input)
    {
        if (input.Length < HeaderSize)
        {
            throw new InvalidDataException("SGSL header is truncated.");
        }

        if (!IsSgsl(input))
        {
            throw new InvalidDataException("The input does not start with an SGSL header.");
        }

        var outputSize = BinaryPrimitives.ReadInt32LittleEndian(input.Slice(4, 4));
        if (outputSize < 0)
        {
            throw new InvalidDataException($"Invalid SGSL output size: {outputSize}.");
        }

        var output = new byte[outputSize];
        var history = new byte[HistorySize];
        var inputPosition = HeaderSize;
        var outputPosition = 0;
        var historyPosition = InitialHistoryPosition;
        byte flags = 0;
        var availableFlagBits = 0;

        while (outputPosition < output.Length)
        {
            if (availableFlagBits == 0)
            {
                flags = ReadByte(input, ref inputPosition, "flag byte");
                availableFlagBits = 8;
            }

            if ((flags & 1) != 0)
            {
                var value = ReadByte(input, ref inputPosition, "literal byte");
                WriteByte(value);
            }
            else
            {
                if (inputPosition + 2 > input.Length)
                {
                    throw new InvalidDataException(
                        $"SGSL back-reference is truncated at input offset 0x{inputPosition:X}.");
                }

                var token = BinaryPrimitives.ReadUInt16BigEndian(input.Slice(inputPosition, 2));
                inputPosition += 2;

                var copyPosition = token >> 4;
                var copyLength = (token & 0x0F) + 3;

                for (var index = 0; index < copyLength && outputPosition < output.Length; index++)
                {
                    var value = history[copyPosition];
                    WriteByte(value);
                    copyPosition = AdvanceHistoryPosition(copyPosition);
                }
            }

            flags >>= 1;
            availableFlagBits--;
        }

        return output;

        void WriteByte(byte value)
        {
            output[outputPosition++] = value;
            history[historyPosition] = value;
            historyPosition = AdvanceHistoryPosition(historyPosition);
        }
    }

    /// <summary>
    /// Produces a valid SGSL stream using literal blocks only. It is larger than
    /// an optimized stream, but deterministic and ideal for safe first-pass
    /// patching. A match-finding encoder can replace this without changing the
    /// file-format API.
    /// </summary>
    public static byte[] CompressLiteralOnly(ReadOnlySpan<byte> input)
    {
        using var output = new MemoryStream(HeaderSize + input.Length + (input.Length + 7) / 8);
        output.WriteByte((byte)'S');
        output.WriteByte((byte)'G');
        output.WriteByte((byte)'S');
        output.WriteByte((byte)'L');

        Span<byte> sizeBytes = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(sizeBytes, input.Length);
        var sizeBuffer = sizeBytes.ToArray();
        output.Write(sizeBuffer, 0, sizeBuffer.Length);

        var position = 0;
        while (position < input.Length)
        {
            var literalCount = Math.Min(8, input.Length - position);
            output.WriteByte((byte)((1 << literalCount) - 1));
            var literal = input.Slice(position, literalCount).ToArray();
            output.Write(literal, 0, literal.Length);
            position += literalCount;
        }

        return output.ToArray();
    }

    /// <summary>
    /// Produces a compressed SGSL stream (LZSS with back-references), close to the
    /// size of the game's own files. The result is checked by decompressing it again,
    /// so a mismatch throws instead of producing a broken file.
    /// </summary>
    /// <remarks>
    /// How the history buffer works, in logical terms: it is an ordinary 4096-byte
    /// ring buffer whose write cursor starts at logical position 4078 (4096 - 18).
    /// Only the physical slot numbering is shuffled: logical position L lives at
    /// physical slot (L % 256) * 16 + L / 256, which is exactly what
    /// <see cref="AdvanceHistoryPosition"/> walks through. A back-reference stores the
    /// physical slot of its first byte, so the encoder converts a logical position.
    /// </remarks>
    public static byte[] Compress(ReadOnlySpan<byte> input)
    {
        var data = input.ToArray();
        var compressed = new SgslEncoder(data).Encode();

        var check = Decompress(compressed);
        if (!check.AsSpan().SequenceEqual(data))
        {
            throw new InvalidDataException("SGSL compression self-check failed.");
        }

        return compressed;
    }

    private sealed class SgslEncoder
    {
        private const int MinMatch = 3;
        private const int MaxMatch = 18;
        private const int MaxChain = 256;
        private const int HashSize = 1 << 16;
        private const int InitialLogicalPosition = HistorySize - MaxMatch;

        private readonly byte[] _data;
        private readonly int[] _head = new int[HashSize];
        private readonly int[] _previous = new int[HistorySize];
        private int _nextToInsert;

        public SgslEncoder(byte[] data)
        {
            _data = data;
            for (var index = 0; index < _head.Length; index++)
            {
                _head[index] = -1;
            }
        }

        public byte[] Encode()
        {
            using var output = new MemoryStream(HeaderSize + _data.Length / 2 + 16);
            output.WriteByte((byte)'S');
            output.WriteByte((byte)'G');
            output.WriteByte((byte)'S');
            output.WriteByte((byte)'L');
            Span<byte> sizeBytes = stackalloc byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(sizeBytes, _data.Length);
            output.Write(sizeBytes.ToArray(), 0, 4);

            // One flag byte (bit 0 first; 1 = literal, 0 = back-reference) followed by its 8 items.
            var group = new byte[16];
            var groupLength = 0;
            byte flags = 0;
            var itemCount = 0;

            void FlushGroup()
            {
                output.WriteByte(flags);
                output.Write(group, 0, groupLength);
                flags = 0;
                itemCount = 0;
                groupLength = 0;
            }

            var position = 0;
            while (position < _data.Length)
            {
                var (length, distance) = FindMatch(position);

                // Lazy matching: if the next byte starts a longer match, emit this byte as a literal.
                if (length >= MinMatch && length < MaxMatch && position + 1 < _data.Length)
                {
                    var (nextLength, _) = FindMatch(position + 1);
                    if (nextLength > length)
                    {
                        length = 0;
                    }
                }

                if (length >= MinMatch)
                {
                    var sourceLogical = (InitialLogicalPosition + position - distance) & (HistorySize - 1);
                    var physical = (sourceLogical % 256) * 16 + sourceLogical / 256;
                    var token = (physical << 4) | (length - MinMatch);
                    group[groupLength++] = (byte)(token >> 8);
                    group[groupLength++] = (byte)token;
                    position += length;
                }
                else
                {
                    flags |= (byte)(1 << itemCount);
                    group[groupLength++] = _data[position];
                    position++;
                }

                itemCount++;
                if (itemCount == 8)
                {
                    FlushGroup();
                }
            }

            if (itemCount > 0)
            {
                FlushGroup();
            }

            return output.ToArray();
        }

        // Longest earlier match within the 4096-byte window, as (length, distance).
        private (int Length, int Distance) FindMatch(int position)
        {
            InsertUpTo(position);
            if (position + MinMatch > _data.Length)
            {
                return (0, 0);
            }

            var maxLength = Math.Min(MaxMatch, _data.Length - position);
            var bestLength = 0;
            var bestDistance = 0;
            var candidate = _head[Hash(position)];
            for (var chain = 0; candidate >= 0 && chain < MaxChain; chain++)
            {
                var distance = position - candidate;
                if (distance > HistorySize)
                {
                    break;
                }

                var length = 0;
                while (length < maxLength && _data[candidate + length] == _data[position + length])
                {
                    length++;
                }

                if (length > bestLength)
                {
                    bestLength = length;
                    bestDistance = distance;
                    if (length == maxLength)
                    {
                        break;
                    }
                }

                var next = _previous[candidate & (HistorySize - 1)];
                if (next >= candidate)
                {
                    break;
                }

                candidate = next;
            }

            return (bestLength, bestDistance);
        }

        // Adds every position before `position` to the hash chains.
        private void InsertUpTo(int position)
        {
            while (_nextToInsert < position)
            {
                if (_nextToInsert + MinMatch <= _data.Length)
                {
                    var hash = Hash(_nextToInsert);
                    _previous[_nextToInsert & (HistorySize - 1)] = _head[hash];
                    _head[hash] = _nextToInsert;
                }

                _nextToInsert++;
            }
        }

        private int Hash(int position) =>
            ((_data[position] << 8) ^ (_data[position + 1] << 4) ^ _data[position + 2]) & (HashSize - 1);
    }

    public static byte[] DecompressFile(string inputPath)
    {
        if (string.IsNullOrWhiteSpace(inputPath))
        {
            throw new ArgumentException("Input path is required.", nameof(inputPath));
        }
        return Decompress(File.ReadAllBytes(inputPath));
    }

    private static byte ReadByte(ReadOnlySpan<byte> input, ref int position, string purpose)
    {
        if ((uint)position >= (uint)input.Length)
        {
            throw new InvalidDataException(
                $"SGSL {purpose} is missing at input offset 0x{position:X}.");
        }

        return input[position++];
    }

    private static int AdvanceHistoryPosition(int position)
    {
        var next = position + 16;

        if (next == 4111)
        {
            return 0;
        }

        if (next >= HistorySize)
        {
            return next - 4095;
        }

        return next;
    }
}
