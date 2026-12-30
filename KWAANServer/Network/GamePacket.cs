namespace KwaanNetwork;

/// <summary>What someone who only passes packets on needs to know about them.</summary>
public static class GamePacket
{
    /// <summary>Whether this packet asks for a new connection.</summary>
    /// <param name="application">The text with which the game says what it wants to connect to.</param>
    public static bool IsConnect(ReadOnlySpan<byte> packet, string application) =>
        TryReadControl(packet, ControlKind.Connect, out var values) && TryReadText(values, out var text) && text == application;

    public static bool IsPing(ReadOnlySpan<byte> packet) => TryReadControl(packet, ControlKind.Ping, out _);

    /// <summary>Tells a game that its connection is over.</summary>
    public static byte[] Goodbye(string reason) => Pad(Message.Write(Message.Control(ControlKind.Disconnect).Text(reason)));

    /// <summary>Goes through the messages of a packet that must arrive, and puts others in their place.</summary>
    /// <param name="change">Gets the content of a message and returns the new one, or null to keep it.</param>
    /// <returns>The new packet, or the same one if nothing was changed.</returns>
    /// <exception cref="InvalidDataException">Not a packet from the game.</exception>
    public static byte[] Change(byte[] packet, Func<byte[], byte[]?> change)
    {
        MessageWriter? result = null;
        var reader = new MessageReader(packet);
        var start = 0;
        while (!reader.AtEnd)
        {
            var header = reader.Byte();
            if (header == 0)
            {
                result?.Byte(0);
                start++;
                continue; // Filling at the end of a short packet.
            }
            var number = reader.UInt16();
            var payload = reader.Bytes(reader.ShortNumber()).ToArray();
            var kind = (MessageKind)(header & 7);
            var channel = header >> 3;
            var changed = kind == MessageKind.Content && channel == Message.ContentChannel ? change(payload) : null;
            if (changed != null)
                result ??= new MessageWriter().Bytes(packet.AsSpan(0, start));
            var message = Message.Write(kind, channel, number, changed ?? payload);
            result?.Bytes(message);
            start += Message.Write(kind, channel, number, payload).Length;
        }
        return result == null ? packet : Pad(result.ToArray());
    }

    /// <summary>The game ignores packets that are shorter than this.</summary>
    internal static byte[] Pad(byte[] packet)
    {
        const int minSize = 18;

        if (packet.Length < minSize)
            Array.Resize(ref packet, minSize);
        return packet;
    }

    private static bool TryReadControl(ReadOnlySpan<byte> packet, ControlKind wanted, out byte[] values)
    {
        values = [];
        try
        {
            var reader = new MessageReader(packet);
            if ((MessageKind)(reader.Byte() & 7) != MessageKind.Control)
                return false;
            reader.UInt16();
            var payload = new MessageReader(reader.Bytes(reader.ShortNumber()));
            var kind = (ControlKind)payload.Byte();
            values = payload.Rest().ToArray();
            return kind == wanted;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    private static bool TryReadText(byte[] values, out string text)
    {
        text = string.Empty;
        try
        {
            text = new MessageReader(values).Text();
            return true;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }
}
