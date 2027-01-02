using System.Net;
using System.Net.Sockets;
using KwaanGame;
using KwaanNetwork;
using KwaanWorld;
using static SafetyTest.Program;

namespace SafetyTest;

/// <summary>What strangers and unfriendly guests could try.</summary>
internal static class Attacks
{
    private const string LobbyApplication = "uLobby";
    private const string WorldApplication = "uLink 1.5.6";

    [Check("Junk from many addresses disturbs nobody")]
    private static void SendJunk()
    {
        const int packets = 20_000;

        using var server = new TestServer();
        using var player = server.Join("Player");
        var random = new Random(1);
        var senders = Enumerable.Range(1, 20).Select(i => new Visitor($"127.0.1.{i}", server.Port, "x")).ToArray();
        for (var i = 0; i < packets; i++)
        {
            var packet = new byte[random.Next(3) == 0 ? random.Next(1, 1500) : random.Next(1, 60)];
            random.NextBytes(packet);
            if (random.Next(2) == 0)
                packet[0] = (byte)(random.Next(2) == 0 ? 7 : 1 | 17 << 3); // Looks like the start of a real message.
            if (random.Next(4) == 0 && packet.Length > 5)
                (packet[3], packet[4]) = ((byte)(packet.Length - 4), (byte)random.Next(8));
            random.GetItems(senders, 1)[0].SendRaw(packet);
            if (i % 100 == 0)
                server.Run(() => true, 1, player);
        }
        Expect(player.IsConnected && player.Goodbye == null, "the player to be still there");
        using var newcomer = server.Join("Newcomer");
        ExpectNoMistakes(server);
        foreach (var sender in senders)
            sender.Dispose();
    }

    [Check("Two programs that send as fast as they can do not throw a player out")]
    private static void Flood()
    {
        using var server = new TestServer();
        using var player = server.Join("Player");
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        var floods = Enumerable.Range(1, 2).Select(i => Task.Run(() =>
        {
            using var sender = new Visitor($"127.0.2.{i}", server.Port, "x");
            var packet = new byte[200];
            Random.Shared.NextBytes(packet);
            while (!stop.IsCancellationRequested)
                sender.SendRaw(packet);
        })).ToArray();
        var longest = 0L;
        while (!stop.IsCancellationRequested)
        {
            var start = Environment.TickCount64;
            server.Tick();
            player.Tick();
            longest = Math.Max(longest, Environment.TickCount64 - start);
        }
        Task.WaitAll(floods);
        Expect(longest < 1000, $"every round of the server to be short, not {longest} ms");
        player.SendToWorld(4, "Send", message => message.Text("Still here"));
        Expect(server.Run(() => player.Heard("Still here"), 5, player), "the player's chat to work afterwards");
        ExpectNoMistakes(server);
    }

    [Check("Someone with a faked address cannot do anything")]
    private static void FakeAddress()
    {
        using var server = new TestServer();
        var before = server.Log.Count;
        using var faker = new Visitor("127.0.0.1", server.Port, LobbyApplication) { AnswersHandshake = false };
        faker.Connect();
        faker.SendToLobby("LoadCharacter", TestServer.SteamNumber("Faker"));
        faker.SendToLobby("CreateCharacter", TestServer.SteamNumber("Faker"), "Faker");
        server.Run(() => false, 0.5, faker);
        for (var i = 0; i < 1000; i++)
            faker.GuessPong();
        server.Run(() => false, 0.5, faker);
        Expect(server.Log.Count, before, "the number of lines in the server's window");
        Expect(faker.Unconfirmed, 3, "the number of messages that nobody confirmed");
    }

    [Check("Strangers are not told what kind of server it is, unless new players are welcome")]
    private static void AskAround()
    {
        using var server = new TestServer(takesNewPlayers: false);
        using var stranger = SignIn(server, "127.0.0.1", "Stranger");
        Expect(stranger.Heard("OnLoadCharacterFailed"), "the stranger to be asked for a name");
        stranger.SendToLobby("CreateCharacter", TestServer.SteamNumber("Stranger"), "Stranger");
        server.Run(() => false, 0.5, stranger);
        Expect(!stranger.Heard("OnLoadCharacterSucceeded"), "the stranger to get no Dwaal");
        Expect(!stranger.Heard("Secret name") && !stranger.Heard("192.0.2.77"), "the stranger to know nothing");

        server.Doorkeeper.SetAllowed("Stranger", isAllowed: true);
        stranger.SendToLobby("CreateCharacter", TestServer.SteamNumber("Stranger"), "Stranger");
        Expect(server.Run(() => stranger.Heard("OnLoadCharacterSucceeded") && stranger.Heard("192.0.2.77"), 5, stranger),
            "the same game to go on once the owner allows the name");
    }

    [Check("The world itself also asks who may come in")]
    private static void SkipLobby()
    {
        using var server = new TestServer();
        server.Join("Player").Dispose();
        server.Join("Blocked").Dispose();
        server.Doorkeeper.SetAllowed("Blocked", isAllowed: false);
        server.Run(() => !server.World.Players.Any(), 5);
        string[] ids = ["Player", "", TestServer.SteamNumber("No Dwaal yet"), TestServer.SteamNumber("Blocked"), "this-computer-ABCDEFGHJKLMNPQRSTUVWXYZ", new('7', 200)];
        foreach (var (i, id) in ids.Index())
        {
            using var stranger = new Visitor($"127.0.11.{i + 1}", server.Port, WorldApplication);
            stranger.Connect();
            Expect(server.Run(() => stranger.IsConnected, 5, stranger), "the stranger to be connected");
            stranger.JoinWorld(id);
            Expect(server.Run(() => stranger.Goodbye != null, 5, stranger), $"\"{id}\" to be sent away");
            Expect(!server.World.Players.Any(), "nobody in the world");
        }
    }

    [Check("Guessing names closes the door for ten minutes, but only for that address, and not for someone who waits to be let in")]
    private static void GuessNames()
    {
        using var server = new TestServer(takesNewPlayers: false);
        server.Players.Set("Friend", isAllowed: true);
        using (var guesser = SignIn(server, "127.0.3.1", "Guesser"))
        {
            for (var i = 0; i < 5; i++)
                guesser.SendToLobby("CreateCharacter", TestServer.SteamNumber("Guesser"), $"Guess{i}");
            Expect(server.Run(() => guesser.Goodbye != null, 5, guesser), "the guesser to be sent away");
        }
        Expect(SignIn(server, "127.0.3.1", "Guesser").Goodbye != null, "the door to be closed");
        Expect(server.Log.Count(text => text.Contains("type: allow Guess")), 5, "the number of lines about it");
        server.ClockAhead = TimeSpan.FromMinutes(11);
        Expect(SignIn(server, "127.0.3.1", "Guesser").Goodbye == null, "the door to be open again later");

        using var friend = SignIn(server, "127.0.3.2", "Waiting");
        for (var i = 0; i < 20; i++)
            friend.SendToLobby("CreateCharacter", TestServer.SteamNumber("Waiting"), "Waiting");
        server.Run(() => false, 1, friend);
        Expect(friend.IsConnected && !friend.Heard("OnLoadCharacterSucceeded"), "someone who asks again and again to wait");
        Expect(server.Log.Count(text => text.Contains("type: allow Waiting")), 1, "the number of lines about that");
    }

    /// <summary>Connects and signs in with a player's Steam number. Returns once the lobby has answered or said goodbye.</summary>
    private static Visitor SignIn(TestServer server, string address, string player)
    {
        var visitor = new Visitor(address, server.Port, LobbyApplication);
        visitor.Connect();
        Expect(server.Run(() => visitor.IsConnected, 5, visitor), "a visitor to be connected");
        visitor.SendToLobby("LoadCharacter", TestServer.SteamNumber(player));
        Expect(server.Run(() => visitor.Goodbye != null || visitor.Heard("OnLoadCharacter"), 5, visitor), "an answer");
        return visitor;
    }

    [Check("Faked and silent connections do not keep a friend out")]
    private static void TakeAllPlaces()
    {
        using var server = new TestServer();
        using var player = server.Join("Player");
        for (var i = 0; i < 3000; i++)
        {
            using var faker = new Visitor($"127.1.{i / 250}.{i % 250 + 1}", server.Port, LobbyApplication);
            faker.Connect();
            if (i % 50 == 0)
                server.Run(() => true, 1, player);
        }
        var silent = Enumerable.Range(0, 130).Select(i => new Visitor($"127.2.0.{i / 5 + 1}", server.Port, LobbyApplication)).ToArray();
        foreach (var visitor in silent)
        {
            visitor.Connect();
            server.Run(() => visitor.IsConnected, 5, visitor);
        }
        server.Run(() => false, 0.5, [player, .. silent]);
        Expect(silent.Count(visitor => visitor.IsConnected), 100, "the number of silent visitors that still have a place");
        using var friend = server.Join("Friend", "127.0.4.1");
        Expect(player.IsConnected, "the player to be still there");
        foreach (var visitor in silent)
            visitor.Dispose();
    }

    [Check("One address only gets a few places")]
    private static void TakeManyPlaces()
    {
        using var server = new TestServer();
        var visitors = Enumerable.Range(0, 30).Select(_ => new Visitor("127.0.5.1", server.Port, WorldApplication)).ToArray();
        foreach (var visitor in visitors)
            visitor.Connect();
        server.Run(() => false, 1, visitors);
        Expect(visitors.Count(visitor => visitor.IsConnected), 10, "the number of connections from one address");
        using var player = server.Join("Player", "127.0.5.2");
        foreach (var visitor in visitors)
            visitor.Dispose();
    }

    [Check("The server cannot be used to flood someone else")]
    private static void Reflect()
    {
        using var server = new TestServer();
        using var pings = new Visitor("127.0.6.1", server.Port, LobbyApplication);
        byte[] ping = [7, 0, 0, 1, 100];
        pings.SendRaw([.. Enumerable.Repeat(ping, 200).SelectMany(bytes => bytes)]);
        server.Run(() => false, 0.5, pings);
        Expect(pings.BytesReceived is > 0 and < 100, $"one short answer to many pings, not {pings.BytesReceived} bytes");

        using var connects = new Visitor("127.0.6.2", server.Port, LobbyApplication) { AnswersHandshake = false };
        for (var i = 0; i < 50; i++)
            connects.Connect();
        server.Run(() => false, 1, connects);
        Expect(connects.BytesReceived < connects.BytesSent * 1.5, $"answers that are not much larger than {connects.BytesSent} bytes, but got {connects.BytesReceived}");
    }

    [Check("Who never confirms anything is given up")]
    private static void NeverConfirm()
    {
        const int port = 7299;

        using var transport = new Transport(IPAddress.Loopback, port);
        var entrance = transport.AddEntrance("x", pingInterval: 200, timeout: 1000);
        Connection? connection = null;
        var isClosed = false;
        entrance.ContentReceived += (sender, _) => connection = sender;
        entrance.Closed += (_, _) => isClosed = true;
        using var visitor = new Visitor("127.0.0.1", port, "x") { Confirms = false };
        visitor.Connect();
        Run(() => visitor.IsConnected, 5);
        visitor.Send([1]);
        Run(() => connection != null, 5);
        entrance.Send(connection!, [1]);
        Expect(!Run(() => isClosed, 1.5), "some patience");
        Expect(Run(() => isClosed, 3), "the connection to be closed");

        bool Run(Func<bool> until, double seconds)
        {
            for (var end = Environment.TickCount64 + seconds * 1000; Environment.TickCount64 < end; Thread.Sleep(1))
            {
                transport.Tick();
                visitor.Tick();
                if (until())
                    return true;
            }
            return false;
        }
    }

    [Check("What gets lost is sent again sooner if the line is short, and the server's owner hears about a bad one")]
    private static void MeasureLine()
    {
        const int port = 7298;
        const int messages = 10;
        const int minute = 60_000;

        using var transport = new Transport(IPAddress.Loopback, port);
        var entrance = transport.AddEntrance("x", pingInterval: 50, timeout: 10_000);
        Connection? connection = null;
        entrance.ContentReceived += (sender, _) => connection = sender;
        using var visitor = new Visitor("127.0.0.1", port, "x");
        visitor.Connect();
        Run(() => visitor.IsConnected, 5);
        visitor.Send([1]);
        Expect(Run(() => connection?.Ping != null, 5), "the ping to be known");
        Expect(connection!.Ping < 50, $"a short ping on this computer, not {connection.Ping} ms");
        visitor.GuessPong();
        Run(() => false, 0.1);
        Expect(connection.Ping < 50, "an invented answer not to count");

        var report = new LineReport(connection, now: 0);
        Expect(report.FindTrouble(minute) == null && report.Summary != null, "nothing to say about a good line");
        visitor.Confirms = false;
        for (var i = 0; i < messages; i++)
            entrance.Send(connection, [1]);
        var before = connection.Traffic.Repeated;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Expect(Run(() => connection.Traffic.Repeated - before == messages, 5), "everything to be sent again");
        Expect(clock.ElapsedMilliseconds is >= 90 and < 240, $"that to take about 100 ms, not {clock.ElapsedMilliseconds}");
        var trouble = report.FindTrouble(2 * minute);
        Expect(trouble?.Contains($"{messages} of {messages} messages") == true, $"the owner to hear about it, not \"{trouble}\"");
        visitor.Confirms = true;
        Expect(Run(() => connection.HasEverything, 5), "everything to arrive in the end");
        Expect(report.FindTrouble(3 * minute), null, "what is said about the next minute");

        bool Run(Func<bool> until, double seconds)
        {
            for (var end = Environment.TickCount64 + seconds * 1000; Environment.TickCount64 < end; Thread.Sleep(1))
            {
                transport.Tick();
                visitor.Tick();
                if (until())
                    return true;
            }
            return false;
        }
    }

    [Check("A game that was restarted gets in, even if it has the same port and its confirmation gets lost")]
    private static void RestartGame()
    {
        // The new game's first number can be anywhere: just before that of the old one, after it, or far away.
        foreach (var firstNumber in (ushort[])[300, 600, 900, 30_000, 60_000])
        {
            using var server = new TestServer();
            using var player = server.Join("Player");
            var before = server.World.World.Players.Single();
            player.LosesConfirmation = true;
            player.Restart(firstNumber);
            Expect(server.Run(() => player.IsConnected, 5, player), "the new game to be connected");
            player.JoinWorld(TestServer.SteamNumber("Player"));
            Expect(server.Run(() => player.Heard("LoadGameLevel"), 5, player), $"the new game to get in with {firstNumber} as its first number");
            player.SendToWorld(1, "OnGameLevelLoaded");
            Expect(server.Run(() => server.World.World.Players.Any(someone => someone != before), 5, player), "the player to be in the world again");
            Expect(server.World.World.Players.Count, 1, "the number of players");
        }
    }

    [Check("On a bad line, the first things that a game says count at once, and the server does not make it wait longer")]
    private static void EarlyMessages()
    {
        using var server = new TestServer();
        using var early = new Visitor("127.0.0.1", server.Port, LobbyApplication) { LosesConfirmation = true, Repeats = false };
        early.Connect();
        Expect(server.Run(() => early.IsConnected, 2, early), "the server to answer");
        early.SendToLobby("LoadCharacter", TestServer.SteamNumber("Early"));
        Expect(server.Run(() => early.Unconfirmed == 0 && early.Heard("OnLoadCharacterFailed"), 1, early), "an answer to what was only said once");

        using var unlucky = new Visitor("127.0.0.1", server.Port, LobbyApplication) { LosesConfirmation = true, Repeats = false };
        unlucky.Connect();
        Expect(server.Run(() => unlucky.IsConnected, 2, unlucky), "the server to answer again");
        unlucky.AnswersHandshake = false; // Its answers get lost for a while.
        unlucky.SendToLobby("LoadCharacter", TestServer.SteamNumber("Unlucky"));
        server.Run(() => false, 4, unlucky);
        Expect(unlucky.Answers, 1, "how often the server says who it is to someone who already talks to it");
        unlucky.AnswersHandshake = true;
        Expect(server.Run(() => unlucky.Heard("OnLoadCharacterFailed"), 4, unlucky), "the server to ask for proof until it arrives");
        ExpectNoMistakes(server);
    }

    [Check("A game can go from the lobby to the world with the same port, even without saying goodbye")]
    private static void ChangeEntrance()
    {
        foreach (var losesConfirmation in (bool[])[false, true])
        {
            using var server = new TestServer();
            server.Join("Player").Dispose();
            using var game = new Visitor("127.0.0.1", server.Port, LobbyApplication);
            game.Connect();
            Expect(server.Run(() => game.IsConnected, 5, game), "the game to be connected to the lobby");
            game.SendToLobby("LoadCharacter", TestServer.SteamNumber("Player"));
            Expect(server.Run(() => game.Heard("OnLoadCharacterSucceeded"), 5, game), "the player's character");
            game.LosesConfirmation = losesConfirmation;
            game.Restart(firstNumber: 600, WorldApplication);
            Expect(server.Run(() => game.IsConnected, 5, game), "the game to be connected to the world");
            game.JoinWorld(TestServer.SteamNumber("Player"));
            Expect(server.Run(() => game.Heard("LoadGameLevel"), 5, game), "the game to be asked to load the level");
        }
    }

    [Check("An old or faked packet does not end a newer connection")]
    private static void ArriveLate()
    {
        foreach (var application in (string[])[WorldApplication, LobbyApplication])
        {
            using var server = new TestServer();
            using var player = server.Join("Player");
            using var stale = new Visitor("127.0.0.1", server.Port, application);
            player.AnswersHandshake = false;
            player.SendRaw(stale.ConnectPacket(firstNumber: 20_000));
            server.Run(() => false, 1, player);
            player.AnswersHandshake = true;
            player.SendToWorld(4, "Send", message => message.Text("Still here"));
            Expect(server.Run(() => player.Heard("Still here"), 5, player), "the player's chat to work");
            Expect(player.IsConnected && server.World.Players.Any(), "the player to be still there");
        }
    }

    [Check("Nothing gets lost when the numbers of the messages start again at 0")]
    private static void CountPastEnd()
    {
        using var server = new TestServer();
        using var player = new Visitor("127.0.0.1", server.Port, LobbyApplication);
        player.Restart(Visitor.LastNumber - 5);
        Expect(server.Run(() => player.IsConnected, 5, player), "the game to be connected");
        for (var i = 0; i < 20; i++)
            player.SendToLobby("LoadCharacter", TestServer.SteamNumber("Player"));
        player.SendToLobby("CreateCharacter", TestServer.SteamNumber("Player"), "Player");
        Expect(server.Run(() => player.Heard("OnLoadCharacterSucceeded") && player.Unconfirmed == 0, 5, player), "every message to arrive");
        Expect(server.Log.Count(text => text.Contains("can choose a name")), 20, "how often the game asked");
    }

    [Check("A large message must have an end")]
    private static void SendEndlessMessage()
    {
        using var transport = new Transport(IPAddress.Loopback, port: 7298);
        var entrance = transport.AddEntrance("x", pingInterval: 1000, timeout: 1000);
        foreach (var (index, count) in ((int, int)[])[(0, 0), (1, 5), (0, 257), (5, 1)])
        {
            var connection = new Connection(entrance, new IPEndPoint(IPAddress.Loopback, 1), new byte[16], remoteFirstNumber: 0, firstNumber: 500, now: 0);
            var part = new MessageWriter().UInt16(1).ShortNumber(index).ShortNumber(count).Bytes(new byte[1000]).ToArray();
            try
            {
                connection.Receive(MessageKind.Part, 0, part);
            }
            catch (InvalidDataException)
            {
                continue;
            }
            throw new InvalidOperationException($"Expected: part {index} of {count} to be refused");
        }
    }

    [Check("A guest who sends far too much is slowed down, and others can go on")]
    private static void SendTooMuch()
    {
        const int messages = 5000;

        using var server = new TestServer();
        using var guest = server.Join("Guest", "127.0.7.1");
        using var player = server.Join("Player", "127.0.7.2");
        for (var i = 0; i < messages; i++)
            guest.SendToWorld(4, "Send", message => message.Text("Spam"));
        server.Run(() => false, 1, guest, player);
        Expect(guest.Unconfirmed > messages / 2, $"most of the messages to wait, not only {guest.Unconfirmed}");
        player.SendToWorld(4, "Send", message => message.Text("Hello there"));
        Expect(server.Run(() => player.Heard("Hello there"), 5, guest, player), "the other player's chat to arrive");
        ExpectNoMistakes(server);
    }

    [Check("One address can only make a few characters per hour")]
    private static void MakeManyCharacters()
    {
        using var server = new TestServer();
        for (var i = 0; i < 12; i++)
        {
            using var visitor = new Visitor("127.0.8.1", server.Port, LobbyApplication);
            visitor.Connect();
            server.Run(() => visitor.IsConnected, 5, visitor);
            visitor.SendToLobby("CreateCharacter", TestServer.SteamNumber("Number" + i), "Number" + i);
            var isMade = server.Run(() => visitor.Heard("OnLoadCharacterSucceeded"), 0.5, visitor);
            Expect(isMade, i < 10, $"whether character number {i + 1} was made");
        }
    }

    internal static void ExpectNoMistakes(TestServer server) => Expect(!server.Mistakes.Any(), string.Join("\n", server.Mistakes.Take(3)));
}
