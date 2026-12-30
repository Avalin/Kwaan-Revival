using System.Numerics;
using KwaanGame;

namespace KwaanWorld;

/// <summary>Everything about the world that lasts while the server is off. It starts as a new world.</summary>
internal sealed class WorldSave
{
    internal const int MaximumHealth = 4;
    internal const int MaximumHeight = 50;

    /// <summary>The day that the world is in, in its own time zone.</summary>
    public DateOnly Day { get; set; }

    /// <summary>Counts only while the server runs. Ages are measured with it.</summary>
    public int PhasesSinceStart { get; set; }

    /// <summary>The current Taaz, the game's festivals.</summary>
    public int Taaz { get; set; } = 1;

    /// <summary>Guess: a new world has enough to begin with.</summary>
    public int Maana { get; set; } = 50;

    /// <summary>How many of the Taaz's collectables were found today.</summary>
    public int Collectable { get; set; }

    /// <summary>Which of the Taaz's places are empty already.</summary>
    public HashSet<int> TakenCollectables { get; init; } = [];

    /// <summary>Kwaan's mood, from 0 to 4.</summary>
    public int Health { get; set; } = 3;

    /// <summary>Days without the first ritual step that have not made Kwaan sadder yet.</summary>
    public int MissedDays { get; set; }

    public int Height { get; set; }

    /// <summary>How many steps of today's ritual are done.</summary>
    public int RitualStep { get; set; }

    public List<List<RitualDemand>> RitualDemands { get; init; } = [];

    /// <summary>The village's storages, by number.</summary>
    public Dictionary<int, List<int>> Storages { get; init; } = new() { [1] = [], [2] = [], [3] = [] };

    public List<BuildProgress> Constructions { get; init; } = [];

    public string[] Board { get; init; } = [string.Empty, string.Empty, string.Empty];

    /// <summary>Dirt in each zone, by the zone's id.</summary>
    public Dictionary<int, int> Dirt { get; init; } = [];

    public List<ItemSave> Items { get; init; } = [];

    public List<CreatureSave> Creatures { get; init; } = [];

    public DrawingSave? Tree { get; set; }

    public List<FruitSave> Fruits { get; init; } = [];

    public List<FlowerSave> Flowers { get; init; } = [];

    public List<PaintingSave> Paintings { get; init; } = [];
}

/// <summary>A kind of creature (or the Taaz's collectable) that a ritual step needs.</summary>
internal sealed record RitualDemand(int Id, int Amount, bool IsCollectable);

/// <param name="Birth">The number of phases since the start when it appeared.</param>
internal sealed record ItemSave(int Item, Vector3 Position, int Birth);

internal sealed class CreatureSave
{
    public required int Kind { get; init; }

    public int Zone { get; init; }

    public string Summoner { get; init; } = string.Empty;

    public Vector3 Position { get; set; }

    /// <summary>Healing moves this forward, so it is not always the real one.</summary>
    public int Birth { get; set; }

    /// <summary>When it began to grow up. Healing does not change this.</summary>
    public int GrowthStart { get; set; }

    public bool IsSick { get; set; }

    /// <summary>What it has eaten and not used yet.</summary>
    public int Eaten { get; set; }
}

/// <summary>A drawing and the gifts hidden in it.</summary>
internal sealed class DrawingSave
{
    /// <summary>One byte per cell, column by column, compressed.</summary>
    public required byte[] Cells { get; init; }

    public List<HiddenGift> Gifts { get; init; } = [];
}

/// <param name="Shield">How often the cell must still be painted before the gift comes out.</param>
internal sealed record HiddenGift(int X, int Y, int Gift, int Shield);

internal sealed class FruitSave
{
    public required int Fruit { get; init; }

    /// <summary>The cell of the tree that it hangs on.</summary>
    public required int X { get; init; }

    public required int Y { get; init; }

    public int Birth { get; init; }

    /// <summary>Cells that are painted already.</summary>
    public HashSet<int> Filled { get; init; } = [];

    public bool IsFull { get; set; }
}

internal sealed class FlowerSave
{
    public required int Shape { get; init; }

    public required int Zone { get; init; }

    public required Vector3 Position { get; init; }

    public string Creator { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public int Birth { get; init; }

    /// <summary>In phases.</summary>
    public int Life { get; set; }

    public bool HasBloomed { get; set; }

    public DrawingSave? Drawing { get; set; }
}

internal sealed class PaintingSave
{
    public required int Shape { get; init; }

    public DrawingSave? Drawing { get; set; }
}
