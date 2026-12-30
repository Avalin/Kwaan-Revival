using System.Buffers.Binary;
using System.Text;

namespace KwaanNetwork;

/// <summary>
/// Reads what <see cref="MessageWriter"/> writes. The bytes come from the network and can be anything,
/// so running out of them throws <see cref="InvalidDataException"/>.
/// </summary>
public ref struct MessageReader(ReadOnlySpan<byte> bytes)
{
    private ReadOnlySpan<byte> m_rest = bytes;

    public readonly bool AtEnd => m_rest.IsEmpty;

    public byte Byte() => Bytes(1)[0];

    public ushort UInt16() => BinaryPrimitives.ReadUInt16LittleEndian(Bytes(sizeof(ushort)));

    public int Int32() => BinaryPrimitives.ReadInt32LittleEndian(Bytes(sizeof(int)));

    public long Int64() => BinaryPrimitives.ReadInt64LittleEndian(Bytes(sizeof(long)));

    /// <summary>Never "not a number" or endless. The game does not send such values, and they would spoil everything they are added to.</summary>
    public float Single()
    {
        var value = BinaryPrimitives.ReadSingleLittleEndian(Bytes(sizeof(float)));
        return float.IsFinite(value) ? value : throw new InvalidDataException("Not a usable number");
    }

    public int ShortNumber()
    {
        long value = 0;
        for (var shift = 0; shift < 35; shift += 7)
        {
            var next = Byte();
            value |= (long)(next & 0x7F) << shift;
            if ((next & 0x80) == 0)
                return value <= int.MaxValue ? (int)value : throw new InvalidDataException("Number too large");
        }
        throw new InvalidDataException("Number too long");
    }

    public string Text() => Encoding.UTF8.GetString(Bytes(ShortNumber()));

    public ReadOnlySpan<byte> Bytes(int count)
    {
        if (count > m_rest.Length)
            throw new InvalidDataException("Message ends too early");
        var result = m_rest[..count];
        m_rest = m_rest[count..];
        return result;
    }

    public ReadOnlySpan<byte> Rest() => Bytes(m_rest.Length);
}
