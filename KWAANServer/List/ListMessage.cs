using System.Net;
using KwaanNetwork;

namespace KwaanList;

/// <summary>What a world and the list say to each other. The first byte of every message is one of these.</summary>
internal enum ListMessage : byte
{
    /// <summary>World: my name and my public key.</summary>
    Hello = 1,

    /// <summary>List: sign this, so that nobody else can use your name.</summary>
    Question = 2,

    /// <summary>World: the signature.</summary>
    Answer = 3,

    /// <summary>List: my owner has to allow your name first.</summary>
    Wait = 4,

    /// <summary>List: you are in the list now.</summary>
    Welcome = 5,

    /// <summary>List: no, and why.</summary>
    Refused = 6,

    /// <summary>World: what players should see about me.</summary>
    Description = 7,

    /// <summary>World: whether I take new players, and which names I allow or block.</summary>
    Doors = 8,

    /// <summary>World: this player wants to come in, so I need the character.</summary>
    Borrow = 9,

    /// <summary>List: here it is, with the number of this loan.</summary>
    Lend = 10,

    /// <summary>List: this player may not come in.</summary>
    Decline = 11,

    /// <summary>World: how the character is now, while its player is still here.</summary>
    Keep = 12,

    /// <summary>World: the player has left, so take the character back.</summary>
    GiveBack = 13,

    /// <summary>List: the character is saved, so you can forget it.</summary>
    Received = 14,

    /// <summary>List: send this player away.</summary>
    SendAway = 15,

    /// <summary>Both: a packet between a game and a world. It may get lost.</summary>
    Packet = 16,

    /// <summary>Both: a player has paid to say something to all worlds.</summary>
    Signal = 17,
}

internal static class ListProtocol
{
    /// <summary>With which text a world connects. The number changes when the two sides would not understand each other any more.</summary>
    internal const string Application = "Kwaan list 1";

    // In milliseconds. Home routers forget a connection after half a minute of silence.
    internal const int PingInterval = 5_000;
    internal const int Timeout = 20_000;

    // Enough for a full world in which everyone moves.
    internal const int MessagesPerSecond = 20_000;

    /// <summary>In characters.</summary>
    internal const int MaxSignalLength = 250;

    /// <summary>What a world has to sign.</summary>
    internal static byte[] Proof(ReadOnlySpan<byte> question, string name) =>
        new MessageWriter().Text(Application).Bytes(question).Text(name).ToArray();

    internal static MessageWriter Start(ListMessage message) => new MessageWriter().Byte((byte)message);

    /// <summary>Players have made-up addresses here, because a world does not need to know the real ones.</summary>
    internal static byte[] Packet(IPEndPoint player, ReadOnlySpan<byte> packet) =>
        Start(ListMessage.Packet).Bytes(player.Address.GetAddressBytes()).UInt16((ushort)player.Port).Bytes(packet).ToArray();

    internal static (IPEndPoint Player, byte[] Packet) ReadPacket(MessageReader values)
    {
        var address = new IPAddress(values.Bytes(4));
        return (new IPEndPoint(address, values.UInt16()), values.Rest().ToArray());
    }

    internal static bool IsSignal(string text) => text.Length is > 0 and <= MaxSignalLength && !text.Any(char.IsControl);
}
