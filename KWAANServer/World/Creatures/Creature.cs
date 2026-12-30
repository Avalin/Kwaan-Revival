using System.Numerics;
using KwaanGame;
using KwaanNetwork;

namespace KwaanWorld;

/// <summary>Why a creature disappears. The numbers are the game's.</summary>
internal enum DeathReason
{
    Age = 0,
    Eaten = 1,
    WrongPlace = 3,
    Item = 4,
    Ritual = 5,
    Health = 6,
}

/// <summary>An animal. What it does comes from the game's settings, but how is mostly my own reading of them.</summary>
internal sealed class Creature : WorldObject
{
    internal const int PhasesPerHeart = 10;

    // The game shows how a creature dies, and then the object must go.
    private const int DeathAnimation = 4_000;
    private const int FadingAnimation = 8_000;

    private readonly Routine[] m_routines;

    private int m_extraLife;
    private int m_awakeAt;
    private long m_busyUntil;
    private bool m_isBoosted;

    internal Creature(World world, CreatureKind kind, CreatureSave save) : base(world, ObjectNames.Creature, save.Position)
    {
        Kind = kind;
        Save = save;
        Zone = World.Settings.Zones.Find(save.Zone) ?? world.Zones.Under(save.Position);
        m_routines = [.. kind.Behaviours.Where(IsUsedHere).Select(behaviour => new Routine(behaviour) { NextAt = FirstTime(behaviour) })];
    }

    internal CreatureKind Kind { get; }

    internal CreatureSave Save { get; }

    internal Zone Zone { get; }

    internal bool IsDying { get; private set; }

    internal bool IsAsleep => World.Save.PhasesSinceStart < m_awakeAt;

    internal bool IsAlive => IsInWorld && !IsDying;

    private bool IsBusy => World.Now < m_busyUntil;

    public override void Receive(Player player, string name, MessageReader values)
    {
        switch (name)
        {
            case "OnInstantiated":
                Introduce(player);
                break;
            case "OfferItem":
                TakeItem(player, values.Int32());
                break;
            default:
                World.LogUnknown(this, name);
                break;
        }
    }

    internal override void Tick()
    {
        if (IsDying)
            return;
        foreach (var routine in m_routines)
        {
            if (World.Now < routine.NextAt)
                continue;
            routine.NextAt = World.Now + (long)(Math.Max(1, routine.Behaviour.Interval) * 1000 * Slowness(routine.Behaviour));
            if (!IsAsleep && !IsBusy)
                Do(routine);
            if (!IsAlive)
                return;
        }
    }

    internal override void StartPhase()
    {
        if (IsDying)
            return;
        foreach (var routine in m_routines)
            routine.TimesThisPhase = 0;

        if (Kind.Life > 0 && World.Save.PhasesSinceStart - Save.Birth >= Kind.Life + m_extraLife)
        {
            Die(DeathReason.Age);
            return;
        }
        if (World.Random.Chance(World.Creatures.SicknessIn(Zone)))
            FallSick();
        GrowUp();
        if (IsAlive && !IsAsleep && Has(BehaviourKind.Sleep) && World.Random.Chance(Tiredness()))
            Sleep(1);
    }

    internal bool Has(BehaviourKind kind) => m_routines.Any(routine => routine.Behaviour.Kind == kind);

    internal Behaviour? Find(BehaviourKind kind) => m_routines.FirstOrDefault(routine => routine.Behaviour.Kind == kind)?.Behaviour;

    internal void Die(DeathReason reason)
    {
        if (!IsAlive)
            return;
        IsDying = true;
        CallEveryone("Kill", message => message.Int32((int)reason));
        World.After(TimeSpan.FromMilliseconds(reason == DeathReason.WrongPlace ? FadingAnimation : DeathAnimation), Remove);
    }

    /// <summary>Moves the birth forward, or backward to hurt it. Never beyond full health.</summary>
    internal void Heal(int phases)
    {
        phases = Math.Min(phases, World.Save.PhasesSinceStart - Save.Birth);
        if (phases == 0)
            return;
        Save.Birth += phases;
        CallEveryone("Heal", message => message.Int32(phases));
        if (Kind.Life > 0 && World.Save.PhasesSinceStart - Save.Birth >= Kind.Life + m_extraLife)
            Die(DeathReason.Health);
    }

    /// <summary>A Turtle nearby makes life longer.</summary>
    internal void SetExtraLife(int phases)
    {
        if (phases == m_extraLife)
            return;
        CallEveryone("ModifyHealthEffect", message => message.Int32(phases - m_extraLife).Int32(0));
        m_extraLife = phases;
    }

    internal void FallSick()
    {
        // There is a medicine for everyone but these. They cannot be offered anything.
        if (Save.IsSick || Kind.Life == 0)
            return;
        Save.IsSick = true;
        CallEveryone("Synchronize", message => message.Position(Position).Int32(Save.Birth).Flag(true));
    }

    /// <summary>Has a baby. Returns false if this kind cannot have any.</summary>
    internal bool TryHaveBaby()
    {
        if (World.Settings.Creatures.Find(Kind.Relative) is not { IsConfigured: true } baby)
            return false;
        CallEveryone("BabyBirth");
        World.Creatures.Spawn(baby, Zone, Position, Save.Summoner);
        return true;
    }

    protected override void WriteData(MessageWriter writer) => writer.Int32(Kind.Id).Int32(Zone.Id).Text(Save.Summoner);

    /// <summary>A player's game has just made its copy and wants to know the rest.</summary>
    private void Introduce(Player player)
    {
        Call(player, "Synchronize", message => message.Position(Position).Int32(Save.Birth).Flag(Save.IsSick));
        if (m_extraLife > 0)
            Call(player, "ModifyHealthEffect", message => message.Int32(m_extraLife).Int32(0));
        if (IsAsleep)
            Call(player, "RpcChangeState", message => message.Text(CreatureStates.Sleep));
    }

    private bool IsUsedHere(Behaviour behaviour) => (behaviour.Places & Zone.Kind) != 0;

    private long FirstTime(Behaviour behaviour) => World.Now + (long)(World.Random.NextSingle() * Math.Max(1, behaviour.Interval) * 1000);

    /// <summary>Guess: every level of dirt makes work take a quarter longer. A Sunday Special halves it.</summary>
    private float Slowness(Behaviour behaviour)
    {
        if (behaviour.Kind != BehaviourKind.Loot)
            return 1;
        return (1 + World.Zones.LevelOf(Zone) * 0.25f) * (m_isBoosted ? 0.5f : 1);
    }

    private void Do(Routine routine)
    {
        var behaviour = routine.Behaviour;
        switch (behaviour.Kind)
        {
            case BehaviourKind.Move:
                Walk(behaviour);
                break;
            case BehaviourKind.Emote:
                ShowState(CreatureStates.Emote);
                break;
            case BehaviourKind.WrongPlace:
                Die(DeathReason.WrongPlace);
                break;
            case BehaviourKind.Loot when !Save.IsSick:
                FindLoot(routine);
                break;
            case BehaviourKind.EatCreatures:
                Hunt(behaviour);
                break;
            case BehaviourKind.EatDirt:
                EatDirt(routine);
                break;
            case BehaviourKind.CollectStones:
                CollectStone();
                break;
            case BehaviourKind.BreakBlocks:
                World.Objects.OfType<Block>().FirstOrDefault(block => block.Zone == Zone)?.Hit();
                break;
        }
    }

    private void Walk(Behaviour behaviour)
    {
        // Guesses: how far it goes at once, and that it often stays where it is.
        const float farthest = 70;
        const float restlessness = 0.5f;

        if (!World.Random.Chance(restlessness))
            return;
        var random = World.Random;
        var (left, bottom, width, height) = (Zone.X, Zone.Centre.Y, Zone.Width, 0f);
        if (behaviour.Area != MoveArea.Ground && Zone.Upper is [var x, var y, > 0 and var w, > 0 and var h])
        {
            (left, bottom, width, height) = (x, y, w, h);
        }
        else if (Kind.Flies)
        {
            // Butterflies and the like stay near the ground.
            const float lowest = 15;
            (bottom, height) = (Zone.Centre.Y + lowest, 2 * lowest);
        }
        Position = new Vector3(
            Math.Clamp(Position.X + random.Between(-farthest, farthest), left, left + width),
            Math.Clamp(Position.Y + random.Between(-farthest, farthest), bottom, bottom + height), 0);
        CallEveryone("Move", message => message.Position(Position));
    }

    private void FindLoot(Routine routine)
    {
        var behaviour = routine.Behaviour;
        if (routine.TimesThisPhase >= behaviour.MaximumPerPhase || behaviour.Loot.Length == 0 || !World.Random.Chance(1 / Math.Max(1, behaviour.Chance)))
            return;
        routine.TimesThisPhase++;
        ShowState(behaviour.State);
        Work(behaviour.Delay, () =>
        {
            var loot = World.Random.Pick(behaviour.Loot, entry => entry.Weight);
            var place = Position + new Vector3(behaviour.OffsetX, behaviour.OffsetY, 0);
            if (loot.Pixel)
                World.Add(new Pixel(World, place, (PixelColour)loot.Id, 1));
            else
                World.Items.Drop(loot.Id, place);
        });
    }

    private void Hunt(Behaviour behaviour)
    {
        if (World.Creatures.In(Zone).FirstOrDefault(other => behaviour.Prey.Contains(other.Kind.Id)) is not { } prey)
            return;
        prey.Die(DeathReason.Eaten);
        ShowState(CreatureStates.Action);
        Save.Eaten++;
        if (Save.Eaten >= behaviour.Amount && World.Settings.Creatures.Find(behaviour.Creature) is { } next)
            World.Creatures.Replace(this, next);
    }

    private void EatDirt(Routine routine)
    {
        var behaviour = routine.Behaviour;
        if (World.Zones.LevelOf(Zone) == 0 || routine.TimesThisPhase >= behaviour.MaximumPerPhase)
            return;
        routine.TimesThisPhase++;
        ShowState(CreatureStates.Action);
        World.Zones.Add(Zone, -behaviour.Amount);
        Heal(-behaviour.HealthLoss);
    }

    private void CollectStone()
    {
        if (World.Objects.OfType<Rubble>().FirstOrDefault(rubble => rubble.Zone == Zone) is not { } stones)
            return;
        ShowState(CreatureStates.Dig);
        stones.Remove();
        World.Items.Drop(ItemKind.Stone, stones.Position);
    }

    private void GrowUp()
    {
        if (Find(BehaviourKind.Grow) is not { } growing || World.Save.PhasesSinceStart - Save.GrowthStart < growing.Phases)
            return;
        if (World.Settings.Creatures.Find(Kind.Relative) is not { } adult)
            return;
        CallEveryone("Growth");
        World.Creatures.Replace(this, adult);
    }

    private double Tiredness() => Kind.Sleep.Where(pair => (int)pair[0] == World.Calendar.Phase).Sum(pair => pair[1] / 100);

    private void Sleep(int phases)
    {
        m_awakeAt = World.Save.PhasesSinceStart + phases;
        ShowState(CreatureStates.Sleep);
    }

    private void WakeUp()
    {
        m_awakeAt = 0;
        ShowState(CreatureStates.Idle);
    }

    private void TakeItem(Player player, int slot)
    {
        var item = player.ItemAt(slot);
        if (item == 0)
            return;
        var isAccepted = IsAlive && !IsBusy && (TryTransform(item) || TryReact(player, item));
        player.Body.ShowGift(isAccepted);
        if (!isAccepted)
            return;
        player.RemoveItemAt(slot);
        World.Log($"{player} gave {World.Settings.Items[item].Name} to {Kind.Name}");
        World.Quests.ProgressGift(player, QuestType.GiveCritItem, Kind.Id, item);
    }

    private bool TryTransform(int item)
    {
        if (Find(BehaviourKind.TransformWithItem) is not { } behaviour || !behaviour.Items.Contains(item))
            return false;
        World.Creatures.Replace(this, World.Settings.Creatures[behaviour.Creature]);
        return true;
    }

    private bool TryReact(Player player, int item)
    {
        var behaviour = m_routines.Select(routine => routine.Behaviour).Concat(World.Settings.CommonBehaviours)
            .FirstOrDefault(behaviour => behaviour.Kind == BehaviourKind.React && IsUsedHere(behaviour) && behaviour.Items.Contains(item));
        if (behaviour == null || !TryReact(behaviour, item))
            return false;

        // An Electric Dart may survive, for example. Something else may be left behind.
        if (behaviour.Reaction != Reaction.TransformItemToItem && behaviour.ItemInReturn != 0 && World.Random.Chance(behaviour.ReturnChance))
            World.Items.Drop(behaviour.ItemInReturn, player.Body.Position);
        if (behaviour.ItemDropped != 0 && World.Random.Chance(behaviour.DropChance))
            World.Items.Drop(behaviour.ItemDropped, Position);
        return true;
    }

    private bool TryReact(Behaviour behaviour, int item)
    {
        switch (behaviour.Reaction)
        {
            case Reaction.Heal1:
                return TryHeal(PhasesPerHeart);
            case Reaction.Heal2:
                return TryHeal(2 * PhasesPerHeart);
            case Reaction.HealMin1:
                Heal(-PhasesPerHeart);
                return true;
            case Reaction.Kill:
                Die(DeathReason.Item);
                return true;
            case Reaction.CureDisease when Save.IsSick:
                Save.IsSick = false;
                CallEveryone("Cure");
                return true;
            case Reaction.Awake when IsAsleep:
                WakeUp();
                return true;
            case Reaction.Sleep when !IsAsleep && Has(BehaviourKind.Sleep):
                // Guess: an hour, like a natural night.
                Sleep(6);
                return true;
            case Reaction.Boost when !m_isBoosted && Has(BehaviourKind.Loot):
                m_isBoosted = true;
                return true;
            case Reaction.Reproduce when World.Creatures.In(Zone).Count(other => other.Kind == Kind) >= 2:
                return TryHaveBaby();
            case Reaction.Regress when !IsAsleep:
                return TryGetYounger();
            case Reaction.PlantFlower when !IsAsleep && World.Flowers.HasRoomIn(Zone):
                ShowState(CreatureStates.Action);
                Work(behaviour.Delay, () => World.Flowers.Plant(Zone, Position));
                return true;
            case Reaction.TransformItemToItem when !IsAsleep:
                ShowState(CreatureStates.WorkOn(item));
                Work(behaviour.Delay, () => World.Items.Drop(behaviour.ItemInReturn, Position));
                return true;
            default:
                return false;
        }
    }

    private bool TryHeal(int phases)
    {
        if (World.Save.PhasesSinceStart == Save.Birth)
            return false;
        Heal(phases);
        return true;
    }

    /// <summary>An adult becomes a baby. A baby only starts to grow again.</summary>
    private bool TryGetYounger()
    {
        if (Has(BehaviourKind.Grow))
        {
            Save.GrowthStart = World.Save.PhasesSinceStart;
            return TryHeal(PhasesPerHeart);
        }
        if (World.Settings.Creatures.Find(Kind.Relative) is not { IsConfigured: true } baby)
            return false;
        World.Creatures.Replace(this, baby);
        return true;
    }

    private void ShowState(string state)
    {
        // The game ignores a state that this kind does not have.
        if (state.Length > 0)
            CallEveryone("RpcChangeState", message => message.Text(state));
    }

    /// <summary>Does something that takes a while. Until then, it does nothing else.</summary>
    private void Work(float seconds, Action finish)
    {
        var duration = TimeSpan.FromSeconds(m_isBoosted ? seconds / 2 : seconds);
        m_busyUntil = World.Now + (long)duration.TotalMilliseconds;
        World.After(duration, () =>
        {
            if (IsAlive)
                finish();
        });
    }

    private sealed class Routine(Behaviour behaviour)
    {
        internal Behaviour Behaviour => behaviour;

        internal long NextAt { get; set; }

        internal int TimesThisPhase { get; set; }
    }
}

/// <summary>Names of animations. They come from the game's files, but which one belongs to what is partly a guess.</summary>
internal static class CreatureStates
{
    internal const string Sleep = "Sleep";
    internal const string Idle = "Idle";
    internal const string Emote = "Emote1";
    internal const string Action = "Action";
    internal const string Dig = "Dig";

    internal static string WorkOn(int item) => item switch
    {
        12 => "TransformCandyToCottonCandy",
        26 => "TransformLeafToRope",
        27 => "TransformTwigToPLank",
        39 => "TransformSilkToCloth",
        _ => Action,
    };
}
