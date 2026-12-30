using System.Net;
using KwaanGame;
using KwaanLobby;
using KwaanNetwork;
using KwaanWorld;
using uLobby;

namespace ConnectionTest;

/// <summary>
/// Visits a lobby and a world of its own through a connection that loses, repeats and delays packets.
/// Nothing may be lost, repeated or out of order. The lobby's contents are too large for one packet.
/// </summary>
internal static class BadNetworkTest
{
    // The numbers of messages start again at 0 a few messages later, in the lobby and also while joining the world.
    private const int AlmostLastNumber = 65_530;

    private const int LargeSize = 5000;

    /// <summary>The first of three. Runs at the same time need different ones.</summary>
    internal static int Port { get; set; } = 6891;

    private static int LobbyRelayPort => Port + 1;

    private static int WorldRelayPort => Port + 2;

    internal static bool Run()
    {
        var saves = Directory.CreateTempSubdirectory("kwaan-test").FullName;
        try
        {
            return Run(saves);
        }
        finally
        {
            Directory.Delete(saves, recursive: true);
        }
    }

    private static bool Run(string folder)
    {
        var largeText = LargeText(LargeSize);
        var account = new AccountID("76561190000001233"); // Too small for a real Steam account.
        var refusedNames = 0;
        var players = new PlayerList(folder, _ => { });
        var doorkeeper = new Doorkeeper(players, takesNewPlayers: true, log: CountRefusals);
        var saves = new SaveFolder(folder);
        var characters = new CharacterStore(saves);
        using var transport = new Transport(IPAddress.Loopback, Port, AlmostLastNumber);
        var offer = new WorldOffer(Program.Host, 1, new WorldDescription("Kwaan", 0, 0, 1, 3, 0, 0, largeText));
        _ = new LobbyServer(transport, characters, doorkeeper, isPlaying: _ => false, (_, _) => [offer], _ => { });
        using var world = new WorldServer(transport, new WorldOptions(), saves, new LocalCharacters(characters, doorkeeper, _ => { }), text => Program.Print("world", text));
        using var lobbyRelay = new Relay(LobbyRelayPort, Port);
        using var worldRelay = new Relay(WorldRelayPort, Port);
        Program.InBackground = () =>
        {
            lobbyRelay.Tick();
            worldRelay.Tick();
            transport.Tick();
            world.Tick();
        };

        var limit = TimeSpan.FromSeconds(40);
        Program.Print("client", "First a lobby and a world behind a bad connection, with large contents:");
        var passed = new GameImitation(account, "Kwaan", largeText).SignIn(LobbyRelayPort, limit, largeName: largeText);
        passed &= Program.Check("the lobby received a large message once", refusedNames == 1);
        passed &= WorldImitation.Visit(account, WorldRelayPort, limit, expectedObjects: () => world.World.Objects.Count);
        Program.InBackground = () => { };
        foreach (var (name, relay) in new[] { ("Lobby", lobbyRelay), ("World", worldRelay) })
            Program.Print("client", $"{name}: {relay.Passed} packets passed, {relay.Lost} lost, {relay.Repeated} repeated");
        return passed;

        void CountRefusals(string text)
        {
            if (text.Contains("does not allow"))
                refusedNames++;
        }
    }

    /// <summary>
    /// After the lobby or the world answers, the game sends one packet that says so, and never repeats it. If exactly that one gets lost,
    /// the game believes that it is connected.
    /// </summary>
    internal static bool RunWithoutConfirmation(string account, int port, string name)
    {
        using var lobbyRelay = new Relay(LobbyRelayPort, port, IsConfirmation);
        using var worldRelay = new Relay(WorldRelayPort, port, IsConfirmation);
        Program.InBackground = () =>
        {
            lobbyRelay.Tick();
            worldRelay.Tick();
        };
        var limit = TimeSpan.FromSeconds(10);
        var isSignedIn = new GameImitation(new AccountID(account)).FindCharacter(LobbyRelayPort, limit) == name;
        var passed = Program.Check("signing in works if the confirmation gets lost", isSignedIn && lobbyRelay.Lost > 0);
        var isInWorld = WorldImitation.VisitShortly(new AccountID(account), WorldRelayPort, needsCompany: false);
        passed &= Program.Check("joining the world works if the confirmation gets lost", isInWorld && worldRelay.Lost > 0);
        Program.InBackground = () => { };
        return passed;

        // A control message whose first byte is 3.
        static bool IsConfirmation(byte[] packet) => packet is [7, _, _, _, 3, ..];
    }

    private static string LargeText(int length) => string.Concat(Enumerable.Range(0, length).Select(_ => (char)Random.Shared.Next('a', 'z')));
}
