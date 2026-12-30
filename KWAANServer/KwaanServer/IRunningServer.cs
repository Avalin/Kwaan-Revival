using KwaanList;

namespace KwaanServer;

/// <summary>What the program runs. The settings decide what that is.</summary>
internal interface IRunningServer : IDisposable
{
    /// <summary>The worlds of other people, or null if this server does not have a list for them.</summary>
    WorldList? List { get; }

    /// <summary>Who is in which world.</summary>
    IEnumerable<(string World, string[] Players)> Players { get; }

    /// <summary>Tells the owner in the window what to do now.</summary>
    void Introduce();

    void Tick();

    /// <summary>Lets a Dwaal in from now on, or keeps it out.</summary>
    /// <returns>Whether we know a Dwaal with this name.</returns>
    bool SetAllowed(string name, bool isAllowed);
}
