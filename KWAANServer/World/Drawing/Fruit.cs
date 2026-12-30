using System.Numerics;
using KwaanGame;
using KwaanNetwork;

namespace KwaanWorld;

/// <summary>A fruit or leaf on the tree. Once a fruit is painted, it drops items from time to time.</summary>
internal sealed class Fruit : WorldObject
{
    // Seen in recordings: a fruit is gone at the third phase change after it was made.
    private const int FruitLife = 3;

    // Guess. Leaves come and go slowly.
    private const int LeafLife = 36;

    private readonly Tree m_tree;
    private readonly FruitKind m_kind;
    private readonly Dictionary<int, int> m_cells;

    private long m_nextDrop;

    internal Fruit(World world, Tree tree, FruitSave save) : base(world, ObjectNames.Fruit, tree.PositionOf(save.X, save.Y))
    {
        m_tree = tree;
        Save = save;
        m_kind = World.Settings.Fruits[save.Fruit];
        m_cells = m_kind.Cells.ToDictionary(cell => cell[0], cell => cell[1]);
        PlanDrop();
    }

    internal FruitSave Save { get; }

    internal bool IsLeaf => m_kind.Id is FruitKind.LeafLeft or FruitKind.LeafRight;

    internal bool HangsOn(int x, int y) => x == Save.X && y == Save.Y;

    /// <summary>Only what is painted counts, or will be. The free cells around it may belong to other fruits as well.</summary>
    internal bool Covers(int x, int y)
    {
        var column = x - Save.X + m_kind.AnchorX;
        var row = y - Save.Y + m_kind.AnchorY;
        return column is >= 0 and < FruitKind.Size && row is >= 0 and < FruitKind.Size &&
            m_cells.ContainsKey(column + row * FruitKind.Size);
    }

    public override void Receive(Player player, string name, MessageReader values)
    {
        switch (name)
        {
            case "OnInstantiated":
                Call(player, "Synchronize", WriteState);
                break;
            case "FillBrik":
                Fill(player, values.Int32(), values.Int32());
                break;
            default:
                World.LogUnknown(this, name);
                break;
        }
    }

    internal override void Tick()
    {
        if (!Save.IsFull || m_nextDrop == 0 || World.Now < m_nextDrop)
            return;
        PlanDrop();
        World.Items.Drop(m_kind.Item, m_tree.PositionOf(Save.X, Save.Y - m_kind.AnchorY / 2));
    }

    internal override void StartPhase()
    {
        var life = IsLeaf ? LeafLife : m_kind.Id == FruitKind.LeafStar ? Rituals.GoddessPhases : FruitLife;
        if (World.Save.PhasesSinceStart - Save.Birth < life)
            return;
        m_tree.Forget(this);
        Remove();
    }

    protected override void WriteData(MessageWriter writer) => writer.Int32(m_kind.Id);

    private void WriteState(MessageWriter writer)
    {
        writer.Flag(Save.IsFull);
        if (!Save.IsFull)
        {
            for (var x = 0; x < FruitKind.Size; x++)
            {
                for (var y = 0; y < FruitKind.Size; y++)
                {
                    var cell = x + y * FruitKind.Size;
                    writer.Byte((byte)(!m_cells.ContainsKey(cell) ? CellState.Painted : Save.Filled.Contains(cell) ? CellState.Filled : CellState.Empty));
                }
            }
        }
        writer.Position(m_tree.PositionOf(Save.X, Save.Y));
    }

    private void Fill(Player player, int x, int y)
    {
        const int price = 1;

        var cell = x + y * FruitKind.Size;
        if (Save.IsFull || x is < 0 or >= FruitKind.Size || !m_cells.TryGetValue(cell, out var type) || Save.Filled.Contains(cell))
            return;
        if (!player.TrySpendPixels(PixelType.ColourOf(type), price))
            return;
        Save.Filled.Add(cell);
        CallEveryone("OnBrikFilled", message => message.Int32(x).Int32(y));
        World.Quests.Progress(player, QuestType.DrawPixel);
        World.Quests.Progress(player, QuestType.DrawFruitPixel);

        if (Save.Filled.Count < m_cells.Count)
            return;
        Save.IsFull = true;
        PlanDrop();
        World.Log($"{player} finished a fruit: {m_kind.Name}");
        CallEveryone("SetBrikFull");
        World.Quests.Progress(player, QuestType.FillIdea, m_kind.Id);
    }

    private void PlanDrop()
    {
        if (m_kind is { Item: > 0, MaxInterval: > 0 })
            m_nextDrop = World.Now + (long)(World.Random.Between(m_kind.MinInterval, m_kind.MaxInterval) * 1000);
    }
}
