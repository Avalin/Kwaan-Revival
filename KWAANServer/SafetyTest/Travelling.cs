using System.Net;
using KwaanGame;
using KwaanList;
using KwaanNetwork;
using KwaanServer;
using KwaanWorld;
using static SafetyTest.Program;

namespace SafetyTest;

/// <summary>Several worlds in one list, and Dwaals that go from one to another.</summary>
internal static class Travelling
{
    private const ushort ChatNumber = 4;

    // From here on the list knows that a world is gone.
    private const double SilenceTime = 40;

    [Check("A Dwaal takes its level, items and bedroom to the worlds of other people and back home")]
    private static void Travel()
    {
        using var list = new TestList();
        list.AddWorld("Berlin");
        list.AddWorld("Paris");

        var visitor = list.Join("Indie", "Berlin");
        var character = list.PlayerIn("Berlin", "Indie")!;
        character.Level = 7;
        character.Items.Add(ItemKind.Candy);
        character.Addons[0].Level = 1;
        list.Leave("Indie", visitor);
        Expect(list.CharacterOf("Indie").Level, 7, "the level at the list");

        visitor = list.Join("Indie", "Paris");
        character = list.PlayerIn("Paris", "Indie")!;
        Expect((character.Level, character.Items.Count, character.Addons[0].Level), (7, 1, 1), "level, items and bedroom in the next world");
        character.Paash = 4;
        list.Leave("Indie", visitor);

        visitor = list.Join("Indie", TestList.OwnWorld);
        character = list.PlayerIn(TestList.OwnWorld, "Indie")!;
        Expect((character.Level, character.Paash), (7, 4), "level and paash at home");
        character.Level = 8;
        list.Leave("Indie", visitor);
        list.Join("Indie", "Berlin").Dispose();
        Expect(list.PlayerIn("Berlin", "Indie")!.Level, 8, "the level in the first world again");
        list.ExpectNoMistakes();
    }

    [Check("Players in the same world of someone else see each other, and nobody is in two worlds at once")]
    private static void BeOnce()
    {
        using var list = new TestList();
        list.AddWorld("Berlin");
        list.AddWorld("Paris");
        using var indie = list.Join("Indie", "Berlin");
        using var tofu = list.Join("Tofu", "Berlin", indie);
        Expect(list.Run(() => indie.Heard("Tofu") && tofu.Heard("Indie"), 5, indie, tofu), "both to hear of each other");

        using var lobby = list.SignIn("Indie");
        Expect(lobby.Heard("OnPlayerAlreadyConnected"), "the lobby to turn a second Indie away");
        foreach (var world in (string[])["Paris", TestList.OwnWorld])
        {
            using var second = list.Knock("Indie", world, indie, tofu);
            Expect(!list.Run(() => second.Heard("LoadGameLevel"), 1, second, indie, tofu), $"no second Indie in {world}");
        }
        Expect(indie.Goodbye == null && list.PlayerIn("Berlin", "Indie") != null, "the first Indie to be still there");

        // The same game again. It was restarted and is still in its own server list.
        using var again = list.Knock("Indie", "Berlin", tofu);
        Expect(!list.Run(() => again.Heard("LoadGameLevel"), 1, again, tofu) || list.PlayerIn("Berlin", "Indie") != null, "at most one Indie");
        list.ExpectNoMistakes();
    }

    [Check("A world only appears in the list once its owner is trusted, and disappears when it is blocked")]
    private static void Approve()
    {
        using var list = new TestList();
        var member = new TestMember(list, "Berlin", takesNewPlayers: true);
        list.Members.Add(member);
        Expect(list.Run(() => list.Home.List!.Waiting.Contains("Berlin"), 10), "the world to wait");
        Expect(list.Log.Any(text => text.Contains("type: allow-world Berlin")), "the owner of the list to be asked");
        Expect(list.Run(() => member.Log.Any(text => text.Contains("has to allow your world first")), 5), "the owner of the world to know");
        Expect(list.PortOf("Berlin"), null, "where the world is before it is allowed");

        Expect(list.Home.List!.SetWorldAllowed("berlin", isAllowed: true), "the world to be connected");
        Expect(list.Run(() => list.PortOf("Berlin") != null, 5), "the world to be in the list");
        using var indie = list.Join("Indie", "Berlin");
        list.PlayerIn("Berlin", "Indie")!.Level = 5;
        list.Run(() => false, 0.2, indie);

        list.Home.List!.SetWorldAllowed("Berlin", isAllowed: false);
        Expect(list.Run(() => indie.Goodbye != null, 5, indie), "the player to be told that the world is gone");
        Expect(list.PortOf("Berlin"), null, "where the world is after it was blocked");
        Expect(!list.Home.List!.Loans.IsAway(TestServer.SteamNumber("Indie")), "the Dwaal to be free");
        list.Join("Indie", TestList.OwnWorld).Dispose();
        list.ExpectNoMistakes();
    }

    [Check("If a world loses its connection, its Dwaals come back as they were, unless they have moved on", IsSlow = true)]
    private static void LoseConnection()
    {
        using var list = new TestList();
        var berlin = list.AddWorld("Berlin");
        var indie = list.Join("Indie", "Berlin");
        var tofu = list.Join("Tofu", "Berlin", indie);
        list.PlayerIn("Berlin", "Indie")!.Level = 9;
        list.PlayerIn("Berlin", "Tofu")!.Level = 9;

        berlin.IsFrozen = true;
        Expect(list.Run(() => indie.Goodbye != null && tofu.Goodbye != null, SilenceTime, indie, tofu), "both to be told that the world is gone");
        indie.Dispose();
        tofu.Dispose();
        Expect(list.CharacterOf("Indie").Level, 1, "the level before the world is back");
        var visitor = list.Join("Tofu", TestList.OwnWorld);
        list.PlayerIn(TestList.OwnWorld, "Tofu")!.Paash = 3;
        list.Leave("Tofu", visitor);

        berlin.IsFrozen = false;
        Expect(list.Run(() => list.CharacterOf("Indie").Level == 9, SilenceTime), "what Indie did in the world to count after all");
        list.Run(() => false, 1);
        Expect((list.CharacterOf("Tofu").Level, list.CharacterOf("Tofu").Paash), (1, 3), "Tofu, who has moved on");
        Expect(list.Run(() => File.ReadAllText(berlin.BorrowedFile).Trim() == "{}", 5), "the world to forget the Dwaals");
        list.Join("Indie", "Berlin").Dispose();
        list.ExpectNoMistakes();
    }

    [Check("If the server of a world crashes, it brings the Dwaals back after its next start")]
    private static void Crash()
    {
        using var list = new TestList();
        var berlin = list.AddWorld("Berlin");
        using var indie = list.Join("Indie", "Berlin");
        list.PlayerIn("Berlin", "Indie")!.Level = 6;
        berlin.Server.World.Dispose(); // Only for the saving. The list does not hear of it any more.
        berlin.Restart(isCrash: true);
        Expect(list.Run(() => list.CharacterOf("Indie").Level == 6, 15), "the last saved state to come back");
        Expect(list.Run(() => list.PortOf("Berlin") != null, 5), "the world to be in the list again");
        list.Join("Indie", "Berlin").Dispose();
        list.ExpectNoMistakes();
    }

    [Check("Stopping a world or the list loses nothing, and worlds find the list again")]
    private static void StopAndStart()
    {
        using var list = new TestList();
        var berlin = list.AddWorld("Berlin");
        var port = list.PortOf("Berlin");
        var indie = list.Join("Indie", "Berlin");
        list.PlayerIn("Berlin", "Indie")!.Level = 5;

        // The other server has to go on meanwhile, as it would on another computer.
        var stop = Task.Run(() => berlin.Restart(isCrash: false));
        Expect(list.Run(() => stop.IsCompleted || list.CharacterOf("Indie").Level == 5, 10, indie), "the Dwaal to come back at once");
        Expect(list.CharacterOf("Indie").Level, 5, "the level after the world has stopped");
        stop.Wait();
        indie.Dispose();
        Expect(list.Run(() => list.PortOf("Berlin") != null, 10), "the world to be there after its restart");

        indie = list.Join("Indie", "Berlin");
        list.PlayerIn("Berlin", "Indie")!.Level = 6;
        list.Restart();
        Expect(list.Run(() => list.PortOf("Berlin") != null, 15, indie), "the world to find the list after that was restarted");
        Expect(list.PortOf("Berlin"), port, "the port of the world");
        Expect(list.Run(() => list.CharacterOf("Indie").Level == 6, 5, indie), "the Dwaal to come back after the restart");
        indie.Dispose();
        list.Join("Indie", "Berlin").Dispose();
        list.ExpectNoMistakes();
    }

    [Check("If the list cannot save, worlds keep the Dwaals until it can", IsSlow = true)]
    private static void SaveListLater()
    {
        using var list = new TestList();
        var berlin = list.AddWorld("Berlin");
        var indie = list.Join("Indie", "Berlin");
        list.PlayerIn("Berlin", "Indie")!.Level = 5;
        var obstacles = new[] { "characters", "loans" }.Select(name => Directory.CreateDirectory(Path.Combine(list.SaveFolder, name + ".json.new"))).ToArray();
        list.Leave("Indie", indie);
        Expect(list.Run(() => list.Log.Any(text => text.Contains("Could not save")), 5), "a line about the trouble");
        using (var second = list.Knock("Indie", "Berlin"))
            Expect(!list.Run(() => second.Heard("LoadGameLevel"), 1, second), "nobody to go anywhere when that cannot be written down");
        Expect(File.ReadAllText(berlin.BorrowedFile).Contains("Indie"), "the world to keep the Dwaal");
        foreach (var obstacle in obstacles)
            obstacle.Delete();
        Expect(list.Run(() => File.ReadAllText(berlin.BorrowedFile).Trim() == "{}", 40), "the world to forget the Dwaal later");
        Expect(File.ReadAllText(Path.Combine(list.SaveFolder, "characters.json")).Contains("\"Level\": 5"), "the Dwaal to be saved");
        list.Join("Indie", "Berlin").Dispose();
    }

    [Check("A message to all tribes reaches the players in all worlds")]
    private static void SendSignal()
    {
        using var list = new TestList();
        list.AddWorld("Berlin");
        list.AddWorld("Paris");
        using var home = list.Join("Indie", TestList.OwnWorld);
        using var berlin = list.Join("Tofu", "Berlin", home);
        using var paris = list.Join("Mole", "Paris", home, berlin);
        Visitor[] all = [home, berlin, paris];

        list.PlayerIn("Berlin", "Tofu")!.Paash = 1;
        berlin.SendToWorld(ChatNumber, "SendGlobal", message => message.Text("Hello from Berlin"));
        Expect(list.Run(() => all.All(visitor => visitor.Heard("Tofu> Hello from Berlin")), 5, all), "everyone to hear Tofu");
        list.PlayerIn(TestList.OwnWorld, "Indie")!.Paash = 1;
        home.SendToWorld(ChatNumber, "SendGlobal", message => message.Text("Hello from home"));
        Expect(list.Run(() => all.All(visitor => visitor.Heard("Indie> Hello from home")), 5, all), "everyone to hear Indie");
        list.Run(() => false, 0.3, all);
        foreach (var visitor in all)
            Expect(visitor.Everything.Split("Tofu> Hello from Berlin").Length - 1, 1, "how often it arrives");
        list.ExpectNoMistakes();
    }

    [Check("A world that takes no new players only shows itself to its own, and blocked players do not see it")]
    private static void CloseWorld()
    {
        using var list = new TestList();
        var berlin = list.AddWorld("Berlin");
        list.Leave("Indie", list.Join("Indie", "Berlin"));
        berlin.Server.SetAllowed("Mole", isAllowed: false);
        list.SignIn("Mole").Dispose();
        list.SignIn("Tofu").Dispose();
        Expect(list.Run(() => list.PortOf("Berlin", "Mole") == null, 5), "Mole not to see the world");
        Expect(list.PortOf("Berlin", "Tofu") != null, "Tofu to see the world");

        var paris = list.AddWorldClosed("Paris");
        Expect(list.PortOf("Paris", "Tofu"), null, "the closed world for Tofu");
        paris.Server.SetAllowed("Tofu", isAllowed: true);
        Expect(list.Run(() => list.PortOf("Paris", "Tofu") != null, 5), "Tofu to see the closed world");

        // Someone who knows the port without being on the list.
        using var mole = new Visitor("127.0.0.1", list.PortOf("Paris", "Tofu")!.Value, "uLink 1.5.6");
        mole.Connect();
        Expect(list.Run(() => mole.IsConnected, 5, mole), "Mole to connect");
        mole.JoinWorld(TestServer.SteamNumber("Mole"));
        Expect(!list.Run(() => mole.Heard("LoadGameLevel"), 1, mole), "Mole not to get in");
        Expect(paris.Log.Any(text => text.Contains("Refused Mole")), "the owner of the world to read about it");
        Expect(list.Run(() => !list.Home.List!.Loans.IsAway(TestServer.SteamNumber("Mole")), 5, mole), "Mole's Dwaal to be free again");

        using var tofu = list.Join("Tofu", "Paris");
        paris.Server.SetAllowed("Tofu", isAllowed: false);
        Expect(list.Run(() => tofu.Goodbye != null, 5, tofu), "Tofu to be sent away by the owner of the world");
        using var indie = list.Join("Indie", "Berlin");
        list.Home.SetAllowed("Indie", isAllowed: false);
        Expect(list.Run(() => indie.Goodbye != null, 5, indie), "Indie to be sent away by the owner of the list");

        // A game that does not ask the lobby again has to get past the same door.
        using var again = list.Knock("Indie", "Berlin");
        Expect(!list.Run(() => again.Heard("LoadGameLevel"), 1, again), "Indie not to get in any more");
        Expect(list.Log.Any(text => text.Contains("Refused Indie, who is blocked")), "the owner of the list to read about it");
        list.ExpectNoMistakes();
    }

    [Check("The owner of the list can make a Dwaal what it was on an earlier day")]
    private static void Restore()
    {
        using var list = new TestList();
        list.AddWorld("Berlin");
        list.Leave("Indie", list.Join("Indie", "Berlin"));
        var folder = Path.Combine(list.SaveFolder, "Daily copies");
        Expect(Directory.GetFiles(folder).Length, 1, "the copies from today");

        // As if that had happened some days ago.
        list.Home.Characters.Save();
        for (var day = 1; day <= 20; day++)
            File.Copy(Path.Combine(list.SaveFolder, "characters.json"), Path.Combine(folder, $"characters 2026-01-{day:00}.json"));
        File.Delete(Directory.GetFiles(folder).Order().Last());
        list.CharacterOf("Indie").Level = 50;
        list.CharacterOf("Indie").Paash = 9;
        list.Restart();
        Expect(list.Run(() => list.PortOf("Berlin") != null, 15), "the world to be there again");
        var days = Directory.GetFiles(folder).Select(Path.GetFileNameWithoutExtension).Order().ToArray();
        Expect(days.Length, 14, "the number of days that are kept");
        Expect(days[0], "characters 2026-01-08", "the oldest day");

        var visitor = list.Join("Indie", "Berlin");
        Expect(list.Home.List!.Restore("Indie", new DateOnly(2026, 1, 9)).Contains("is playing"), "a player to be left alone");
        list.Leave("Indie", visitor);
        Expect(list.Home.List!.Restore("Nobody", new DateOnly(2026, 1, 9)).Contains("There is no Nobody"), "a wrong name to be noticed");
        Expect(list.Home.List!.Restore("Indie", new DateOnly(2026, 1, 1)).Contains("There is no copy"), "a missing day to be noticed");
        Expect(list.Home.List!.Restore("indie", new DateOnly(2026, 1, 9)).Contains("Indie is back"), "Indie to be back");
        Expect((list.CharacterOf("Indie").Level, list.CharacterOf("Indie").Paash), (1, 0), "Indie from that day");
        list.ExpectNoMistakes();
    }

    [Check("With more worlds than the game can show, the lowest one and the one from last time stay")]
    private static void ChooseWorlds()
    {
        using var list = new TestList();
        list.AddWorld("Berlin");
        list.Leave("Indie", list.Join("Indie", "Berlin"));
        var fakes = Enumerable.Range(1, 9).Select(i => list.AddFake($"World {i}")).ToArray();
        Expect(list.Run(() => fakes.All(fake => fake.HasHeard(ListMessage.Welcome)), 10), "all worlds to be welcome");
        foreach (var (i, fake) in fakes.Index())
            fake.Describe(players: 10 + i, height: 5 + i);
        fakes[0].Describe(players: 0, height: 3);
        Expect(list.Run(() => list.Home.List!.Players.Count() == 10 && list.PortOf("World 9") != null, 5), "the worlds to have described themselves");

        var own = new KwaanLobby.WorldOffer("host", 1, new KwaanLobby.WorldDescription("High", 0, 0, 1, 3, 50, 0, string.Empty));
        var offers = list.Home.List!.FindOffers(TestServer.SteamNumber("Indie"), own, "host").Select(offer => offer.Description.Name).ToArray();
        Expect(offers.Length, 7, "the number of worlds");
        Expect(offers.Contains("Berlin"), "the world from last time");
        Expect(string.Join(", ", offers.Where(name => name.StartsWith("World")).Order()), "World 4, World 5, World 6, World 7, World 8, World 9", "the worlds with most players");
        using var lobby = list.SignIn("Indie");
        Expect(list.Run(() => lobby.Heard("World 9") && lobby.Heard("Berlin"), 5, lobby), "the game to get the worlds");
    }

    [Check("A server that uses its address in a private network, such as Tailscale, does not answer anyone else")]
    private static void Protect()
    {
        const string privateAddress = "127.0.0.55"; // It belongs to this computer, like the one that Tailscale would give it.
        const int port = 7990;

        var folder = Directory.CreateTempSubdirectory("kwaan-private").FullName;
        using (var server = new HomeServer(new ServerConfig { Address = privateAddress, Port = port, HasOtherWorlds = true }, folder, (_, _) => { }))
        {
            Expect(Answers(server, privateAddress), "an answer at the address in the settings");
            Expect(!Answers(server, "127.0.0.1"), "no answer at another address of the same computer");
        }
        Directory.Delete(folder, recursive: true);

        static bool Answers(HomeServer server, string address)
        {
            using var visitor = new Visitor("127.0.0.1", port, "uLobby", address);
            visitor.Connect();
            for (var end = Environment.TickCount64 + 1000; Environment.TickCount64 < end && !visitor.IsConnected; Thread.Sleep(1))
            {
                server.Tick();
                visitor.Tick();
            }
            return visitor.IsConnected;
        }
    }
}
