namespace KwaanWorld;

/// <summary>What the owner of the server can decide. The values here are what you get without deciding anything.</summary>
public sealed record WorldOptions
{
    /// <summary>Shown in the game's server list.</summary>
    public string Name { get; init; } = "Kwaan";

    /// <summary>Shown in the server list, too. Empty for what players wrote on the village board.</summary>
    public string Text { get; init; } = string.Empty;

    public int MaxPlayers { get; init; } = 20;

    /// <summary>Whether a new world begins after a day on which Kwaan looked dead and nobody saved him.</summary>
    public bool StartsOverWhenDead { get; init; }

    /// <summary>How many days without the first ritual step make Kwaan sadder. 0 for never.</summary>
    public int DaysUntilSadder { get; init; } = 1;

    /// <summary>Whether Kwaan also misses the days on which the server was off.</summary>
    public bool CountsDaysOff { get; init; } = true;

    /// <summary>In percent of the usual speed. 0 for never.</summary>
    public int RotSpeed { get; init; } = 100;

    /// <summary>Whether enough dancers can be hired for one player to do the third ritual step.</summary>
    public bool CanDanceAlone { get; init; }

    /// <summary>Whether a new world's tree has the branches that players had painted by the day after the launch.</summary>
    public bool HasLaunchDayBranches { get; init; } = true;

    /// <summary>Guess: from this height on, Indie tells in "The Eclipse" that everything is stashed at the bottom of the pit.</summary>
    public int GravityRoomHeight { get; init; } = 25;
}
