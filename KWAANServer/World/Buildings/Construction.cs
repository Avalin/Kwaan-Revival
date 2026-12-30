using KwaanGame;
using KwaanNetwork;

namespace KwaanWorld;

/// <summary>Something that players build together by bringing items. Some do nothing but look nice once they are done.</summary>
internal class Construction(World world, ConstructionKind kind, BuildProgress progress) : WorldObject(world, ObjectNames.Construction, kind.Position)
{
    internal ConstructionKind Kind => kind;

    internal bool IsBuilt => progress.Level > 0;

    public override void Receive(Player player, string name, MessageReader values)
    {
        if (name == "UpgradeAdd")
            Bring(player, values.Int32());
        else if (IsBuilt)
            Use(player, name, values);
    }

    /// <summary>Some things only last until midnight.</summary>
    internal void StartDay()
    {
        if (!kind.ResetsDaily || progress is { Level: 0 } && progress.Slots.All(amount => amount == 0))
            return;
        progress.Level = 0;
        Array.Clear(progress.Slots);

        // The game's own code then counts it as built. The new state, which everyone gets on a new day, puts that right.
        CallEveryone("OnDestroyUpgrade");
    }

    /// <summary>A message to the finished building.</summary>
    protected virtual void Use(Player player, string name, MessageReader values) => World.LogUnknown(this, name);

    protected override void WriteData(MessageWriter writer) => writer.Int32(kind.Id);

    private void Bring(Player player, int slot)
    {
        if (IsBuilt || slot < 0 || slot >= kind.Costs.Length || kind.Taaz != 0 && kind.Taaz != World.Save.Taaz)
            return;
        var (item, amount) = (kind.Costs[slot][0], kind.Costs[slot][1]);
        if (progress.Slots[slot] >= amount || !player.Character.Items.Contains(item))
            return;

        // The game reads the progress when it hears that the item is gone, so that must come second.
        progress.Slots[slot]++;
        CallEveryone("OnUpgrade", message => message.Int32(slot).Int32(progress.Slots[slot]));
        player.TryTakeItems([item]);
        World.Quests.Progress(player, QuestType.UseItemInUpgrade, item);

        if (kind.Costs.Where((cost, i) => progress.Slots[i] < cost[1]).Any())
            return;
        progress.Level = 1;
        World.Log($"{player} finished building: {kind.Name}");
        CallEveryone("OnComplete");
    }
}

/// <summary>All of the world's building projects.</summary>
internal sealed class Constructions
{
    // What each finished building can do is only visible in the game's prefabs. These are their numbers.
    private const int Windmill = 2;
    private const int Well = 5;
    private static readonly int[] s_altars = [11, 12, 13, 14];
    private static readonly int[] s_baths = [17, 18, 19, 30];

    /// <summary>The village's storages and the buildings that hold them.</summary>
    private static readonly Dictionary<int, int> s_storages = new() { [1] = 8, [2] = 9, [3] = 10 };

    private readonly Construction[] m_all;

    internal Constructions(World world)
    {
        foreach (var kind in World.Settings.Constructions.All)
        {
            // One bath is free from the start.
            if (!world.Save.Constructions.Exists(progress => progress.Id == kind.Id))
                world.Save.Constructions.Add(new BuildProgress { Id = kind.Id, Level = kind.Costs.Length == 0 ? 1 : 0 });
        }
        m_all = [.. World.Settings.Constructions.All.Select(kind => Create(world, kind))];
    }

    internal bool HasStorage(int storage) => s_storages.TryGetValue(storage, out var building) && m_all.First(one => one.Kind.Id == building).IsBuilt;

    /// <summary>Some doors stay closed until something is built.</summary>
    internal bool IsOpen(Door door) => m_all.All(one => one.Kind.Door != door.Id || one.IsBuilt);

    internal void StartDay()
    {
        foreach (var construction in m_all)
            construction.StartDay();
    }

    private static Construction Create(World world, ConstructionKind kind)
    {
        var progress = world.Save.Constructions.Find(progress => progress.Id == kind.Id)!;
        return world.Add(kind.Id switch
        {
            Windmill => new BottleFiller(world, kind, progress, ItemKind.BottleOfWind),
            Well => new BottleFiller(world, kind, progress, ItemKind.BottleOfWater),
            _ when s_altars.Contains(kind.Id) => new Altar(world, kind, progress),
            _ when s_baths.Contains(kind.Id) => new Bath(world, kind, progress),
            _ => new Construction(world, kind, progress),
        });
    }
}
