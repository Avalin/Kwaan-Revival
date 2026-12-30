using System.Numerics;
using KwaanGame;
using KwaanNetwork;

namespace KwaanWorld;

/// <summary>Kwaan, the tree that everyone draws on. Play starts in the game once its drawing has arrived.</summary>
internal sealed class Tree : WorldObject
{
    // One cell is one pixel of the drawing and one step in the world.
    private const int Width = 512;
    private const int Height = 1024;

    // How deep the drawing sits in the ground, and how much of it each of Kwaan's levels lifts out.
    private const int Depth = 320;
    private const int RowsPerLevel = 10;
    private const int LowestEditableRow = 864;

    private const int ZoneNumber = 17;

    // Guesses: how many gifts there are, and how far from the branches.
    private const int GiftCount = 10;
    private const int GiftDistance = 9;

    // Two recordings from the first day of a server show about this many leaves. How fast they come back is a guess.
    private const int LeafCount = 25;
    private const int LeavesPerPhase = 2;

    // The wiki says that leaves and twigs fall from Kwaan. How often and how far are guesses that fit what recordings show on the ground.
    private const int ShortestFallInterval = 30_000;
    private const int LongestFallInterval = 120_000;
    private const int MostFallen = 12;
    private const float FallHeight = 150;
    private const float FallDistance = 330;

    private static readonly int[] s_falling = [ItemKind.Leaf, ItemKind.Twig];

    private static readonly (int X, int Y)[] s_neighbours = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    private readonly Drawing m_drawing;
    private readonly HiddenGifts m_gifts;
    private readonly List<Fruit> m_fruits = [];

    private long m_nextFall;

    internal Tree(World world) : base(world, ObjectNames.Tree, World.Settings.TreeSpawn)
    {
        if (world.Save.Tree is { } saved)
        {
            m_drawing = new Drawing(Width, Height, saved.Cells);
            m_gifts = new HiddenGifts(world, saved.Gifts, "TREE");
        }
        else
        {
            m_drawing = new Drawing(Width, Height);
            m_gifts = new HiddenGifts(world, [], "TREE");
            StartingTree.Draw(m_drawing, World.Options.HasLaunchDayBranches);
        }
    }

    private int LowestRow => LowestEditableRow - World.Save.Height * RowsPerLevel;

    /// <summary>Hangs up the fruit that was saved. The tree must be in the world by then.</summary>
    internal void Start()
    {
        foreach (var fruit in World.Save.Fruits)
            m_fruits.Add(World.Add(new Fruit(World, this, fruit)));
        while (m_fruits.Count(fruit => fruit.IsLeaf) < LeafCount && GrowLeaf())
        {
        }
    }

    internal void Save(WorldSave save)
    {
        save.Tree = new DrawingSave { Cells = m_drawing.Compress(), Gifts = m_gifts.All };
        save.Fruits.Clear();
        save.Fruits.AddRange(m_fruits.Select(fruit => fruit.Save));
    }

    /// <summary>The lower left corner of a cell.</summary>
    internal Vector3 PositionOf(int x, int y) =>
        Position + new Vector3(x - Width / 2, y - Height / 2 + World.Save.Height * RowsPerLevel - Depth, 0);

    /// <summary>Lifts more of the drawing out of the ground, so that players can draw further down.</summary>
    internal void Grow()
    {
        if (World.Save.Height >= WorldSave.MaximumHeight)
            return;
        World.Save.Height++;
        World.Creatures.LiftTree(RowsPerLevel);
        foreach (var fruit in m_fruits)
            fruit.Position += new Vector3(0, RowsPerLevel, 0);
    }

    public override void Receive(Player player, string name, MessageReader values)
    {
        switch (name)
        {
            case "OnInstantiated":
                Call(player, "SynchronizeState", m_gifts.Write);
                Call(player, "SynchronizeCanvas", m_drawing.WriteUsedPart);
                break;
            case "AddBrik":
                Paint(player, values.Int32(), values.Int32(), values.Int32());
                break;
            case "EraseBrik":
                Erase(player, values.Int32(), values.Int32());
                break;
            case "AddFruit":
                HangFruit(player, values.Int32(), values.Int32(), values.Int32());
                break;
            default:
                World.LogUnknown(this, name);
                break;
        }
    }

    internal override void Tick()
    {
        if (World.Now < m_nextFall)
            return;
        m_nextFall = World.Now + World.Random.Next(ShortestFallInterval, LongestFallInterval);

        // Otherwise, a world without players would slowly drown in dirt.
        if (World.Players.Count == 0 || World.Objects.OfType<DroppedItem>().Count(item => s_falling.Contains(item.Kind.Id)) >= MostFallen)
            return;
        World.Items.Drop(World.Random.Pick(s_falling), Position + new Vector3(World.Random.Between(-FallDistance, FallDistance), FallHeight, 0));
    }

    internal override void StartPhase()
    {
        for (var i = 0; i < LeavesPerPhase && m_fruits.Count(fruit => fruit.IsLeaf) < LeafCount; i++)
            GrowLeaf();
        HideGifts();
        CallEveryone("SynchronizeState", m_gifts.Write);
    }

    /// <summary>Hangs up what drops Tears, once the last step of the ritual is done.</summary>
    internal void GrowStars(int count)
    {
        for (var i = 0; i < count; i++)
            GrowAnywhere(FruitKind.LeafStar);
    }

    internal void Forget(Fruit fruit) => m_fruits.Remove(fruit);

    private static bool IsTrunk(int x, int y) => x is >= StartingTree.TrunkLeft and <= StartingTree.TrunkRight && y <= StartingTree.TrunkTop;

    private bool IsEditable(int x, int y) => m_drawing.Contains(x, y) && y >= LowestRow && !IsTrunk(x, y);

    private bool IsPlainBrown(int x, int y) =>
        PixelType.IsBrown(m_drawing.TypeAt(x, y)) && m_drawing.StateAt(x, y) == CellState.Painted && !IsCovered(x, y);

    private bool IsCovered(int x, int y) => m_fruits.Any(fruit => fruit.Covers(x, y));

    private bool IsFree(int x, int y) => m_drawing.TypeAt(x, y) == PixelType.None && !IsCovered(x, y);

    private void Paint(Player player, int x, int y, int type)
    {
        if (!PixelType.IsBranchShade(type) || !IsEditable(x, y) || IsCovered(x, y) || m_drawing.TypeAt(x, y) == type)
            return;
        var isNew = m_drawing.TypeAt(x, y) == PixelType.None;
        if (isNew && !s_neighbours.Any(next => IsPlainBrown(x + next.X, y + next.Y)))
            return;
        if (!player.TrySpendPixels(PixelColour.Brown, World.Settings.BranchPrice))
            return;

        if (isNew && m_gifts.At(x, y) is { } gift)
        {
            gift = m_gifts.Hit(gift);
            CallEveryone("OnMarkerShieldChanged", message => message.Int32(x).Int32(y).Int32(gift.Shield));
            if (gift.Shield > 0)
                return;
            if (m_gifts.Open(player, gift) is { } creature)
                World.Creatures.SetFree(player, creature, World.Settings.Zones[ZoneNumber], PositionOf(x, y));
        }
        m_drawing.Paint(x, y, type);
        CallEveryone("OnBrikAdded", message => message.Int32(x).Int32(y).Int32(type));
        World.Quests.Progress(player, QuestType.DrawPixel);
        World.Quests.Progress(player, QuestType.DrawBranchPixel);
    }

    private void Erase(Player player, int x, int y)
    {
        // A fruit would hang in the air.
        if (!IsEditable(x, y) || !IsPlainBrown(x, y) || m_fruits.Any(fruit => fruit.HangsOn(x, y)))
            return;
        if (!s_neighbours.Any(next => IsFree(x + next.X, y + next.Y)))
            return;
        if (!player.TrySpendPixels(PixelColour.Brown, World.Settings.ErasePrice))
            return;
        m_drawing.Paint(x, y, PixelType.None);
        CallEveryone("OnBrikErased", message => message.Int32(x).Int32(y));
    }

    private void HangFruit(Player player, int x, int y, int id)
    {
        if (World.Settings.Fruits.Find(id) is not { Cost: > 0 } kind || !HasRoomFor(kind, x, y) || !World.Maana.TrySpend(kind.Cost))
            return;
        World.Log($"{player} hung up a fruit: {kind.Name}");
        Hang(kind, x, y, isFull: false);
        World.Quests.Progress(player, QuestType.CreateIdea, id);
    }

    private bool HasRoomFor(FruitKind kind, int x, int y) => y >= LowestRow && IsPlainBrown(x, y) &&
        kind.Area.All(cell => m_drawing.Contains(CellX(kind, x, cell), CellY(kind, y, cell)) && IsFree(CellX(kind, x, cell), CellY(kind, y, cell)));

    private static int CellX(FruitKind kind, int x, int cell) => x - kind.AnchorX + cell % FruitKind.Size;

    private static int CellY(FruitKind kind, int y, int cell) => y - kind.AnchorY + cell / FruitKind.Size;

    private void Hang(FruitKind kind, int x, int y, bool isFull)
    {
        var save = new FruitSave { Fruit = kind.Id, X = x, Y = y, Birth = World.Save.PhasesSinceStart, IsFull = isFull };
        m_fruits.Add(World.Add(new Fruit(World, this, save)));
    }

    private bool GrowLeaf() => GrowAnywhere(World.Random.Next(2) == 0 ? FruitKind.LeafLeft : FruitKind.LeafRight);

    private bool GrowAnywhere(int id)
    {
        const int attempts = 400;

        var kind = World.Settings.Fruits[id];
        var branches = EditableCells().Where(cell => cell.Y > StartingTree.TrunkTop && PixelType.IsBrown(m_drawing.TypeAt(cell.X, cell.Y))).ToArray();
        foreach (var (x, y) in World.Random.PickSeveral(branches, attempts))
        {
            if (!HasRoomFor(kind, x, y))
                continue;
            Hang(kind, x, y, isFull: true);
            return true;
        }
        return false;
    }

    private void HideGifts()
    {
        const int attempts = 20_000;

        for (var i = 0; i < attempts && m_gifts.Count < GiftCount; i++)
        {
            var (x, y) = (World.Random.Next(Width), World.Random.Next(Math.Max(0, LowestRow), Height));
            if (!IsTrunk(x, y) && IsFree(x, y) && IsNearBranch(x, y))
                m_gifts.Hide(x, y);
        }
    }

    private bool IsNearBranch(int x, int y)
    {
        // Not right next to one, or there would be nothing to draw.
        const int least = 3;

        var isNear = false;
        for (var i = -GiftDistance; i <= GiftDistance; i++)
        {
            for (var j = -GiftDistance; j <= GiftDistance; j++)
            {
                if (!PixelType.IsBrown(m_drawing.TypeAt(x + i, y + j)))
                    continue;
                if (Math.Abs(i) < least && Math.Abs(j) < least)
                    return false;
                isNear = true;
            }
        }
        return isNear;
    }

    private IEnumerable<(int X, int Y)> EditableCells()
    {
        for (var x = 0; x < Width; x++)
        {
            for (var y = Math.Max(0, LowestRow); y < Height; y++)
            {
                if (!IsTrunk(x, y))
                    yield return (x, y);
            }
        }
    }
}
