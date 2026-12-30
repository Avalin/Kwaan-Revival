using System.Numerics;
using KwaanGame;
using KwaanNetwork;

namespace KwaanWorld;

/// <summary>An item that lies somewhere and can be picked up.</summary>
internal class Item(World world, ItemKind kind, Vector3 position) : WorldObject(world, ObjectNames.Item, position)
{
    internal ItemKind Kind => kind;

    public override void Receive(Player player, string name, MessageReader values)
    {
        if (name != "Pickup")
            World.LogUnknown(this, name);
        else if (CanBeTaken && player.TryAddItem(kind.Id))
            Remove();
    }

    protected virtual bool CanBeTaken => true;

    protected override void WriteData(MessageWriter writer) => writer.Int32(kind.Id);
}

/// <summary>An item that someone or something dropped. It rots, and dirt makes that faster.</summary>
internal sealed class DroppedItem : Item
{
    // Guess. The wiki only says that more dirt makes items rot faster.
    private const float FasterPerLevel = 0.25f;

    private readonly int m_birth;

    internal DroppedItem(World world, ItemKind kind, Vector3 position, int birth) : base(world, kind, position)
    {
        m_birth = birth;
        Zone = world.Zones.Under(position);
    }

    internal Zone Zone { get; }

    internal int Age => World.Save.PhasesSinceStart - m_birth;

    /// <summary>The place that is saved. By then it has long fallen down.</summary>
    internal ItemSave Save => new(Kind.Id, IsAboveZone ? Position with { Y = Zone.Centre.Y } : Position, m_birth);

    internal bool HasRotted { get; private set; }

    protected override bool CanBeTaken => !HasRotted;

    private bool IsAboveZone => Position.X >= Zone.X && Position.X <= Zone.X + Zone.Width && Position.Y > Zone.Centre.Y;

    internal override void StartPhase()
    {
        var speed = World.Options.RotSpeed / 100f * (1 + World.Zones.LevelOf(Zone) * FasterPerLevel);
        if (Kind.Life > 0 && Age * speed >= Kind.Life)
            Rot();
    }

    /// <summary>The ground swallows the item, which leaves dirt.</summary>
    internal void Rot()
    {
        // The game plays a short animation first.
        const int animation = 1_500;

        if (HasRotted)
            return;
        HasRotted = true;
        CallEveryone("GetEaten", message => message.Int32(World.Zones.LevelOf(Zone)));
        World.Zones.Add(Zone, 1);
        World.After(TimeSpan.FromMilliseconds(animation), Remove);
    }
}

/// <summary>All items that were dropped.</summary>
internal sealed class DroppedItems(World world)
{
    // Items fall down in the game, so they start a little above the ground.
    private const float DropHeight = 10;

    internal void Start()
    {
        foreach (var save in world.Save.Items)
        {
            if (World.Settings.Items.Find(save.Item) is { } kind)
                world.Add(new DroppedItem(world, kind, save.Position with { Y = save.Position.Y + DropHeight }, save.Birth));
        }
    }

    internal void Save(WorldSave save)
    {
        save.Items.Clear();
        save.Items.AddRange(world.Objects.OfType<DroppedItem>().Where(item => !item.HasRotted).Select(item => item.Save));
    }

    internal void Drop(int item, Vector3 position)
    {
        if (World.Settings.Items.Find(item) is not { } kind)
            return;
        var dropped = world.Add(new DroppedItem(world, kind, position with { Y = position.Y + DropHeight }, world.Save.PhasesSinceStart));

        // A patch of ground only has room for so many. Dirt takes some of that room.
        var there = world.Objects.OfType<DroppedItem>().Where(other => other.Zone == dropped.Zone && !other.HasRotted).ToArray();
        if (there.Length > World.Settings.MaximumItems[world.Zones.LevelOf(dropped.Zone)])
            there.MaxBy(other => other.Age)!.Rot();

        if (kind.Creature != 0)
            world.After(TimeSpan.FromSeconds(kind.CreatureDelay), () => Attract(dropped));
    }

    private void Attract(DroppedItem item)
    {
        if (!item.IsInWorld || World.Settings.Creatures.Find(item.Kind.Creature) is not { } creature)
            return;
        for (var i = 0; i < item.Kind.CreatureCount; i++)
            world.Creatures.Spawn(creature, item.Zone, item.Position, string.Empty);
    }
}
