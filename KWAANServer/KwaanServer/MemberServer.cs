using System.Security.Cryptography;
using KwaanGame;
using KwaanList;
using KwaanNetwork;
using KwaanWorld;

namespace KwaanServer;

/// <summary>A server whose world is in the list of another server. Players and their Dwaals come from there.</summary>
internal sealed class MemberServer : IRunningServer
{
    private static readonly TimeSpan s_goodbyeTime = TimeSpan.FromSeconds(3);

    private readonly ServerConfig m_config;
    private readonly Action<string, string> m_print;
    private readonly string m_gameFile;
    private readonly PlayerList m_players;
    private readonly ECDsa m_key;
    private readonly ListLink m_link;
    private readonly BorrowedCharacters m_characters;
    private readonly Transport m_transport;

    /// <param name="directory">For everything that this server keeps.</param>
    /// <param name="print">Shows the owner who says what.</param>
    internal MemberServer(ServerConfig config, string directory, Action<string, string> print)
    {
        m_config = config;
        m_print = print;
        var (address, port) = config.ListAddress;
        m_gameFile = GameFiles.Write(directory, address, port, new Reachability(address).Reach);

        var door = PrinterFor("door");
        m_players = new PlayerList(directory, door);
        var folder = new SaveFolder(Path.Combine(directory, "Save"));
        m_key = WorldKeys.Load(folder, $"{address}:{port}");
        m_link = new ListLink(address, port, config.World.Name, m_key, config.TakesNewPlayers, m_players, PrinterFor("list"))
        {
            Describe = () => World!.Describe(config.World.Name),
        };
        m_characters = new BorrowedCharacters(m_link, folder, m_players, config.TakesNewPlayers, door);
        m_transport = new Transport(m_link);
        World = new WorldServer(m_transport, config.World, folder, m_characters, PrinterFor("world"));

        m_link.Closed += m_transport.DisconnectAll;
        m_link.PlayerUnwanted += player => World.SendAway(player, "was sent away by the owner of the list");
        m_link.SignalReceived += signal => World.ShowSignal(signal.Text, signal.World);
        World.SignalSent += m_link.SendSignal;
    }

    public WorldList? List => null;

    internal WorldServer World { get; }

    public IEnumerable<(string World, string[] Players)> Players => [(m_config.World.Name, World.Players.ToArray())];

    /// <summary>Gives all Dwaals back to the list. What does not get there stays saved here until the next start.</summary>
    public void Dispose()
    {
        World.Dispose();
        m_link.Finish(s_goodbyeTime);
        m_transport.Dispose();
        m_key.Dispose();
    }

    public void Introduce()
    {
        Print($"Your world goes to the list at {m_config.List}, as the settings say. Everyone joins through that server, you too.");
        Print($"File for everyone who plays, you too: {m_gameFile}");
        if (!m_config.TakesNewPlayers)
            Print($"Only the Dwaals in {PlayerList.FileName} can come into your world. Type \"allow\" and a name to let someone in.");
        Print("Ready. Type \"help\" to see what you can do here.");
    }

    public void Tick()
    {
        m_link.Tick();
        m_transport.Tick();
        World.Tick();

        // Once more, so that the answers do not have to wait for the next time.
        m_transport.Tick();
        m_link.Tick();
    }

    public bool SetAllowed(string name, bool isAllowed)
    {
        m_players.Set(name, isAllowed);
        if (!isAllowed && m_characters.FindPlayer(name) is { } player)
            World.SendAway(player, "was sent away");
        return true; // Only the list knows whether there is such a Dwaal.
    }

    private void Print(string text) => m_print("server", text);

    private Action<string> PrinterFor(string who) => text => m_print(who, text);
}
