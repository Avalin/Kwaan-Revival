using KwaanGame;
using KwaanServer;
using KwaanWorld;
using static SafetyTest.Program;

namespace SafetyTest;

/// <summary>A server with a list, and the servers of other people whose worlds are in it. These are the ones that the real program runs.</summary>
internal sealed class TestList : IDisposable
{
    internal const string OwnWorld = "Home";

    private const int PortsForEach = 25;

    private static int s_lists;

    private readonly string m_folder = Directory.CreateTempSubdirectory("kwaan-list").FullName;
    private readonly ServerConfig m_config;

    internal TestList(bool hasOwnWorld = true)
    {
        Port = 8000 + PortsForEach * Interlocked.Increment(ref s_lists);
        m_config = new ServerConfig
        {
            Address = "127.0.0.1",
            Port = Port,
            HasOtherWorlds = true,
            HasOwnWorld = hasOwnWorld,
            World = new WorldOptions { Name = OwnWorld },
        };
        Home = new HomeServer(m_config, m_folder, Print);
    }

    internal int Port { get; }

    internal HomeServer Home { get; private set; }

    internal List<TestMember> Members { get; } = [];

    internal List<FakeWorld> Fakes { get; } = [];

    /// <summary>What the owner of the list can read.</summary>
    internal List<string> Log { get; } = [];

    internal string SaveFolder => Path.Combine(m_folder, "Save");

    public void Dispose()
    {
        foreach (var member in Members)
            member.Dispose();
        foreach (var fake in Fakes)
            fake.Dispose();
        Home.Dispose();
        Directory.Delete(m_folder, recursive: true);
    }

    internal void Restart()
    {
        Home.Dispose();
        Home = new HomeServer(m_config, m_folder, Print);
    }

    internal Character CharacterOf(string player) => Home.Characters.Find(TestServer.SteamNumber(player))!;

    /// <summary>Starts the server of someone else and waits until its world is in the list.</summary>
    internal TestMember AddWorld(string name)
    {
        Home.List!.SetWorldAllowed(name, isAllowed: true);
        var member = new TestMember(this, name, takesNewPlayers: true);
        Members.Add(member);
        Expect(Run(() => PortOf(name) != null, 10), $"{name} to be in the list");
        return member;
    }

    /// <summary>The same for a world that takes no new players. The list shows it to nobody at first.</summary>
    internal TestMember AddWorldClosed(string name)
    {
        Home.List!.SetWorldAllowed(name, isAllowed: true);
        var member = new TestMember(this, name, takesNewPlayers: false);
        Members.Add(member);
        Expect(Run(() => member.Log.Any(text => text.Contains("is in the list at")), 10), $"{name} to be in the list");
        return member;
    }

    internal FakeWorld AddFake(string name, bool isAllowed = true)
    {
        if (isAllowed)
            Home.List!.SetWorldAllowed(name, isAllowed: true);
        var fake = new FakeWorld(Port, name);
        Fakes.Add(fake);
        return fake;
    }

    /// <summary>Where games find this world, or null if it is not there for them.</summary>
    /// <param name="player">Who is looking.</param>
    internal int? PortOf(string world, string player = "Somebody") =>
        Home.List!.FindOffers(TestServer.SteamNumber(player), null, "host").FirstOrDefault(offer => offer.Description.Name == world)?.Port;

    /// <summary>Runs all servers and these visitors until something is true, but at most this long. Returns whether it is.</summary>
    internal bool Run(Func<bool> until, double seconds, params Visitor[] visitors)
    {
        var end = Environment.TickCount64 + (long)(seconds * 1000);
        while (Environment.TickCount64 < end)
        {
            Home.Tick();
            foreach (var member in Members)
                member.Tick();
            foreach (var fake in Fakes)
                fake.Tick();
            foreach (var visitor in visitors)
                visitor.Tick();
            if (until())
                return true;
            Thread.Sleep(1);
        }
        return false;
    }

    /// <summary>Signs in at the lobby. The game does that before it goes anywhere, and gets the list of worlds there.</summary>
    internal Visitor SignIn(string player)
    {
        var lobby = new Visitor("127.0.0.1", Port, "uLobby");
        lobby.Connect();
        Expect(Run(() => lobby.IsConnected, 5, lobby), $"{player} to connect to the lobby");
        lobby.SendToLobby("LoadCharacter", TestServer.SteamNumber(player));
        Expect(Run(() => lobby.Heard("OnLoadCharacter") || lobby.Heard("OnPlayerAlreadyConnected"), 5, lobby), $"{player} to get an answer");
        if (lobby.Heard("OnLoadCharacterFailed"))
        {
            lobby.SendToLobby("CreateCharacter", TestServer.SteamNumber(player), player);
            Expect(Run(() => lobby.Heard("OnLoadCharacterSucceeded"), 5, lobby), $"{player} to get a character");
        }
        return lobby;
    }

    /// <summary>Asks a world to come in, but does not wait for an answer.</summary>
    internal Visitor Knock(string player, string world, params Visitor[] others)
    {
        var port = world == OwnWorld ? Port : PortOf(world, player);
        Expect(port != null, $"{player} to find {world} in the list");
        var visitor = new Visitor("127.0.0.1", port!.Value, "uLink 1.5.6");
        visitor.Connect();
        Expect(Run(() => visitor.IsConnected, 5, [visitor, .. others]), $"{player} to connect to {world}");
        visitor.JoinWorld(TestServer.SteamNumber(player));
        return visitor;
    }

    /// <summary>Goes through everything that a game does until its player is in this world.</summary>
    internal Visitor Join(string player, string world, params Visitor[] others)
    {
        SignIn(player).Dispose();
        var visitor = Knock(player, world, others);
        Expect(Run(() => visitor.Heard("LoadGameLevel"), 5, [visitor, .. others]), $"{player} to be asked to load the level in {world}");
        visitor.SendToWorld(1, "OnGameLevelLoaded");
        Expect(Run(() => PlayerIn(world, player) != null, 5, [visitor, .. others]), $"{player} to be in {world}");
        return visitor;
    }

    /// <summary>The character that this world is working with, or null if the player is not there.</summary>
    internal Character? PlayerIn(string world, string player)
    {
        var server = world == OwnWorld ? Home.World! : Members.Last(member => member.Name == world).Server.World;
        return server.World.Players.FirstOrDefault(someone => someone.Character.Name == player)?.Character;
    }

    /// <summary>Lets the player leave and waits until the list has the Dwaal again.</summary>
    internal void Leave(string player, Visitor visitor, params Visitor[] others)
    {
        visitor.Dispose();
        Expect(Run(() => !Home.List!.Loans.IsAway(TestServer.SteamNumber(player)), 5, others), $"{player}'s Dwaal to be back");
    }

    /// <summary>Checks that none of the servers was surprised by something.</summary>
    internal void ExpectNoMistakes()
    {
        var mistakes = Log.Concat(Members.SelectMany(member => member.Log)).Where(text => text.Contains("Something went wrong") || text.Contains("Could not"));
        Expect(string.Join('\n', mistakes), string.Empty, "the mistakes of the servers");
    }

    private void Print(string who, string text) => Log.Add(text);
}

/// <summary>The server of someone else whose world is in a list.</summary>
internal sealed class TestMember : IDisposable
{
    private readonly string m_folder = Directory.CreateTempSubdirectory("kwaan-member").FullName;
    private readonly ServerConfig m_config;

    internal TestMember(TestList list, string name, bool takesNewPlayers)
    {
        Name = name;
        m_config = new ServerConfig { TakesNewPlayers = takesNewPlayers, List = $"127.0.0.1:{list.Port}", World = new WorldOptions { Name = name } };
        Server = new MemberServer(m_config, m_folder, Print);
    }

    internal string Name { get; }

    internal MemberServer Server { get; private set; }

    /// <summary>What the owner of this world can read.</summary>
    internal List<string> Log { get; } = [];

    /// <summary>Whether this computer hangs or has lost its network.</summary>
    internal bool IsFrozen { get; set; }

    internal string BorrowedFile => Path.Combine(m_folder, "Save", "borrowed.json");

    public void Dispose()
    {
        Server.Dispose();
        Directory.Delete(m_folder, recursive: true);
    }

    internal void Tick()
    {
        if (!IsFrozen)
            Server.Tick();
    }

    /// <param name="isCrash">Whether the server ends without a chance to give anything back.</param>
    internal void Restart(bool isCrash)
    {
        if (!isCrash)
            Server.Dispose();
        Server = new MemberServer(m_config, m_folder, Print);
    }

    private void Print(string who, string text) => Log.Add(text);
}
