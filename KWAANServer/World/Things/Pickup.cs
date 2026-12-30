using System.Numerics;
using KwaanGame;
using KwaanNetwork;

namespace KwaanWorld;

/// <summary>Something that a player collects by touching it.</summary>
internal abstract class Pickup(World world, ObjectNames names, Vector3 position) : WorldObject(world, names, position)
{
    public override void Receive(Player player, string name, MessageReader values)
    {
        if (name != "Pickup")
            World.LogUnknown(this, name);
        else if (TryTake(player))
            Remove();
    }

    /// <summary>Returns false if it stays there.</summary>
    protected abstract bool TryTake(Player player);
}

internal sealed class Crystal(World world, Vector3 position) : Pickup(world, ObjectNames.Crystal, position)
{
    protected override bool TryTake(Player player)
    {
        if (World.Maana.IsFull)
            return false;
        World.Maana.Add(1);
        World.Quests.Progress(player, QuestType.CollectMaana);
        return true;
    }
}

/// <summary>A piece of a Paash.</summary>
internal sealed class Coin(World world, SpawnPoint place) : Pickup(world, ObjectNames.Coin, place.Position)
{
    private const int BigValue = 3;

    protected override bool TryTake(Player player)
    {
        player.Character.Paash = Math.Min(player.Character.Paash + (place.Big ? BigValue : 1), Character.MaximumPaash);
        player.Send();
        World.Quests.Progress(player, QuestType.CollectPaash);
        return true;
    }

    protected override void WriteData(MessageWriter writer) => writer.Int32(place.Big ? 1 : 0);
}

internal sealed class Pixel(World world, Vector3 position, PixelColour colour, int amount) : Pickup(world, ObjectNames.Pixel, position)
{
    protected override bool TryTake(Player player)
    {
        player.AddPixels(colour, amount);
        World.Quests.Progress(player, QuestType.CollectPixel, amount: amount);
        return true;
    }

    protected override void WriteData(MessageWriter writer) => writer.Int32((int)colour);
}

/// <summary>What a Taaz scatters over the world, for example petals. All players together need some for the third ritual.</summary>
internal sealed class Collectable(World world, int number, CollectablePlace place) : Pickup(world, ObjectNames.Collectable, place.Position)
{
    protected override bool TryTake(Player player)
    {
        World.Save.TakenCollectables.Add(number);
        World.Save.Collectable++;
        World.CallEveryone(GameManager.Number, "SynchronizeCollectable", message => message.Int32(World.Save.Collectable));
        World.Quests.Progress(player, QuestType.CollectCollectable);
        return true;
    }

    protected override void WriteData(MessageWriter writer) => writer.Int32(place.Construction);
}

/// <summary>A chest that opens once, for one player.</summary>
internal abstract class Chest(World world, Vector3 position) : WorldObject(world, ObjectNames.Treasure, position)
{
    /// <summary>It disappears shortly after that.</summary>
    internal bool IsOpen { get; private set; }

    public override void Receive(Player player, string name, MessageReader values)
    {
        // The game shows how the chest opens and fades.
        const int animation = 1_200;

        if (name != "OpenTreasure")
        {
            World.LogUnknown(this, name);
            return;
        }
        if (IsOpen || !TryGive(player))
            return;
        IsOpen = true;
        CallEveryone("OnTreasureOpened");
        World.After(TimeSpan.FromMilliseconds(animation), Remove);
    }

    /// <summary>Returns false if the chest stays shut.</summary>
    protected abstract bool TryGive(Player player);
}

internal sealed class Treasure(World world, Vector3 position) : Chest(world, position)
{
    // Seen in recordings: about this many of each colour.
    private const int PixelsOfEachColour = 50;

    protected override bool TryGive(Player player)
    {
        foreach (var colour in Enum.GetValues<PixelColour>())
            player.AddPixels(colour, PixelsOfEachColour);
        World.Quests.Progress(player, QuestType.CollectTreasure);
        return true;
    }
}

/// <summary>Three stacked stones. Players meditate next to them.</summary>
internal sealed class MeditationSpot(World world, Vector3 position) : WorldObject(world, ObjectNames.MeditationSpot, position)
{
    private int m_people;

    internal void Join()
    {
        if (++m_people == 1)
            CallEveryone("StartFx");
    }

    internal void Leave()
    {
        if (--m_people == 0)
            CallEveryone("EndFx");
    }

    internal override void Greet(Player player)
    {
        if (m_people > 0)
            Call(player, "StartFx");
    }
}

/// <summary>Stones in a cave. A Mole digs them out.</summary>
internal sealed class Rubble(World world, Zone zone, Vector3 position) : WorldObject(world, ObjectNames.CreatureObject, position)
{
    // There are pictures for bigger piles too, but it is not known how many.
    private const int Size = 1;

    internal Zone Zone => zone;

    public override void Receive(Player player, string name, MessageReader values)
    {
        if (name == "InitializeClient")
            Call(player, "UpdateState", message => message.Int32(Size));
        else
            World.LogUnknown(this, name);
    }

    protected override void WriteData(MessageWriter writer)
    {
        const int stone = 0;

        writer.Int32(stone).Int32(zone.Id).Int32(Size);
    }
}
