using System.Numerics;
using KwaanGame;

namespace KwaanWorld;

/// <summary>All creatures of the world.</summary>
internal sealed class Herd(World world)
{
    // The story of this Taaz is that every animal falls ill.
    private const int Plague = 4;

    internal void Start()
    {
        foreach (var save in world.Save.Creatures.ToArray())
        {
            if (World.Settings.Creatures.Find(save.Kind) is { } kind)
                world.Add(new Creature(world, kind, save));
        }
        UpdateTurtles();
    }

    internal void Save(WorldSave save)
    {
        save.Creatures.Clear();
        foreach (var creature in All)
        {
            creature.Save.Position = creature.Position;
            save.Creatures.Add(creature.Save);
        }
    }

    internal IEnumerable<Creature> In(Zone zone) => All.Where(creature => creature.Zone == zone);

    internal int Count(int kind) => All.Count(creature => creature.Kind.Id == kind);

    /// <summary>
    /// Guess: how likely a creature falls ill in a phase. Recordings show that it happens often during the Plague, and dirt should matter.
    /// </summary>
    internal double SicknessIn(Zone zone) => world.Save.Taaz == Plague ? 0.5 : 0.02 + 0.03 * world.Zones.LevelOf(zone);

    /// <summary>Runs once per phase, after every creature had its own turn.</summary>
    internal void StartPhase()
    {
        // Two adults of a kind on the same ground have a small chance of a baby. A Stork makes it bigger.
        foreach (var group in All.GroupBy(creature => (creature.Zone, creature.Kind)).ToArray())
        {
            var (zone, kind) = group.Key;
            var chance = kind.BirthPercent / 100 * (In(zone).Max(creature => creature.Find(BehaviourKind.Reproduction)?.Amount) ?? 1);
            var parents = group.Where(creature => !creature.IsAsleep && !creature.Has(BehaviourKind.Grow)).ToArray();
            if (parents.Length >= 2 && world.Random.Chance(chance))
                parents[0].TryHaveBaby();
        }
        Hunt();
        UpdateTurtles();
    }

    internal Creature Spawn(CreatureKind kind, Zone zone, Vector3 position, string summoner)
    {
        // The wiki says that a second Turtle kills the first.
        if (kind.IsUnique)
        {
            foreach (var other in All.Where(creature => creature.Kind == kind).ToArray())
                other.Die(DeathReason.Age);
        }
        var now = world.Save.PhasesSinceStart;
        var creature = world.Add(new Creature(world, kind, new CreatureSave
        {
            Kind = kind.Id,
            Zone = zone.Id,
            Summoner = summoner,
            Position = position,
            Birth = now,
            GrowthStart = now,
        }));
        UpdateTurtles();
        if (kind.CanBeSummoned && world.Random.Chance(SicknessIn(zone)))
            creature.FallSick();
        return creature;
    }

    /// <summary>One creature becomes another, for example a baby an adult.</summary>
    internal void Replace(Creature old, CreatureKind kind)
    {
        old.Remove();
        world.Log($"{old.Kind.Name} became {kind.Name}");
        Spawn(kind, old.Zone, old.Position, old.Save.Summoner);
    }

    /// <summary>Someone wants to summon a creature where they stand.</summary>
    internal void Summon(Player player, int id)
    {
        if (World.Settings.Creatures.Find(id) is not { CanBeSummoned: true } kind
            || !player.Character.Skills.Any(skill => World.Settings.Skills.Find(skill)?.Creature == id)
            || world.Zones.At(player.Body.Position) is not { } zone
            || world.Maana.Amount < World.Settings.SummonPrice
            || !player.TryTakeItems(kind.Recipe))
            return;
        world.Maana.TrySpend(World.Settings.SummonPrice);
        world.Log($"{player} summoned {kind.Name}");
        Spawn(kind, zone, player.Body.Position with { Y = zone.Centre.Y, Z = 0 }, player.Character.Name);
        world.Quests.Progress(player, QuestType.CritSummon, id);
    }

    /// <summary>A creature that was hidden in a drawing comes out.</summary>
    internal void SetFree(Player player, CreatureKind kind, Zone zone, Vector3 position)
    {
        world.Log($"{player} set free {kind.Name}");
        Spawn(kind, zone, position, player.Character.Name);
        world.Quests.Progress(player, QuestType.CritFindTree, kind.Id);
    }

    /// <summary>The wiki says that a ritual takes every creature of the kinds that it asks for.</summary>
    internal void Offer(int kind)
    {
        foreach (var creature in All.Where(creature => creature.Kind.Id == kind).ToArray())
            creature.Die(DeathReason.Ritual);
    }

    /// <summary>The tree and everyone on it are lifted up.</summary>
    internal void LiftTree(float distance)
    {
        // The game keeps these on the drawing, so its copies move by themselves.
        foreach (var creature in All.Where(creature => creature.Kind.OnTree))
            creature.Position += new Vector3(0, distance, 0);
    }

    private IEnumerable<Creature> All => world.Objects.OfType<Creature>().Where(creature => creature.IsAlive);

    /// <summary>Guess: a hunter without a behaviour of its own for that catches one animal per phase. This is a Triffid, or a Tofu after it.</summary>
    private void Hunt()
    {
        const int anything = -1;

        foreach (var hunter in All.Where(creature => creature.Kind.Prey.Length > 0 && !creature.IsAsleep).ToArray())
        {
            var prey = In(hunter.Zone).FirstOrDefault(other => other.Kind != hunter.Kind && other.Kind.Life > 0
                && (hunter.Kind.Prey.Contains(other.Kind.Id) || hunter.Kind.Prey.Contains(anything) && other.Kind.Prey.Length == 0));
            if (hunter.IsAlive)
                prey?.Die(DeathReason.Eaten);
        }
    }

    private void UpdateTurtles()
    {
        foreach (var group in All.GroupBy(creature => creature.Zone).ToArray())
        {
            var extra = group.Max(creature => creature.Find(BehaviourKind.AddHealth)?.Amount) ?? 0;
            foreach (var creature in group.Where(creature => !creature.Has(BehaviourKind.AddHealth) && creature.Kind.Life > 0))
                creature.SetExtraLife(extra);
        }
    }
}
