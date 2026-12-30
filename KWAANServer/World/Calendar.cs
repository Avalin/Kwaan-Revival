namespace KwaanWorld;

/// <summary>Phases of ten minutes each, six of them per hour, and days that change at midnight.</summary>
internal sealed class Calendar(World world)
{
    /// <summary>Daana, when it is dark.</summary>
    internal const int Night = 1;

    private const int MinutesPerPhase = 10;

    /// <summary>1 to 6.</summary>
    internal int Phase { get; private set; }

    private int CurrentPhase => world.LocalTime.Minute / MinutesPerPhase + 1;

    private DateOnly Today => DateOnly.FromDateTime(world.LocalTime);

    /// <summary>
    /// Catches up with the calendar after the server was off. Only Kwaan notices how long that was. The rest of the world stood still.
    /// </summary>
    internal void Start()
    {
        Phase = CurrentPhase;
        if (world.Save.Day != Today)
            StartDay();
        world.StartPhase();
    }

    internal void Tick()
    {
        if (Phase != CurrentPhase)
            StartNextPhase();
    }

    private void StartNextPhase()
    {
        var newDay = world.Save.Day != Today;
        world.GameManager.TellPhaseEnds(Phase, newDay);
        Phase = CurrentPhase;
        world.Save.PhasesSinceStart++;
        world.Log($"Phase {Phase} starts" + (newDay ? ", and a new day" : string.Empty));
        if (newDay)
        {
            StartDay();
            world.GameManager.SendStateToEveryone();
        }
        world.GameManager.TellPhaseStarts(Phase, newDay);
        world.StartPhase();
    }

    private void StartDay()
    {
        // A new world has no day yet. The clock of the computer can also be set back.
        var isNew = world.Save.Day == default;
        var daysPassed = isNew ? 0 : Math.Max(0, Today.DayNumber - world.Save.Day.DayNumber);
        world.Save.Day = Today;
        world.StartDay(daysPassed);
    }
}
