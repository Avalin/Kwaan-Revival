namespace KwaanNetwork;

internal enum MessageKind : byte
{
    Content = 1,
    Part = 2,
    Acknowledgement = 3,
    Control = 7,
}

internal enum ControlKind : byte
{
    Connect = 1,
    ConnectResponse = 2,
    ConnectionEstablished = 3,
    Rejected = 4,
    Disconnect = 5,
    Ping = 100,
    Pong = 101,
}

/// <summary>The outer layer of every message. A packet can hold several.</summary>
internal static class Message
{
    internal const int ControlChannel = 0;

    /// <summary>For content that may get lost. It is delivered as it arrives.</summary>
    internal const int UnreliableChannel = 0;

    /// <summary>For content that must arrive once and in order.</summary>
    internal const int ContentChannel = 17;
    internal const int AcknowledgementSize = 3;
    internal const int IdSize = 16;

    internal static byte[] Write(MessageKind kind, int channel, ushort number, ReadOnlySpan<byte> payload) =>
        new MessageWriter().Byte((byte)((int)kind | channel << 3)).UInt16(number).ShortNumber(payload.Length).Bytes(payload).ToArray();

    internal static MessageWriter Control(ControlKind kind) => new MessageWriter().Byte((byte)kind);

    internal static byte[] Write(MessageWriter control) => Write(MessageKind.Control, ControlChannel, 0, control.ToArray());
}
