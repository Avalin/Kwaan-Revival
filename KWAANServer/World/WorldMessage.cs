using System.Numerics;
using KwaanNetwork;

namespace KwaanWorld;

/// <summary>Messages of the connection itself. The library knows more, but this game does not need them.</summary>
internal enum SystemMessage : byte
{
    None = 0,
    ExistingObjects = 3,
    Join = 6,
    Welcome = 7,
    Refused = 8,
    ObjectAppears = 9,
    RemovePlayersObjects = 11,
    RemoveObject = 12,
}

/// <summary>Writes the start of a message to the game. The format is in Research/WORLD-PROTOCOL.md.</summary>
internal static class WorldMessage
{
    // The first byte of a message says which fields follow.
    internal const int FromPlayer = 1;
    internal const int TargetBits = 6;
    internal const int ForPlayer = 2;
    internal const int ForEveryone = 4;
    internal const int ForAllButOne = 6;
    internal const int ContentBits = 24;
    internal const int Named = 8;
    internal const int SystemAboutObject = 16;
    internal const int NamedAndKept = 24;
    internal const int TimeBits = 96;
    internal const int ShortTime = 32;
    internal const int MediumTime = 64;
    internal const int LongTime = 96;
    internal const int WithTypeLabels = 128;

    internal static MessageWriter ToEveryone(SystemMessage message) =>
        new MessageWriter().Byte(ForEveryone).Byte((byte)message);

    internal static MessageWriter ObjectDisappears(ushort objectNumber) =>
        new MessageWriter().Byte(ForEveryone | SystemAboutObject).UInt16(objectNumber).Byte((byte)SystemMessage.RemoveObject);

    internal static MessageWriter ToPlayer(ushort player, SystemMessage message) =>
        new MessageWriter().Byte(ForPlayer).UInt16(player).Byte((byte)message);

    /// <summary>Calls one of the game's own methods on an object.</summary>
    internal static MessageWriter ToPlayer(ushort player, ushort objectNumber, string name, long clock) =>
        new MessageWriter().Byte(ForPlayer | Named | ShortTime).UInt16(player).UInt16(objectNumber).Text(name).UInt16((ushort)clock);

    internal static MessageWriter ObjectAppears(ushort objectNumber, long clock) =>
        new MessageWriter().Byte(ForEveryone | SystemAboutObject | LongTime).UInt16(objectNumber).Byte((byte)SystemMessage.ObjectAppears)
            .UInt32((uint)clock).Byte((byte)(clock >> 32));

    internal static MessageWriter Position(this MessageWriter writer, Vector3 position) =>
        writer.Single(position.X).Single(position.Y).Single(position.Z);

    internal static MessageWriter Rotation(this MessageWriter writer, Quaternion rotation) =>
        writer.Single(rotation.X).Single(rotation.Y).Single(rotation.Z).Single(rotation.W);

    internal static MessageWriter Flag(this MessageWriter writer, bool value) => writer.Byte(value ? (byte)1 : (byte)0);

    internal static bool Flag(this ref MessageReader reader) => reader.Byte() != 0;

    /// <exception cref="InvalidDataException">The place is far outside the world.</exception>
    internal static Vector3 Position(this ref MessageReader reader)
    {
        const float farthest = 100_000;

        var position = new Vector3(reader.Single(), reader.Single(), reader.Single());
        var isInside = Vector3.Abs(position) is { X: < farthest, Y: < farthest, Z: < farthest };
        return isInside ? position : throw new InvalidDataException("Outside the world");
    }
}

/// <summary>A message from the game. It is either a system message or has a name.</summary>
internal readonly ref struct ReceivedMessage
{
    /// <exception cref="InvalidDataException">The bytes are not a complete message.</exception>
    internal ReceivedMessage(byte[] content)
    {
        var reader = new MessageReader(content);
        var header = reader.Byte();
        if ((header & WorldMessage.WithTypeLabels) != 0)
            throw new InvalidDataException("The game never labels its values");

        // Players could ask the server to pass a message on to others. This game never does.
        IsForServer = (header & (WorldMessage.TargetBits | WorldMessage.FromPlayer)) == 0;
        if ((header & WorldMessage.FromPlayer) != 0)
            reader.UInt16();
        if ((header & WorldMessage.TargetBits) is WorldMessage.ForPlayer or WorldMessage.ForAllButOne)
            reader.UInt16();

        var kind = header & WorldMessage.ContentBits;
        if (kind != 0)
            ObjectNumber = reader.UInt16();
        if (kind is WorldMessage.Named or WorldMessage.NamedAndKept)
            Name = reader.Text();
        else
            System = (SystemMessage)reader.Byte();

        reader.Bytes((header & WorldMessage.TimeBits) switch
        {
            WorldMessage.ShortTime => 2,
            WorldMessage.MediumTime => 3,
            WorldMessage.LongTime => 5,
            _ => 0,
        });
        Values = reader;
    }

    internal bool IsForServer { get; }

    internal ushort ObjectNumber { get; }

    internal string Name { get; } = string.Empty;

    internal SystemMessage System { get; }

    internal MessageReader Values { get; }
}
