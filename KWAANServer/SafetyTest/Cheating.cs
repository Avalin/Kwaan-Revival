using KwaanGame;
using KwaanList;
using KwaanNetwork;
using static SafetyTest.Program;

namespace SafetyTest;

/// <summary>What the owner of a world could try if they changed their server's program, and what strangers could do to a list.</summary>
internal static class Cheating
{
    [Check("A world never sees the Steam numbers or the addresses of its players")]
    private static void HidePlayers()
    {
        const string address = "127.45.67.89";

        using var list = new TestList();
        var spy = AddWelcome(list, "Spy");
        list.SignIn("Indie").Dispose();
        using var game = Connect(list, spy, "Indie", address);
        var packets = spy.Heard.Where(message => message.Kind == ListMessage.Packet).ToArray();
        Expect(packets.Length > 1, "the world to get the packets");
        var number = System.Text.Encoding.UTF8.GetBytes(TestServer.SteamNumber("Indie"));
        Expect(packets.All(packet => packet.Values.AsSpan().IndexOf(number) < 0), "no Steam number in the packets");
        Expect(packets.All(packet => packet.Values.AsSpan().IndexOf((byte[])[127, 45, 67, 89]) < 0), "no address in the packets");
        Expect(packets.All(packet => packet.Values[0] is >= 240 and < 248), "an address that does not exist");

        var other = AddWelcome(list, "Other");
        using var second = Connect(list, other, "Indie", address);
        Expect(AliasIn(spy), AliasIn(other), "what the player is called in both worlds");
        var stranger = new TestList();
        var third = AddWelcome(stranger, "Spy");
        stranger.SignIn("Indie").Dispose();
        using var elsewhere = Connect(stranger, third, "Indie", address);
        Expect(AliasIn(spy) != AliasIn(third), "another name in another list");
        stranger.Dispose();
    }

    [Check("A world cannot take or change Dwaals that it has no right to")]
    private static void StealDwaals()
    {
        using var list = new TestList();
        var thief = AddWelcome(list, "Thief");
        list.SignIn("Indie").Dispose();
        using var game = Connect(list, thief, "Indie");
        var alias = AliasIn(thief);
        thief.Send(ListMessage.Borrow, message => message.Text(TestServer.SteamNumber("Indie")));
        thief.Send(ListMessage.Borrow, message => message.Text("player-0123456789abcdef0123456789abcdef"));
        Expect(list.Run(() => thief.Heard.Count(message => message.Kind == ListMessage.Decline) == 2, 5, game), "only the right name to work");

        thief.Send(ListMessage.Borrow, message => message.Text(alias));
        Expect(list.Run(() => thief.HasHeard(ListMessage.Lend), 5, game), "the Dwaal of a connected player");
        var values = new MessageReader(thief.Heard.First(message => message.Kind == ListMessage.Lend).Values);
        values.Text();
        var loan = values.Int64();
        var original = values.Rest().ToArray();
        Expect(CharacterCopy.Read(original).Name, "Indie", "the name");

        // Impossible states of the right Dwaal.
        Action<Character>[] changes =
        [
            character => character.Level = 51, character => character.Level = 0, character => character.Xp = -1, character => character.Paash = 11,
            character => character.Zazen = 1000, character => character.Weight = 16, character => character.Pixels[0] = 10_000, character => character.Hat = 5,
            character => character.Items.Add(9999), character => character.Items.AddRange(Enumerable.Repeat(1, 19)), character => character.Skills.Add(500),
            character => character.Skills.Add(character.Skills[0]), character => character.HouseItems.AddRange(Enumerable.Repeat(1, 5000)),
            character => character.Addons.Clear(), character => character.Addons[0].Level = 99, character => character.Addons[0].Slots[0] = -5,
            character => character.CompletedMysteries.Add(-1), character => character.SideQuests.Add(null!), character => character.Mysteries.Add(null!),
        ];
        foreach (var (index, change) in changes.Index())
        {
            var character = CharacterCopy.Read(original);
            change(character);
            var bytes = CharacterCopy.Write(character);
            Expect(IsRefused(bytes), $"impossible state {index} to be noticed");
            thief.Send(ListMessage.Keep, message => message.Text(alias).Int64(loan).Bytes(bytes));
            list.Run(() => false, 0.05, game);
            Expect(CharacterCopy.Write(list.CharacterOf("Indie")).AsSpan().SequenceEqual(original), $"impossible state {index} not to count");
        }
        var renamed = Character.CreateNew("Tofu");
        renamed.Level = 40;
        foreach (var bytes in (byte[][])[CharacterCopy.Write(renamed), [], "null"u8.ToArray(), "{}"u8.ToArray(), "[1,2"u8.ToArray(), new byte[50_000]])
            thief.Send(ListMessage.Keep, message => message.Text(alias).Int64(loan).Bytes(bytes));

        // A possible state with a wrong number or for someone else.
        var better = CharacterCopy.Read(original);
        better.Level = 40;
        thief.Send(ListMessage.Keep, message => message.Text(alias).Int64(loan + 1).Bytes(CharacterCopy.Write(better)));
        thief.Send(ListMessage.GiveBack, message => message.Text("player-0123456789abcdef0123456789abcdef").Int64(loan).Bytes(CharacterCopy.Write(better)));
        Expect(list.Run(() => thief.HasHeard(ListMessage.Received), 5, game), "the list to have read all that");
        Expect(list.CharacterOf("Indie").Level, 1, "the level");
        Expect(list.CharacterOf("Indie").Name, "Indie", "the name");
        Expect(list.Home.Characters.All.Count, 1, "the number of Dwaals");

        // What is possible counts, because a world that is in the list is trusted.
        thief.Send(ListMessage.Keep, message => message.Text(alias).Int64(loan).Bytes(CharacterCopy.Write(better)));
        Expect(list.Run(() => list.CharacterOf("Indie").Level == 40, 5, game), "a possible state to count");

        // The world does not give the Dwaal back. The player goes away, and is free soon.
        game.Dispose();
        thief.Send(ListMessage.Borrow, message => message.Text(alias));
        Expect(list.Run(() => !list.Home.List!.Loans.IsAway(TestServer.SteamNumber("Indie")), 45), "the Dwaal to be free without the world's help");
        var visitor = list.Join("Indie", TestList.OwnWorld);
        list.PlayerIn(TestList.OwnWorld, "Indie")!.Level = 41;
        list.Leave("Indie", visitor);
        thief.Send(ListMessage.GiveBack, message => message.Text(alias).Int64(loan).Bytes(CharacterCopy.Write(better)));
        list.Run(() => false, 0.5);
        Expect(list.CharacterOf("Indie").Level, 41, "the level after the old world came back too late");
        list.ExpectNoMistakes();
    }

    [Check("Nobody can use the name of someone else's world")]
    private static void StealName()
    {
        using var list = new TestList();
        list.AddWorld("Berlin");
        var thief = list.AddFake("berlin");
        Expect(list.Run(() => thief.Refusal != null, 5), "someone with another key to be refused");
        Expect(thief.Refusal!.Contains("forget-world"), "a hint for the real owner after a loss of files");
        var second = list.AddFake("HOME");
        Expect(list.Run(() => second.Refusal != null, 5), "the name of the list's own world to be refused");
        var liar = new FakeWorld(list.Port, "Paris") { SignsWrongly = true };
        list.Fakes.Add(liar);
        list.Home.List!.SetWorldAllowed("Paris", isAllowed: true);
        Expect(list.Run(() => liar.Refusal != null, 5), "a wrong signature to be refused");
        Expect(list.PortOf("Paris"), null, "where the liar's world is");
        Expect(list.PortOf("Berlin") != null, "the real world to be still there");
        foreach (var name in (string[])["", " Paris", "#Paris", "Paris blocked", "Pa\nris", new('a', 31)])
        {
            var fake = list.AddFake(name, isAllowed: false);
            Expect(!list.Run(() => fake.HasHeard(ListMessage.Question), 0.3), $"\"{name}\" not to work as a name");
        }

        // The owner has lost their files and comes with a new key.
        Expect(list.Home.List!.ForgetWorld("Berlin"), "the world to be known");
        list.Home.List!.SetWorldAllowed("Berlin", isAllowed: true);
        var again = list.AddFake("Berlin");
        Expect(list.Run(() => again.HasHeard(ListMessage.Welcome), 5), "the same name with a new key");
        list.ExpectNoMistakes();
    }

    [Check("Impossible things that a world says do not reach the players or stop the list")]
    private static void SayNonsense()
    {
        using var list = new TestList();
        var berlin = list.AddWorld("Berlin");
        using var player = list.Join("Indie", "Berlin");
        var fake = AddWelcome(list, "Fake");
        fake.Describe(text: "Right");
        Expect(list.Run(() => list.PortOf("Fake") != null, 5, player), "a possible description to count");
        fake.Describe(players: -1);
        fake.Describe(health: 5);
        fake.Describe(health: -1);
        fake.Describe(taaz: 11);
        fake.Describe(taaz: 0);
        fake.Describe(height: -1);
        fake.Describe(timeZone: int.MaxValue);
        fake.Describe(ritualStep: 9);
        fake.Describe(text: "Too long " + new string('x', 5000) + "\0\u0007");

        var random = new Random(1);
        for (var i = 0; i < 3000; i++)
        {
            var junk = new byte[random.Next(1, 60)];
            random.NextBytes(junk);
            junk[0] = (byte)random.Next(20);
            fake.SendBytes(junk);
        }

        // Some of that may have been a message to all worlds by chance. The next one only counts a moment later.
        list.Run(() => false, 1.5, player);
        for (var i = 0; i < 100; i++)
            fake.Send(ListMessage.Signal, message => message.Text($"Flood {i}!"));
        fake.Send(ListMessage.Signal, message => message.Text(new string('x', 5000)));
        fake.Send(ListMessage.Signal, message => message.Text("Two\nlines"));
        Expect(list.Run(() => player.Heard("Flood"), 10, player), "the first message to arrive");
        list.Run(() => false, 0.5, player);
        Expect(player.Everything.Split("Flood").Length - 1 <= 3, "most of a flood to be ignored");
        Expect(!player.Heard("Two\nlines") && !player.Heard("xxxxx"), "no impossible messages");
        var offer = list.Home.List!.FindOffers("x", null, "host").First(offer => offer.Description.Name == "Fake").Description;
        Expect((offer.Players, offer.KwaanHealth, offer.TaazId), (0, 3, 1), "the last possible description");
        Expect(offer.Text.Length <= 300 && !offer.Text.Any(char.IsControl), "a short text");
        Expect(player.Goodbye == null && list.PlayerIn("Berlin", "Indie") != null && berlin.Log.Count > 0, "the player to be still there");
        list.ExpectNoMistakes();
    }

    [Check("Junk and floods at the port of a world do not disturb its players")]
    private static void AttackRelay()
    {
        using var list = new TestList();
        list.AddWorld("Berlin");
        using var player = list.Join("Indie", "Berlin");
        var port = list.PortOf("Berlin")!.Value;

        var random = new Random(1);
        var senders = Enumerable.Range(1, 20).SelectMany(i => new[] { new Visitor($"127.0.3.{i}", port, "uLink 1.5.6"), new Visitor($"127.0.3.{i}", list.Port, "Kwaan list 1") }).ToArray();
        foreach (var sender in senders)
            sender.Connect();
        for (var i = 0; i < 10_000; i++)
        {
            var packet = new byte[random.Next(3) == 0 ? random.Next(1, 1500) : random.Next(1, 60)];
            random.NextBytes(packet);
            if (random.Next(2) == 0)
                packet[0] = (byte)(random.Next(2) == 0 ? 7 : 1 | 17 << 3);
            random.GetItems(senders, 1)[0].SendRaw(packet);
            if (i % 100 == 0)
                list.Run(() => true, 1, player);
        }

        // More games than a world has room for. They do not say who they are.
        var crowd = Enumerable.Range(1, 250).Select(i => new Visitor($"127.0.{4 + i / 200}.{i % 200 + 1}", port, "uLink 1.5.6") { AnswersHandshake = false }).ToArray();
        foreach (var visitor in crowd)
        {
            visitor.Connect();
            list.Run(() => true, 1, player);
        }
        list.Run(() => false, 1, player);

        // Someone without a connection gets nothing back that is larger than what they send.
        using var stranger = new Visitor("127.0.9.9", port, "something else");
        stranger.Connect();
        list.Run(() => false, 0.3, stranger, player);
        Expect(stranger.BytesReceived <= stranger.BytesSent, "no flood towards someone with a faked address");

        Expect(player.Goodbye == null && list.PlayerIn("Berlin", "Indie") != null, "the player to be still there");
        using var newcomer = list.Join("Newcomer", "Berlin", player);
        list.ExpectNoMistakes();
        foreach (var visitor in senders.Concat(crowd))
            visitor.Dispose();
    }

    private static bool IsRefused(byte[] character)
    {
        try
        {
            CharacterCopy.Read(character);
            return false;
        }
        catch (InvalidDataException)
        {
            return true;
        }
    }

    private static FakeWorld AddWelcome(TestList list, string name)
    {
        var fake = list.AddFake(name);
        Expect(list.Run(() => fake.HasHeard(ListMessage.Welcome), 5), $"{name} to be welcome");
        fake.Describe();
        Expect(list.Run(() => list.PortOf(name) != null, 5), $"{name} to be in the list");
        return fake;
    }

    /// <summary>Lets a game ask to join. A fake world does not answer, so the game says everything at once here.</summary>
    private static Visitor Connect(TestList list, FakeWorld world, string player, string address = "127.0.0.1")
    {
        var game = new Visitor(address, list.PortOf(world.Name)!.Value, "uLink 1.5.6");
        var before = world.Heard.Count;
        game.Connect();
        game.JoinWorld(TestServer.SteamNumber(player));
        Expect(list.Run(() => world.Heard.Skip(before).Count(message => message.Kind == ListMessage.Packet) >= 2, 5, game), $"{player} to reach {world.Name}");
        return game;
    }

    private static string AliasIn(FakeWorld world)
    {
        foreach (var (kind, values) in world.Heard)
        {
            var text = System.Text.Encoding.Latin1.GetString(values);
            var start = text.IndexOf("player-", StringComparison.Ordinal);
            if (kind == ListMessage.Packet && start >= 0)
                return text.Substring(start, "player-".Length + 32);
        }
        throw new InvalidOperationException("Expected: a name for the player");
    }
}
