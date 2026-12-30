using System.Buffers.Binary;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using KwaanGame;
using KwaanLobby;
using KwaanNetwork;
using KwaanWorld;

namespace SafetyTest;

/// <summary>A lobby and a world with a folder and a port of their own. They run while a test waits for something.</summary>
internal sealed class TestServer : IDisposable
{
    private static int s_lastPort = 7300;

    private readonly Transport m_transport;

    /// <param name="prepare">Puts files into the server's folder before it starts.</param>
    internal TestServer(WorldOptions? options = null, Action<SaveFolder>? prepare = null, bool takesNewPlayers = true)
    {
        Folder = Directory.CreateTempSubdirectory("kwaan-safety").FullName;
        Port = Interlocked.Increment(ref s_lastPort);
        var folder = new SaveFolder(Folder);
        prepare?.Invoke(folder);
        Characters = new CharacterStore(folder);
        Players = new PlayerList(Folder, Log.Add);
        Doorkeeper = new Doorkeeper(Players, takesNewPlayers, Log.Add, () => DateTime.UtcNow + ClockAhead);
        m_transport = new Transport(IPAddress.Loopback, Port);
        World = new WorldServer(m_transport, options ?? new WorldOptions(), folder, new LocalCharacters(Characters, Doorkeeper, Log.Add), Log.Add);
        var offer = new WorldOffer("192.0.2.77", Port, new WorldDescription("Secret name", 0, 0, 1, 3, 0, 0, string.Empty));
        _ = new LobbyServer(m_transport, Characters, Doorkeeper, World.IsPlaying, (_, _) => [offer], Log.Add);
    }

    internal int Port { get; }

    internal PlayerList Players { get; }

    internal Doorkeeper Doorkeeper { get; }

    internal WorldServer World { get; }

    internal CharacterStore Characters { get; }

    internal List<string> Log { get; } = [];

    internal IEnumerable<string> Mistakes => Log.Where(text => text.Contains("Something went wrong") || text.Contains("Could not save"));

    /// <summary>How far the doorkeeper's clock is ahead.</summary>
    internal TimeSpan ClockAhead { get; set; }

    internal string SaveFile => Path.Combine(Folder, "world.json");

    internal string Folder { get; }

    public void Dispose()
    {
        World.Dispose();
        m_transport.Dispose();
        Directory.Delete(Folder, recursive: true);
    }

    /// <summary>A Steam number that always belongs to the player with this name.</summary>
    internal static string SteamNumber(string player) =>
        $"7656119{BinaryPrimitives.ReadUInt32LittleEndian(SHA256.HashData(Encoding.UTF8.GetBytes(player))):D10}";

    internal void Tick()
    {
        m_transport.Tick();
        World.Tick();
    }

    /// <summary>Runs the server and these visitors until something is true, but at most this long. Returns whether it is.</summary>
    internal bool Run(Func<bool> until, double seconds, params Visitor[] visitors)
    {
        var end = Environment.TickCount64 + (long)(seconds * 1000);
        while (Environment.TickCount64 < end)
        {
            Tick();
            foreach (var visitor in visitors)
                visitor.Tick();
            if (until())
                return true;
            Thread.Sleep(1);
        }
        return false;
    }

    /// <summary>Goes through everything that a game does until its player is in the world.</summary>
    internal Visitor Join(string player, string address = "127.0.0.1")
    {
        var lobby = new Visitor(address, Port, "uLobby");
        lobby.Connect();
        Program.Expect(Run(() => lobby.IsConnected, 5, lobby), $"{player} to connect to the lobby");
        lobby.SendToLobby("LoadCharacter", SteamNumber(player));
        Program.Expect(Run(() => lobby.Heard("OnLoadCharacter") || lobby.Heard("OnPlayerAlreadyConnected"), 5, lobby), $"{player} to be let in");
        if (lobby.Heard("OnLoadCharacterFailed"))
        {
            lobby.SendToLobby("CreateCharacter", SteamNumber(player), player);
            Program.Expect(Run(() => lobby.Heard("OnLoadCharacterSucceeded"), 5, lobby), $"{player} to get a character");
        }
        lobby.Dispose();

        var world = new Visitor(address, Port, "uLink 1.5.6");
        world.Connect();
        Program.Expect(Run(() => world.IsConnected, 5, world), $"{player} to connect to the world");
        world.JoinWorld(SteamNumber(player));
        Program.Expect(Run(() => world.Heard("LoadGameLevel"), 5, world), $"{player} to be asked to load the level");
        world.SendToWorld(1, "OnGameLevelLoaded");
        Program.Expect(Run(() => World.World.Players.Any(someone => someone.Character.Name == player), 5, world), $"{player} to be in the world");
        return world;
    }
}
