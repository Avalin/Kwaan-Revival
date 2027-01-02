using System.Numerics;
using KwaanNetwork;

namespace KwaanWorld;

/// <summary>Something that the game can send messages to.</summary>
internal interface IReceiver
{
    void Receive(Player player, string name, MessageReader values);
}

/// <summary>Something that every player in the world has a copy of.</summary>
/// <param name="names">Which object the game creates. The game knows them under these names.</param>
internal abstract class WorldObject(World world, ObjectNames names, Vector3 position) : IReceiver
{
    /// <summary>The owner of objects that belong to no player.</summary>
    internal const ushort Server = ushort.MaxValue;

    private const ushort Group = 1;

    /// <summary>0 until the object is in the world.</summary>
    internal ushort Number { get; set; }

    internal virtual ushort Owner => Server;

    internal Vector3 Position { get; set; } = position;

    internal bool IsInWorld => Number != 0;

    protected World World { get; } = world;

    /// <summary>The message that makes this object appear, where it is right now.</summary>
    internal byte[] Appearance()
    {
        var writer = WorldMessage.ObjectAppears(Number, World.Now).UInt16(Owner).UInt16(Group)
            .Position(Position).Rotation(Quaternion.Identity)
            .Text(names.ForOthers).Text(names.ForOwner).Text(names.OnServer);
        WriteData(writer);
        return writer.ToArray();
    }

    public virtual void Receive(Player player, string name, MessageReader values) => World.LogUnknown(this, name);

    /// <summary>Runs several times a second.</summary>
    internal virtual void Tick()
    {
    }

    /// <summary>Runs at the start of every phase but the first.</summary>
    internal virtual void StartPhase()
    {
    }

    /// <summary>Tells a player who has just arrived what is not in the object's first message. Many objects are asked for it instead.</summary>
    internal virtual void Greet(Player player)
    {
    }

    /// <summary>Takes the object out of every game.</summary>
    internal void Remove() => World.Remove(this);

    /// <summary>Extra values for the new object. What they mean depends on the object.</summary>
    protected virtual void WriteData(MessageWriter writer)
    {
    }

    protected void Call(Player player, string name, Action<MessageWriter>? writeValues = null) =>
        World.Call(player, Number, name, writeValues);

    protected void CallEveryone(string name, Action<MessageWriter>? writeValues = null) =>
        World.CallEveryone(Number, name, writeValues);

    protected void CallOthers(Player except, string name, Action<MessageWriter>? writeValues = null, bool mayGetLost = false) =>
        World.CallEveryone(Number, name, writeValues, except, mayGetLost);
}

/// <param name="OnServer">The game ignores this one.</param>
internal sealed record ObjectNames(string ForOthers, string ForOwner, string OnServer)
{
    internal static readonly ObjectNames Player = new("RemoteDwaal", "LocalDwaal", "ServerDwaal");
    internal static readonly ObjectNames Tree = OfServer("Kwaan");
    internal static readonly ObjectNames Creature = OfServer("Crit");
    internal static readonly ObjectNames CreatureObject = OfServer("CritObject");
    internal static readonly ObjectNames Crystal = OfServer("Glyph");
    internal static readonly ObjectNames Pixel = OfServer("Brik");
    internal static readonly ObjectNames Coin = OfServer("Paash");
    internal static readonly ObjectNames Treasure = OfServer("Treasure");
    internal static readonly ObjectNames Collectable = OfServer("Collectable");
    internal static readonly ObjectNames Item = OfServer("Item");
    internal static readonly ObjectNames MeditationSpot = OfServer("MeditationZone");
    internal static readonly ObjectNames Construction = OfServer("Upgrade");
    internal static readonly ObjectNames Npc = OfServer("Npc");
    internal static readonly ObjectNames Flower = OfServer("Flower");
    internal static readonly ObjectNames Painting = OfServer("Painting");
    internal static readonly ObjectNames Fruit = OfServer("IdeaPattern");
    internal static readonly ObjectNames Block = OfServer("PhysicBlock");
    internal static readonly ObjectNames MovingObject = OfServer("MovingObject");
    internal static readonly ObjectNames Trigger = OfServer("Trigger");
    internal static readonly ObjectNames RespawnBooth = OfServer("Respawn");

    private static ObjectNames OfServer(string name) => new("Remote" + name, "Remote" + name, "Server" + name);
}
