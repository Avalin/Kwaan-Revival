using System.Buffers.Binary;
using System.Text;

namespace KwaanNetwork;

/// <summary>Writes values the way the game reads them. The formats are in Research/LOBBY-PROTOCOL.md and WORLD-PROTOCOL.md.</summary>
public sealed class MessageWriter
{
    private readonly MemoryStream m_bytes = new();

    public MessageWriter Byte(byte value)
    {
        m_bytes.WriteByte(value);
        return this;
    }

    public MessageWriter UInt16(ushort value)
    {
        Span<byte> bytes = stackalloc byte[sizeof(ushort)];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, value);
        return Bytes(bytes);
    }

    public MessageWriter Int32(int value)
    {
        Span<byte> bytes = stackalloc byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        return Bytes(bytes);
    }

    public MessageWriter UInt32(uint value) => Int32((int)value);

    public MessageWriter Int64(long value)
    {
        Span<byte> bytes = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64LittleEndian(bytes, value);
        return Bytes(bytes);
    }

    public MessageWriter Single(float value)
    {
        Span<byte> bytes = stackalloc byte[sizeof(float)];
        BinaryPrimitives.WriteSingleLittleEndian(bytes, value);
        return Bytes(bytes);
    }

    /// <summary>7 bits per byte. The top bit is set when another byte follows.</summary>
    public MessageWriter ShortNumber(int value)
    {
        var rest = (uint)value;
        while (rest >= 0x80)
        {
            Byte((byte)(rest | 0x80));
            rest >>= 7;
        }
        return Byte((byte)rest);
    }

    public MessageWriter Text(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        return ShortNumber(bytes.Length).Bytes(bytes);
    }

    public MessageWriter Bytes(ReadOnlySpan<byte> value)
    {
        m_bytes.Write(value);
        return this;
    }

    public byte[] ToArray() => m_bytes.ToArray();

    /// <summary>Returns everything written so far and starts again.</summary>
    public byte[] TakeAll()
    {
        var bytes = ToArray();
        m_bytes.SetLength(0);
        return bytes;
    }
}
