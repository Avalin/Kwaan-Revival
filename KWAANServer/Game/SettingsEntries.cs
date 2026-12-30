using System.Numerics;

namespace KwaanGame;

/// <summary>Where grass, water or a cave floor lets creatures live. Numbers are the game's bits.</summary>
[Flags]
public enum ZoneKind
{
    Ground = 1,
    Underground = 2,
    Underwater = 4,
    Tree = 8,
}

public enum BlockKind
{
    None,
    BreakableLeft,
    BreakableRight,
}

/// <param name="Upper">x, y, width and height of the air or water above the floor.</param>
public sealed record Zone(int Id, ZoneKind Kind, float X, float Y, float Width, float Height, float[] Upper, BlockKind Block) : IHasId
{
    public Vector2 Centre => new(X + Width / 2, Y + Height / 2);
}

/// <param name="Life">In phases. 0 means that it never rots.</param>
/// <param name="Creature">The creature that this item attracts, or 0.</param>
public sealed record ItemKind(int Id, string Name, string Kind, int Life, int Price, int Creature, int CreatureCount, float CreatureDelay) : IHasId
{
    public const int Candy = 12;
    public const int Seed = 24;
    public const int Stone = 10;
    public const int Leaf = 26;
    public const int Twig = 27;
    public const int EmptyBottle = 36;
    public const int BottleOfWind = 52;
    public const int BottleOfWater = 54;
    public const int Snow = 94;
    public const int BalloonTicket = 98;
    public const int BadSmoothie = 49;
}

/// <summary>A fruit or leaf that can grow on the tree. Cells count from the lower left, row by row.</summary>
/// <param name="Area">Cells that must be free on the tree.</param>
/// <param name="Cells">Pairs of cell and pixel type: what must be painted.</param>
/// <param name="MinInterval">Seconds between two falling items.</param>
public sealed record FruitKind(
    int Id, string Name, int Cost, int Item, int MinInterval, int MaxInterval, int AnchorX, int AnchorY, int[] Area, int[][] Cells) : IHasId
{
    public const int Size = 32;
    public const int LeafLeft = 7;
    public const int LeafRight = 8;
    public const int LeafStar = 9;
}

public enum BehaviourKind
{
    Move,
    Loot,
    React,
    Sleep,
    Grow,
    WrongPlace,
    Emote,
    EatCreatures,
    EatDirt,
    CollectStones,
    BreakBlocks,
    AddHealth,
    Reproduction,
    TransformWithItem,
}

public enum MoveArea
{
    Ground,
    Water,
    Air,
}

public enum Reaction
{
    Heal1,
    Heal2,
    HealMin1,
    Kill,
    Awake,
    Boost,
    CureDisease,
    PlantFlower,
    Regress,
    Reproduce,
    Sleep,
    TransformItemToItem,
}

public sealed record LootEntry(int Id, int Weight, bool Pixel);

/// <summary>Something a creature does. Which values matter depends on the kind.</summary>
public sealed record Behaviour
{
    public required BehaviourKind Kind { get; init; }

    /// <summary>The kinds of zone in which the creature does this.</summary>
    public required ZoneKind Places { get; init; }

    /// <summary>In seconds.</summary>
    public float Interval { get; init; }

    public MoveArea Area { get; init; }

    public string State { get; init; } = string.Empty;

    /// <summary>One time in this many.</summary>
    public float Chance { get; init; }

    public int MaximumPerPhase { get; init; }
    public float Delay { get; init; }
    public float OffsetX { get; init; }
    public float OffsetY { get; init; }
    public LootEntry[] Loot { get; init; } = [];
    public Reaction Reaction { get; init; }
    public int[] Items { get; init; } = [];
    public int ItemInReturn { get; init; }
    public float ReturnChance { get; init; }
    public int ItemDropped { get; init; }
    public float DropChance { get; init; }
    public int Creature { get; init; }
    public int Amount { get; init; }
    public int Phases { get; init; }
    public int[] Prey { get; init; } = [];
    public float Range { get; init; }
    public int HealthLoss { get; init; }
}

/// <param name="Life">In phases. The game shows ten phases as one heart.</param>
/// <param name="Sleep">Pairs of phase and percentage.</param>
/// <param name="Relative">The adult's baby, or the baby's adult.</param>
public sealed record CreatureKind(
    int Id, string Name, bool OnTree, bool Flies, bool CanBeSummoned, bool IsConfigured, int Life, int[] Recipe, int[] Prey, Behaviour[] Behaviours,
    bool IsUnique, float[][] Sleep, float BirthPercent, int Relative, int RitualHeight, int RitualMinimum, int RitualMaximum) : IHasId
{
    public const int Triffid = 83;
}

public sealed record Skill(int Id, int Creature, int Parent, int Price) : IHasId;

/// <param name="Levels">For each level: pairs of item and amount.</param>
public sealed record Addon(int Id, string Name, int[][][] Levels) : IHasId
{
    public const int Storage = 0;
}

public sealed record Hat(int Id, int Level, int Price) : IHasId;

public sealed record Gift(int Id, string Name, float Weight, string Kind, int Value, string Place) : IHasId;

public sealed record NpcKind(int Id, string Name, string? Interaction) : IHasId;

public sealed record Goods(int Item, int Price, int Weight);

public sealed record Recipe(int[] Items, int Result);

/// <summary>What a character does when it is used. Which values matter depends on the kind.</summary>
public sealed record Interaction
{
    public required string Kind { get; init; }
    public int Count { get; init; }
    public Goods[] Goods { get; init; } = [];
    public int[] Wanted { get; init; } = [];
    public int[] Given { get; init; } = [];
    public Recipe[] Recipes { get; init; } = [];
    public int BadItem { get; init; }
    public int SellPrice { get; init; }
    public int BuyPrice { get; init; }
    public int[] Quests { get; init; } = [];
    public int[] Paths { get; init; } = [];
}

/// <summary>What a character does during a certain part of a story, instead of the usual.</summary>
/// <param name="All">Whether all quests must match, or just one of them.</param>
public sealed record Scenario(int Npc, int Mystery, bool All, int[] Quests, string? Interaction)
{
    public bool Matches(int quest) => All ? Quests.All(id => id == quest) : Quests.Contains(quest);
}

/// <param name="Npcs">The interaction of each character during this Taaz.</param>
public sealed record Taaz(int Id, string Name, int MinHeight, int Mystery, Dictionary<int, string> Npcs) : IHasId;

public sealed record Mystery(int Id, string Name, int[] Quests, Vector3? Spawn) : IHasId;

/// <summary>The numbers are the game's.</summary>
public enum QuestType
{
    CollectMaana = 1,
    CollectPixel,
    CollectTreasure,
    CritSummon,
    CritFindTree,
    RitualDance,
    DrawPixel,
    DrawBranchPixel,
    DrawFruitPixel,
    DirtClean,
    ZazenMax,
    SpeakNpc,
    Exploration,
    CreateIdea,
    FillIdea,
    GiveCritItem,
    UseItemInUpgrade,
    CollectPaash,
    CollectCollectable,
    CollectCustom,
    GiveNpcItem,
}

public sealed record Reward(string Kind, int Value, int Weight);

public sealed record QuestKind(
    int Id, int Minutes, QuestType Kind, int Quantity, int[] Parameters, Reward[] Rewards, int MinLevel, int MaxLevel, int[] TakesItems) : IHasId
{
    /// <summary>What the quest is about, for example which creature. The game makes the same choice from the same seed.</summary>
    public int ParameterFor(int seed) => Parameters.Length == 0 ? 0 : Parameters[new GameRandom(seed).Range(0, Parameters.Length)];

    public Reward? RewardFor(int seed)
    {
        if (Rewards.Length == 0)
            return null;
        var number = new GameRandom(seed).Range(1, Rewards.Sum(reward => reward.Weight) + 1);
        foreach (var reward in Rewards)
        {
            number -= reward.Weight;
            if (number <= 0)
                return reward;
        }
        return null;
    }
}

/// <param name="Cutscene">A short scene that the game plays with the character.</param>
/// <param name="Item">The item that opens the door, or 0.</param>
public sealed record Door(int Id, string Name, Vector3 Position, Cutscene Cutscene, int Item, bool TakesItem, int Level) : IHasId;

/// <summary>The numbers are the game's.</summary>
public enum Cutscene : byte
{
    None = 0,
    Born = 1,
    Sleep = 2,
    Wakeup = 3,
}

public sealed record Place(int Id, Vector3 Position) : IHasId;

public sealed record MovingObjectKind(int Id, Vector3 Start, Vector3 End, float Speed, float Wait) : IHasId;

/// <param name="Costs">Three pairs of item and amount.</param>
/// <param name="Door">The door that only opens once this is built, or 0.</param>
/// <param name="Taaz">The only Taaz during which this exists, or 0.</param>
public sealed record ConstructionKind(int Id, string Name, Vector3 Position, int[][] Costs, int Door, bool ResetsDaily, int Taaz) : IHasId;

/// <param name="Item">What a player must give to set it off, or 0.</param>
/// <param name="Activators">It goes off once all of these have.</param>
public sealed record TriggerKind(
    int Id, string Name, Vector3 Position, float UntriggerAfter, int Item, int[] Activators, bool EndsWithActivators, int Taaz) : IHasId;

public sealed record SpawnPoint(Vector3 Position, bool Big);

/// <param name="Timer">Phases until the item grows back.</param>
public sealed record ItemPlace(Vector3 Position, int Item, float Timer);

/// <param name="Construction">Only reachable once this is built, or 0.</param>
public sealed record CollectablePlace(Vector3 Position, int Construction);
