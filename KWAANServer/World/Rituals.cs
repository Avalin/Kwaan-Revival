using System.Numerics;
using KwaanGame;
using KwaanNetwork;

namespace KwaanWorld;

/// <summary>
/// The four steps of a day's ritual. Each needs living creatures and enough dancers, and does something good for Kwaan.
/// </summary>
internal sealed class Rituals(World world)
{
    internal const ushort Number = 3;

    /// <summary>The wiki says how long Kwaan drops Tears after the last step.</summary>
    internal const int GoddessPhases = 6;

    private const int MostHired = 6;

    // Guess: how long everyone must dance.
    private const int DanceTime = 10_000;

    // Guess: how many of the leaves that drop Tears grow.
    private const int Stars = 6;

    // The game knows these numbers, too.
    private static readonly int[] s_dancersNeeded = [4, 6, 8, 4];

    /// <summary>The middle of Wizaa's hut.</summary>
    private static readonly Vector3 s_hut = new(3587, 1554, 0);

    private int m_hired;
    private (int Dancers, int Hired, bool IsReady) m_state;
    private long m_danceStart;

    private int Step => world.Save.RitualStep;

    private bool IsOver => Step >= s_dancersNeeded.Length;

    private IEnumerable<Player> Dancers => world.Players.Where(player => player.Body.DancesAt(s_hut));

    internal void Greet(Player player) => world.Call(player, Number, "SynchronizeState", WriteState);

    /// <summary>
    /// From the wiki: at least one dancer must be a player, and for the third step two. This follows from how many can be hired.
    /// </summary>
    internal bool TryHire(int price)
    {
        var most = IsOver ? 0 : s_dancersNeeded[Step] - 1;
        if (!world.Options.CanDanceAlone)
            most = Math.Min(most, MostHired);
        if (m_hired >= most || !world.Maana.TrySpend(price))
            return false;
        m_hired++;
        return true;
    }

    internal void Tick()
    {
        var players = Dancers.Count();
        var isReady = !IsOver && world.Save.RitualDemands[Step].All(IsFulfilled);
        var state = (players + m_hired, m_hired, isReady);
        if (state != m_state)
        {
            m_state = state;
            world.CallEveryone(Number, "SynchronizeState", WriteState);
        }

        if (!isReady || players + m_hired < s_dancersNeeded[Step])
            m_danceStart = world.Now;
        else if (world.Now - m_danceStart >= DanceTime)
            Finish();
    }

    /// <summary>
    /// Runs at midnight. What was reached is gone, and Kwaan wants something new.
    /// Every day without the first step makes him sadder, even if nobody was here: the original ran day and night.
    /// At 0 he looks dead. As in the original's last years, the world goes on and he can be saved, unless the owner of the server
    /// wants a new one when a whole day passes like that.
    /// </summary>
    /// <param name="daysPassed">More than one if the server was off, and 0 in a new world.</param>
    internal void StartDay(int daysPassed)
    {
        if (!world.Options.CountsDaysOff)
            daysPassed = Math.Min(daysPassed, 1);
        if (Step > 0)
        {
            world.Save.MissedDays = 0;
            daysPassed--;
        }
        if (daysPassed > 0)
            Neglect(daysPassed);
        world.Save.RitualStep = 0;
        world.Save.RitualDemands.Clear();
        world.Save.RitualDemands.AddRange(World.Settings.RitualSlots.Select(CreateDemands));
        m_hired = 0;
    }

    private void Neglect(int days)
    {
        var (save, daysUntilSadder) = (world.Save, world.Options.DaysUntilSadder);
        if (daysUntilSadder == 0)
            return;
        world.HasEnded = save.Health == 0 && world.Options.StartsOverWhenDead;
        var (sadder, rest) = Math.DivRem(save.MissedDays + days, daysUntilSadder);
        save.MissedDays = rest;
        save.Health = Math.Max(0, save.Health - sadder);
    }

    private void WriteState(MessageWriter writer) => writer.Int32(m_state.Dancers).Int32(m_state.Hired).Flag(m_state.IsReady);

    private bool IsFulfilled(RitualDemand demand) =>
        (demand.IsCollectable ? world.Save.Collectable : world.Creatures.Count(demand.Id)) >= demand.Amount;

    private void Finish()
    {
        const int step1 = 0;
        const int step2 = 1;
        const int step3 = 2;
        const int step4 = 3;

        foreach (var demand in world.Save.RitualDemands[Step].Where(demand => !demand.IsCollectable))
            world.Creatures.Offer(demand.Id);
        var dancers = Dancers.ToArray();
        switch (Step)
        {
            case step1:
                // A player wrote on the forum that this takes the skull off Kwaan's face at once.
                world.Save.Health = Math.Max(world.Save.Health, 1);
                break;
            case step2:
                world.Save.Health = Math.Min(world.Save.Health + 1, WorldSave.MaximumHealth);
                break;
            case step3:
                world.Tree.Grow();
                break;
            case step4:
                world.Tree.GrowStars(Stars);
                break;
        }
        world.Save.RitualStep++;
        m_hired = 0;
        m_danceStart = world.Now;
        world.Log($"Step {Step} of the ritual is done. Dancers: {string.Join(", ", dancers.Select(player => player.ToString()))}");

        // The game shows the step that is in the state.
        world.GameManager.SendStateToEveryone();
        world.CallEveryone(Number, "ChangeRitual", message => message.Flag(true));
        foreach (var player in dancers)
            world.Quests.Progress(player, QuestType.RitualDance);
    }

    /// <summary>
    /// Guess. The game's settings say from which height on a creature can be asked for, and the least and most of it.
    /// Somewhere between those two, and more the taller Kwaan is, fits the one ritual that a recording shows in full.
    /// </summary>
    private List<RitualDemand> CreateDemands(int count, int step)
    {
        const int collectableStep = 2;
        const int fewestCollectables = 10;
        const int mostCollectables = 30;

        var demands = new List<RitualDemand>();
        if (step == collectableStep)
        {
            demands.Add(new RitualDemand(world.Save.Taaz, AmountBetween(fewestCollectables, mostCollectables), IsCollectable: true));
            count--;
        }
        var choices = World.Settings.Creatures.All.Where(creature =>
            creature.IsConfigured && creature.RitualMinimum > 0 && creature.RitualHeight <= world.Save.Height);
        demands.AddRange(world.Random.PickSeveral(choices, count)
            .Select(creature => new RitualDemand(creature.Id, AmountBetween(creature.RitualMinimum, creature.RitualMaximum), IsCollectable: false)));
        return demands;
    }

    private int AmountBetween(int least, int most)
    {
        var growth = (float)world.Save.Height / WorldSave.MaximumHeight;
        return world.Random.Next(least, least + (int)Math.Round((most - least) * growth) + 1);
    }
}
