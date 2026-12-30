using System.Net;
using System.Xml.Linq;
using KwaanGame;
using KwaanServer;
using KwaanWorld;
using static SafetyTest.Program;

namespace SafetyTest;

/// <summary>What the owner of the server does: settings, the player list, and what happens to the saved files.</summary>
internal static class Ownership
{
    [Check("The settings file is short, every setting is explained, and reading it gives what was written")]
    private static void WriteSettings()
    {
        var directory = Directory.CreateTempSubdirectory("kwaan-safety").FullName;
        var path = Path.Combine(directory, ServerConfig.FileName);
        var made = ServerConfig.LoadOrCreate(path);
        Expect(made.World, new WorldOptions(), "the usual rules");
        Expect(made.TakesNewPlayers && made.Address.Length == 0, "a server for new players from the home network at first");
        Expect(ServerConfig.LoadOrCreate(path), made, "the settings after reading them again");

        var settingLines = File.ReadAllLines(path).Where(line => line.Contains('=')).ToArray();
        Expect(File.ReadAllLines(path).Count(line => line.StartsWith('#')), 1, "the number of comments between the settings");
        var explained = ServerConfig.Explanation.Split(Environment.NewLine).Where(line => line.Contains(" =") && !line.StartsWith(' ')).ToArray();
        Expect(explained.Select(line => line.TrimEnd()).Order().SequenceEqual(settingLines.Select(line => line.TrimEnd()).Order()),
            "every setting to be explained once, with its usual value");

        var changed = new ServerConfig
        {
            TakesNewPlayers = false,
            Address = "kwaan.example.com",
            Port = 65535,
            World = new WorldOptions
            {
                Name = "Kwaan & Freunde = süß", Text = "# Be nice!", MaxPlayers = 50, StartsOverWhenDead = true, DaysUntilSadder = 0, CountsDaysOff = false,
                RotSpeed = 0, CanDanceAlone = true, HasLaunchDayBranches = false, GravityRoomHeight = 51,
            },
        };
        Expect(ServerConfig.Parse(changed.ToText().Split('\n')), changed, "changed settings after reading them again");
        Expect(ServerConfig.Parse(["", "  Max-Players  =  7 "]).World.MaxPlayers, 7, "a setting written in another way");
        Expect(!ServerConfig.Parse(["new-players=NO"]).TakesNewPlayers, "a word in capital letters to work");

        Expect(!made.HasOtherWorlds && made.HasOwnWorld && made.List.Length == 0, "one world of its own at first");
        foreach (var settings in (ServerConfig[])[new() { HasOtherWorlds = true, HasOwnWorld = false }, new() { List = "100.101.102.103:12345" }])
            Expect(ServerConfig.Parse(settings.ToText().Split('\n')), settings, "settings for a list after reading them again");
        Expect(ServerConfig.Parse(["list = kwaan.example.com"]).ListAddress, ("kwaan.example.com", 33679), "a list on the usual port");
        Expect(ServerConfig.Parse(["list = 203.0.113.5:12345"]).ListAddress, ("203.0.113.5", 12345), "a list on another port");
        Expect(ServerConfig.Parse(["list = my-pc.tail1234.ts.net"]).ListAddress, ("my-pc.tail1234.ts.net", 33679), "a list with a name in Tailscale");
        Directory.Delete(directory, recursive: true);
    }

    [Check("A mistake in the settings is explained instead of ignored")]
    private static void MistakeInSettings()
    {
        (string Line, string Expected)[] mistakes =
        [
            ("max-players = many", "line 2: \"max-players\" should be a whole number from 1 to 50"), ("max-players = 0", "from 1 to 50"),
            ("max-players = 51", "from 1 to 50"), ("max-players = 5.5", "from 1 to 50"), ("max-players =", "from 1 to 50"),
            ("max players 5", "a setting looks like"), ("maxplayers = 5", "there is no setting \"maxplayers\""), ("port = 5", "is there twice"),
            ("address = 203.0.113.5:33679", "without a port"), ("address = 2001:db8::1", "without a port"), ("address = http://example.com", "without a port"),
            ("address = my server", "without a port"), ("address = 0.0.0.0", "without a port"), ("address = 1234", "without a port"),
            ("address = \"><x", "without a port"), ("max-players = 70000", "from 1 to 50"), ("new-players = some", "\"no\" or \"yes\""),
            ("tree = big", "\"bare\" or \"launch-day\""), ("dance-alone = maybe", "\"no\" or \"yes\""), ("name =", "1 to 30 characters"),
            ("address = my-pc.tail1234.ts.net", "which begins with 100"), ("list = kwaan.example.com:", "after a colon"), ("list = :5", "after a colon"),
            ("list = 203.0.113.5:70000", "after a colon"), ("list = 1.2.3.4:5:6", "after a colon"), ("own-world = no", "only makes sense together"),
        ];
        foreach (var (line, expected) in mistakes)
            ExpectMistake(["port = 1234", line], expected);
        ExpectMistake(["port = 70000"], "from 1 to 65535");
        ExpectMistake(["other-worlds = yes", "port = 65530"], "from 1 to 65515");
        ExpectMistake(["other-worlds = yes", "list = 203.0.113.5"], "can only be in someone else's list or");
        ExpectMistake(["list = 203.0.113.5", "name = Not blocked"], "not end with \"blocked\"");

        static void ExpectMistake(string[] lines, string expected) => Ownership.ExpectMistake(() => ServerConfig.Parse(lines), expected);
    }

    [Check("Everyone gets the same file with the way to the server, and nothing personal is in it")]
    private static void MakeFiles()
    {
        var directory = Directory.CreateTempSubdirectory("kwaan-safety").FullName;
        foreach (var (reach, warning) in ((Reach, string)[])[(Reach.HomeNetwork, "ONLY FOR YOUR HOME NETWORK"),
            (Reach.PrivateNetwork, "ONLY FOR YOUR PRIVATE NETWORK"), (Reach.ThisComputer, "ONLY FOR THIS COMPUTER"), (Reach.Internet, "works from everywhere")])
        {
            var path = GameFiles.Write(directory, "203.0.113.5", 33679, reach);
            Expect(File.ReadAllText(path).Contains(warning), $"the file to say from where it works: {reach}");
            var config = XDocument.Load(path).Root!;
            Expect(string.Join(' ', config.Attributes()), "noDatabase=\"true\"", "what the game is told, apart from the address");
            Expect(config.Element("masterHost")!.Attribute("value")!.Value, "203.0.113.5", "the address");
            Expect(config.Element("masterPort")!.Attribute("value")!.Value, "33679", "the port");
        }
        Expect(Directory.GetFiles(directory, "config.xml", SearchOption.AllDirectories).Length, 1, "the number of files for the game");
        Directory.Delete(directory, recursive: true);
    }

    [Check("Everyone who joins gets on the list, and can still join when the server takes no new players any more")]
    private static void StopTakingPlayers()
    {
        using var server = new TestServer();
        server.Join("Indie").Dispose();
        Expect(File.ReadAllLines(ListPath(server)).Contains("Indie"), "a line that people can read");
        var closed = new Doorkeeper(new PlayerList(server.Folder, server.Log.Add), takesNewPlayers: false, server.Log.Add);
        Expect(closed.Admits("76561190000000001", "Indie", IPAddress.Loopback), "Indie to be allowed");
        Expect(!closed.AdmitsNew("Tofu", isTaken: false, IPAddress.Loopback), "someone new not to be allowed");
    }

    [Check("The owner lets someone in by name, and can block someone who is playing")]
    private static void AllowAndBlock()
    {
        using var server = new TestServer(takesNewPlayers: false);
        server.Doorkeeper.SetAllowed("Indie", isAllowed: true);
        using var player = server.Join("Indie");
        server.Doorkeeper.SetAllowed("INDIE", isAllowed: false);
        server.World.SendAway(server.Characters.FindAccount("indie")!, "was sent away");
        Expect(server.Run(() => player.Goodbye != null, 5, player), "Indie to be sent away");
        Expect(!server.Doorkeeper.Admits(TestServer.SteamNumber("Indie"), "Indie", IPAddress.Loopback), "Indie to be refused");
        server.Doorkeeper.Remember("Indie");
        Expect(server.Players.IsAllowed("Indie"), false, "whether Indie is allowed after another try");
        Expect(File.ReadAllLines(ListPath(server)).Contains("INDIE blocked") || File.ReadAllLines(ListPath(server)).Contains("Indie blocked"), "a line that people can read");
        Attacks.ExpectNoMistakes(server);
    }

    [Check("Every name exists only once, and its Dwaal belongs to whoever made it")]
    private static void WantSameName()
    {
        using var server = new TestServer();
        server.Join("Indie").Dispose();
        using var other = new Visitor("127.0.0.1", server.Port, "uLobby");
        other.Connect();
        server.Run(() => other.IsConnected, 5, other);
        foreach (var name in (string[])["Indie", "INDIE", "abc", "with space", "a_b_c_d", "", new('a', 21), "Zo\u00eb12"])
            other.SendToLobby("CreateCharacter", TestServer.SteamNumber("Other"), name);
        server.Run(() => false, 0.5, other);
        Expect(!other.Heard("OnLoadCharacterSucceeded"), "nobody to get one of these names");
        Expect(server.Characters.All.Count, 1, "the number of Dwaals");
        Expect(server.Characters.FindAccount("iNDIE"), TestServer.SteamNumber("Indie"), "whose Dwaal it is");
    }

    [Check("The list can be changed by hand while the server runs, and a mistake in it breaks nothing")]
    private static void EditList()
    {
        using var server = new TestServer(takesNewPlayers: false);
        Write("# My friends", "Indie", "\tTofu   Blocked ");
        Expect(server.Players.IsAllowed("indie"), true, "a name alone");
        Expect(server.Players.IsAllowed("Tofu"), false, "a blocked name");
        Expect(server.Players.IsAllowed("Nobody"), null, "someone who is not there");

        foreach (var (line, expected) in ((string, string)[])[("Bob", "line 2: \"Bob\" cannot be a Dwaal's name"), ("b\u00f6ser", "cannot be a Dwaal's name"),
            ("Tofu allowed", "only be the word \"blocked\""), ("Tofu blocked today", "only be the word"), ("INDIE", "is there twice")])
        {
            server.Log.Clear();
            Write("Indie", line);
            for (var i = 0; i < 3; i++)
                Expect(server.Players.IsAllowed("Indie"), true, "Indie on the list from before");
            Expect(server.Log.Count(text => text.Contains(expected)), 1, $"the number of lines with {expected}");
            server.Doorkeeper.Remember("Newcomer");
            Expect(File.ReadAllText(ListPath(server)).Contains(line), "the owner's changes to be still there");
            ExpectMistake(() => new PlayerList(server.Folder, _ => { }), expected);
        }
        Write("Tofu");
        Expect(server.Players.IsAllowed("Tofu") == true && server.Players.IsAllowed("Indie") == null, "the corrected list to count");
        File.Delete(ListPath(server));
        Expect(server.Players.IsAllowed("Tofu"), true, "Tofu after the file was deleted");
        Expect(File.ReadAllLines(ListPath(server)).Contains("Tofu"), "the file to be there again");

        void Write(params string[] lines)
        {
            Thread.Sleep(20); // The time of the file has to change.
            File.WriteAllLines(ListPath(server), lines);
        }
    }

    [Check("Everyone is sent to the address at which they can find the world")]
    private static void FindWorld()
    {
        var open = new Reachability("203.0.113.5");
        Expect(open.ListenAddress, IPAddress.Any, "where an open server listens");
        Expect(open.HostFor(IPAddress.Parse("198.51.100.9")), "203.0.113.5", "the address for someone far away");
        Expect(open.HostFor(IPAddress.Loopback), "127.0.0.1", "the address for this computer");
        Expect(new Reachability("kwaan.example.com").HostFor(IPAddress.Parse("8.8.8.8")), "kwaan.example.com", "a name");
        Expect(new Reachability("").ListenAddress, IPAddress.Any, "where a server for the home network listens");
        Expect(new Reachability("").HostFor(IPAddress.Loopback), "127.0.0.1", "the address for this computer at home");
        Expect(new Reachability("127.0.0.1").ListenAddress, IPAddress.Loopback, "where a server for this computer alone listens");
        Expect(new Reachability("127.0.0.1").HostFor(IPAddress.Loopback), "127.0.0.1", "the address for this computer alone");

        // In Tailscale, nobody else may even get an answer. So the server has to listen on that address alone.
        var tailscale = new Reachability("100.101.102.103");
        Expect(tailscale.ListenAddress, IPAddress.Parse("100.101.102.103"), "where a server in Tailscale listens");
        Expect(tailscale.PlayerHost, "100.101.102.103", "the address for its owner and everyone else");
        Expect(tailscale.HostFor(IPAddress.Parse("100.64.9.9")), "100.101.102.103", "the address for its guests");
        Expect(new Reachability("203.0.113.5").PlayerHost, "203.0.113.5", "the address for everyone on an open server");
        Expect(new Reachability("127.0.0.1").LeadsBack(7299), "this computer to reach itself");
        Expect(!new Reachability("kwaan.invalid").LeadsBack(7299), "an address that does not exist to lead nowhere");
        foreach (var (address, reach) in ((string, Reach)[])[("127.0.0.1", Reach.ThisComputer), ("100.101.102.103", Reach.PrivateNetwork),
            ("192.168.1.9", Reach.PrivateNetwork), ("203.0.113.5", Reach.Internet), ("kwaan.example.com", Reach.Internet)])
        {
            Expect(new Reachability(address).Reach, reach, $"from where {address} works");
        }
        foreach (var (address, isPrivate) in ((string, bool)[])[("10.1.2.3", true), ("172.16.0.1", true), ("172.32.0.1", false), ("192.168.1.9", true),
            ("192.169.1.9", false), ("100.64.0.1", true), ("100.128.0.1", false), ("169.254.1.1", true), ("127.0.0.1", true), ("8.8.8.8", false)])
        {
            Expect(Reachability.IsPrivate(IPAddress.Parse(address)), isPrivate, $"whether {address} is private");
        }
    }

    [Check("When nobody saves Kwaan, a new world begins if the owner wants that, and the old one is kept", IsSlow = true)]
    private static void StartOver()
    {
        using var server = new TestServer(new WorldOptions { StartsOverWhenDead = true });
        using var player = server.Join("Player");
        var old = server.World.World;
        old.Save.Height = 7;
        old.HasEnded = true; // The rules decide when. Their own checks cover that.
        Expect(server.Run(() => player.Heard("Kwaan is dead"), 5, player), "the player to be told");
        Expect(!server.Run(() => player.Goodbye != null, 10, player), "some time to read it");
        Expect(server.Run(() => player.Goodbye != null, 15, player), "the player to be sent away");
        Expect(server.World.World != old && server.World.World.Save is { Height: 0, Health: 3 }, "a new world");
        var kept = Directory.GetFiles(Path.Combine(server.Folder, "Old worlds")).Single();
        Expect(File.ReadAllText(kept).Contains("\"Height\": 7"), "the old world to be kept");
        using var again = server.Join("Player");
        Expect(server.Characters.All.Count, 1, "the number of characters, because the player keeps the old one");
        server.Run(() => false, 1, again);
        Attacks.ExpectNoMistakes(server);
    }

    [Check("If saving fails, the server goes on and tries again", IsSlow = true)]
    private static void SaveLater()
    {
        using var server = new TestServer();
        server.Join("Player").Dispose();
        Expect(server.Run(() => File.Exists(server.SaveFile), 5), "a first saved file");

        // A folder in the place of the new file. That stops saving on every system.
        var obstacle = Directory.CreateDirectory(server.SaveFile + ".new");
        server.World.World.Save.Height = 9;
        server.Join("Other").Dispose();
        Expect(server.Run(() => server.Log.Any(text => text.Contains("Could not save")), 5), "a line about the trouble");
        obstacle.Delete();
        Expect(server.Run(() => File.ReadAllText(server.SaveFile).Contains("\"Height\": 9"), 35), "the file to be saved later");
    }

    private static string ListPath(TestServer server) => Path.Combine(server.Folder, PlayerList.FileName);

    private static void ExpectMistake(Action action, string expected)
    {
        try
        {
            action();
        }
        catch (InvalidDataException e)
        {
            Expect(e.Message.Contains(expected), $"\"{expected}\" in the message, but it is: {e.Message}");
            return;
        }
        throw new InvalidOperationException($"Expected: a mistake with \"{expected}\"");
    }
}
