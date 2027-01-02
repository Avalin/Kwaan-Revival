using System.Numerics;
using KwaanGame;
using KwaanNetwork;
using KwaanWorld;
using static WorldTest.Program;

namespace WorldTest;

/// <summary>Quests, shops, and what players do with each other.</summary>
internal static class PlayerRules
{
    [Rule("Who dies comes back above the ground at that place's booth, for one maana")]
    private static void Die()
    {
        var test = new TestWorld();
        var player = test.Join();
        var maana = test.World.Maana.Amount;
        foreach (var place in World.Settings.Respawns.All)
        {
            test.Heard(player);
            test.Send(player, player.Body, "Kill", message => message.Int32(place.Id));
            Expect(player.Body.Position.X, place.Position.X, $"side of place {place.Id}");
            Expect(player.Body.Position.Y > place.Position.Y + 5, $"the player to stand on the ground of place {place.Id}");
            Expect(test.Heard(player).Count(call => call.Name == "Respawn"), 2, "characters and booths that were told");
        }
        Expect(test.World.Maana.Amount, maana - World.Settings.Respawns.All.Length, "maana");
    }

    [Rule("Others see someone swing, and only the steps in between may get lost")]
    private static void Swing()
    {
        var test = new TestWorld();
        var player = test.Join();
        var other = test.Join("Other");
        test.Heard(player);
        test.Heard(other);
        var place = player.Body.Position + new Vector3(10, 20, 0);
        test.Send(player, player.Body, "AttachOok", message => message.Position(place));
        test.Send(player, player.Body, "MoveOok", message => message.Position(place).Position(Vector3.UnitX).Position(place));
        test.Send(player, player.Body, "DettachOok", message => message.Position(place).Position(Vector3.UnitX));
        test.Send(player, player.Body, "MoveTo", message => message.Position(place).Position(Vector3.UnitX));
        var heard = test.Heard(other);
        Expect(string.Join(' ', heard.Select(call => call.Name)), "AttachOok MoveOok DettachOok MoveTo", "what the other one hears");
        Expect(heard.Single(call => call.MayGetLost).Name, "MoveOok", "the call that may get lost");
        Expect(test.Heard(player).Count, 0, "what the player hears about it");
        Expect(player.Body.Position, place, "the place");
    }

    [Rule("The introduction leads through both stories to that of the Taaz")]
    private static void Introduction()
    {
        var test = new TestWorld();
        var player = test.Join(change: character => character.CompletedMysteries.Clear());
        Expect(player.Body.Position, World.Settings.Mysteries[0].Spawn!.Value, "the starting place");

        Explore(101);
        Speak(43);
        Explore(103);
        Explore(105); // Not yet.
        Explore(104);
        Explore(105);
        for (var i = 0; i < 10; i++)
            Report(QuestType.CollectCustom, 0);
        Expect(test.World.Quests.CurrentQuest(player.Character), 107, "quest");
        var heard = test.Heard(player);
        Expect(heard.FindLastIndex(call => call.Name == "SynchronizePlayerData") < heard.FindLastIndex(call => call.Name == "MainQuestFinish"),
            "the game to know the next quest first");
        Explore(107);
        Explore(10001);
        Speak(11);
        test.World.Quests.Progress(player, QuestType.FillIdea, 1);
        test.World.Quests.Progress(player, QuestType.CritSummon, 1);
        Speak(45);
        Expect(player.Character.CompletedMysteries.SequenceEqual([0, 1000]), "both to be completed");
        Expect(test.World.Quests.StoryOf(player.Character)!.Id, World.Settings.Taaz[test.World.Save.Taaz].Mystery, "story");
        Expect(player.Character.Level > 1, "a higher level");

        void Explore(int quest) => Report(QuestType.Exploration, quest);
        void Report(QuestType type, int data) =>
            test.Send(player, GameManager.Number, "ProgressQuest", message => message.Int32((int)type).Int32(data));
        void Speak(int npc) => test.Send(player, test.Npc(npc), "OnDialogClosed");
    }

    [Rule("A new player gets from nothing to a first grub without help")]
    private static void FirstGrub()
    {
        const int grub = 1;
        const int apple = 1;

        var test = new TestWorld();
        var player = test.Join();
        Expect(player.Character.Items.Count, 0, "items");
        for (var cell = 0; !Hangs() && cell < 512 * 160; cell++)
            test.Send(player, test.World.Tree, "AddFruit", message => message.Int32(cell % 512).Int32(864 + cell / 512).Int32(apple));

        var fruit = test.All<Fruit>().Single(fruit => fruit.Save.Fruit == apple);
        foreach (var cell in World.Settings.Fruits[apple].Cells)
            test.Send(player, fruit, "FillBrik", message => message.Int32(cell[0] % FruitKind.Size).Int32(cell[0] / FruitKind.Size));
        Expect(fruit.Save.IsFull, "enough pixels for an apple");
        for (var minute = 0; minute < 20 && player.Character.Items.Count < 2; minute++)
        {
            test.Wait(60);
            foreach (var wanted in World.Settings.Creatures[grub].Recipe.Except(player.Character.Items).ToArray())
            {
                if (test.All<DroppedItem>().FirstOrDefault(item => item.Kind.Id == wanted) is { } item)
                    test.Send(player, item, "Pickup");
            }
        }
        var meadow = World.Settings.Zones[16];
        TestWorld.MoveTo(player, new Vector3(meadow.Centre, 0));
        test.Send(player, player.Body, "SummonCrit", message => message.Int32(grub));
        Expect(test.World.Creatures.Count(grub), 1, "grubs");

        bool Hangs() => test.All<Fruit>().Any(fruit => fruit.Save.Fruit == apple);
    }

    [Rule("A character does something else during a story")]
    private static void Scenario()
    {
        var test = new TestWorld();
        var player = test.Join(change: character => character.CompletedMysteries.Remove(1000));
        Expect(Ask(45), 45, "Koo during the introduction");
        Expect(Ask(5), -1, "someone who has no part in it");
        player.Character.CompletedMysteries.Add(1000);
        Expect(Ask(45), -1, "Koo afterwards");

        int Ask(int npc)
        {
            test.Heard(player);
            test.Send(player, test.Npc(npc), "EvaluateInteraction");
            return test.Heard(player).Single(call => call.Name == "SetInteraction").Numbers[0];
        }
    }

    [Rule("A quest from a character counts, pays once, and ends in time")]
    private static void SideQuest()
    {
        const int drawing = 1;
        const int needed = 50;

        var test = new TestWorld();
        var player = test.Join();
        void Accept(int quest) => test.Use(player, 37, "AcceptQuest", quest);

        Accept(20);
        Expect(player.Character.SideQuests.Count, 0, "quests that are too hard");
        Accept(drawing);
        Accept(drawing);
        Expect(player.Character.SideQuests.Count, 1, "quests");
        test.World.Quests.Progress(player, QuestType.DrawPixel, amount: needed - 1);
        Expect(player.Character.SideQuests.Count, 1, "quests before the last pixel");
        test.World.Quests.Progress(player, QuestType.DrawPixel);
        Expect(player.Character.SideQuests.Count, 0, "quests after the last pixel");
        Expect(player.Character.Level, 2, "level");

        test.NextPhase();
        Accept(drawing);
        test.NextPhase(6);
        test.Wait(1);
        Expect(player.Character.SideQuests.Count, 0, "quests when the time is over");
        Expect(player.Character.Level, 2, "level without a reward");
    }

    [Rule("Everyone gets the same offer, which changes with the phase")]
    private static void QuestSeeds()
    {
        var test = new TestWorld();
        var (one, other) = (test.Join("One"), test.Join("Other"));
        var first = Seed(one);
        Expect(Seed(other), first, "the other player's number");
        test.NextPhase();
        Expect(Seed(one) != first, "another number in the next phase");

        int Seed(Player player)
        {
            test.Heard(player);
            test.Use(player, 37, "RequestSeed");
            return test.Heard(player).Single(call => call.Name == "OnSeedUpdated").Numbers[0];
        }
    }

    [Rule("Shops sell and buy for maana")]
    private static void Trade()
    {
        var test = new TestWorld();
        var player = test.Join();
        test.Heard(player);
        test.Use(player, 30, "UpdateShop");
        var goods = test.Heard(player).Single(call => call.Name == "OnShopUpdated").Numbers;
        Expect(goods.Length, 1 + 2 * goods[0], "numbers");
        test.Use(player, 30, "BuyItem", 1);
        test.Use(player, 30, "BuyItem", 99);
        Expect(player.Character.Items.SequenceEqual([goods[2]]), "the second thing");
        Expect(test.World.Maana.Amount, 50 - goods[goods[0] + 2], "maana after buying");
        test.World.Maana.TrySpend(test.World.Maana.Amount);
        test.Use(player, 30, "BuyItem", 1);
        Expect(player.Character.Items.Count, 1, "items without maana to pay for more");
        test.World.Maana.Add(50);
        while (player.HasRoomForItem)
            TestWorld.Give(player, goods[2]);
        test.Use(player, 30, "BuyItem", 1);
        Expect(test.World.Maana.Amount, 50, "maana with a full bag");

        test.Use(player, 5, "UpdateShop");
        var wanted = test.Heard(player).Single(call => call.Name == "OnShopUpdated").Numbers;
        player.Character.Items.Clear();
        test.Use(player, 5, "SoldItem", 0);
        TestWorld.Give(player, wanted[1]);
        var maana = test.World.Maana.Amount;
        test.Use(player, 5, "SoldItem", 0);
        Expect(player.Character.Items.Count, 0, "items that are left");
        Expect(test.World.Maana.Amount, maana + wanted[wanted[0] + 1], "maana after selling");
    }

    [Rule("Smoothies, potions, swaps and ingots")]
    private static void Craft()
    {
        var test = new TestWorld();
        var player = test.Join(change: character => character.Items.AddRange([7, 54, 21, 26]));
        test.Use(player, 19, "CraftItem", 3, 1, 2);
        Expect(player.Character.Items.SequenceEqual([7, 59]), "a good smoothie");
        test.Use(player, 19, "CraftItem", 0, 0, 0);
        Expect(player.Character.Items.Count, 2, "items after using the same place twice");
        test.Use(player, 19, "CraftItem", 0, 1);
        Expect(player.Character.Items.SequenceEqual([49]), "a bad smoothie");
        player.Character.Items.Clear();
        TestWorld.Give(player, 26, 26, 26, 21);
        test.Use(player, 24, "TradeItems");
        Expect(player.Character.Items.SequenceEqual([26, 26, 26, 54]), "Javier's swap");
        test.Use(player, 2, "CraftItem", 0, 1, 3);
        Expect(player.Character.Items.Count, 4, "items after a potion that does not exist");
        test.Use(player, 2, "CraftItem", 0, 1, 2);
        Expect(player.Character.Items.SequenceEqual([54, 16]), "medicine");

        player.Character.Pixels[1] = 300;
        test.Use(player, 41, "BuyIngot", 1);
        Expect((player.Character.Pixels[1], player.Character.Items[^1]), (50, 110), "pixels and ingot");
        test.Use(player, 41, "SellIngot", 1);
        Expect((player.Character.Pixels[1], player.Character.Items.Count), (250, 2), "pixels and items");
    }

    [Rule("Items make the storage at home bigger")]
    private static void Furniture()
    {
        var test = new TestWorld();
        var player = test.Join();
        var costs = World.Settings.Addons[Addon.Storage].Levels[0];
        for (var slot = 0; slot < costs.Length; slot++)
        {
            for (var i = 0; i < costs[slot][1]; i++)
            {
                TestWorld.Give(player, costs[slot][0]);
                test.Use(player, 45, "AddItem", slot, Addon.Storage);
            }
        }
        Expect(player.Character.MaximumHouseItems, 24, "places");
        Expect(player.Character.Items.Count, 0, "items that are left");
    }

    [Rule("Only one player at a time writes on the board")]
    private static void WriteOnBoard()
    {
        var test = new TestWorld();
        var (one, other) = (test.Join("One"), test.Join("Other"));
        test.Use(one, 14, "EnterBoard");
        test.Use(other, 14, "EnterBoard");
        test.Use(one, 14, "StartEditingBoard");
        test.Use(other, 14, "StartEditingBoard");
        Write(other, "No");
        Expect(test.World.Save.Board[0], "", "the board");
        Write(one, "Yes");
        Expect(test.World.Save.Board[0], "Yes", "the board");
        Expect(test.Heard(other).Count(call => call.Name is "OnBoardUpdated" or "BeginEdit" or "StopEdit"), 4, "news for the other player");

        // Accounts are secret. The game may write if the writer's name is empty.
        test.Use(one, 14, "StartEditingBoard");
        Expect(WriterFor(one), "", "the writer's name for the writer");
        Expect(WriterFor(other), "someone else", "the writer's name for everyone else");

        string WriterFor(Player player) => new MessageReader(test.Heard(player).Last(call => call.Name == "BeginEdit").Values).Text();

        void Write(Player player, string text) => test.Send(player, test.Npc(14), "SendInteractionCommand",
            message => message.Text("UpdateBoardMessages").Int32(-1).Text(text).Text("").Text(""));
    }

    [Rule("Meditating next to the stones makes calm, and time takes it away")]
    private static void Meditate()
    {
        var test = new TestWorld();
        var player = test.Join();
        void Sit() => test.Send(player, player.Body, "StartPose", message => message.Int32((int)Pose.Meditate));

        TestWorld.MoveTo(player, new Vector3(0, 30_000, 0));
        Sit();
        test.Wait(120);
        Expect(player.Character.Zazen, 0, "calm far away");
        test.Send(player, player.Body, "StopPose");
        TestWorld.MoveTo(player, test.All<MeditationSpot>()[0].Position);
        Sit();
        test.Wait(121);
        Expect(player.Character.Zazen >= 2, "calm");
        test.Send(player, player.Body, "StopPose");
        var calm = player.Character.Zazen;
        test.NextPhase();
        Expect(player.Character.Zazen, calm, "calm in the same phase");
        test.NextPhase();
        Expect(player.Character.Zazen, calm - 1, "calm a phase later");
    }

    [Rule("Skills need their price and the skill before")]
    private static void Learn()
    {
        var test = new TestWorld();
        var player = test.Join(change: character => character.SkillPoints = 1);
        var skill = World.Settings.Skills.All.First(skill => skill.Parent == 0 && skill.Id != 0 && skill.Price == 1);
        var later = World.Settings.Skills.All.First(other => other.Parent == skill.Id);
        void Buy(int id) => test.Send(player, player.Body, "BuySkill", message => message.Int32(id));

        Buy(later.Id);
        Expect(player.Character.Skills.Count, 1, "skills");
        Buy(skill.Id);
        Expect((player.Character.Skills.Count, player.Character.SkillPoints), (2, 0), "skills and points");
        Buy(later.Id);
        Expect(player.Character.Skills.Count, 2, "skills without points");
    }

    [Rule("Chat reaches everyone, and shouting costs a coin")]
    private static void Talk()
    {
        var test = new TestWorld();
        var player = test.Join(change: character => character.Paash = 1);
        var other = test.Join("Other");
        test.Send(player, Chat.Number, "Send", message => message.Text("Hello"));
        test.Send(player, Chat.Number, "Send", message => message.Text("  "));
        Expect(test.Heard(other).Count(call => call.Name == "Receive"), 1, "messages");
        for (var i = 0; i < 2; i++)
            test.Send(player, Chat.Number, "SendGlobal", message => message.Text("HELLO"));
        Expect(test.Heard(other).Count(call => call.Name == "ReceiveGlobal"), 1, "shouts for one coin");
        Expect(player.Character.Paash, 0, "coins");
    }

    [Rule("The story of every Taaz can be played to its end")]
    private static void PlayStories()
    {
        foreach (var taaz in World.Settings.Taaz.All)
        {
            var test = new TestWorld(new WorldSave { Taaz = taaz.Id, Day = new DateOnly(2027, 3, 10), RitualDemands = { new(), new(), new(), new() } });
            var player = test.Join();
            var story = World.Settings.Mysteries.Find(taaz.Mystery)!;
            foreach (var id in story.Quests)
            {
                Expect(test.World.Quests.CurrentQuest(player.Character), id, "part of " + story.Name);
                var quest = World.Settings.Quests[id];
                switch (quest.Kind)
                {
                    case QuestType.SpeakNpc:
                        test.Send(player, test.Npc(quest.Parameters[0]), "OnDialogClosed");
                        break;
                    case QuestType.Exploration:
                        test.Send(player, GameManager.Number, "ProgressQuest", message => message.Int32((int)quest.Kind).Int32(id));
                        break;
                    case QuestType.GiveNpcItem:
                        GiveToCharacter(test, player, quest.Parameters[0], quest.Parameters[1]);
                        break;
                    case QuestType.GiveCritItem:
                        var zone = World.Settings.Zones.All.First(zone => zone.Kind == ZoneKind.Tree);
                        var place = zone.RandomPlace(new Random(1));
                        var creature = test.World.Creatures.Spawn(World.Settings.Creatures[quest.Parameters[0]], zone, place, "Tester");
                        TestWorld.Give(player, quest.Parameters[1]);
                        test.Send(player, creature, "OfferItem", message => message.Int32(0));
                        break;
                    default:
                        throw new InvalidOperationException("No way to do quest " + id);
                }
            }
            Expect(player.Character.CompletedMysteries.Contains(story.Id), "the end of " + story.Name);
        }

        static void GiveToCharacter(TestWorld test, Player player, int npc, int item)
        {
            test.Heard(player);
            test.Send(player, test.Npc(npc), "EvaluateInteraction");
            var number = test.Heard(player).Single(call => call.Name == "SetInteraction").Numbers[0];
            void Offer() => test.Send(player, test.Npc(npc), "SendInteractionCommand", message => message.Text("GiveItems").Int32(number));

            TestWorld.Give(player, ItemKind.Leaf);
            Offer();
            Expect(player.Character.Items.Count, 1, "items while the right one is missing");
            TestWorld.Give(player, item);
            Offer();
            Expect(player.Character.Items.SequenceEqual([ItemKind.Leaf]), "only the gift to be taken");
        }
    }

    [Rule("Hats are bought, worn and seen by others")]
    private static void WearHat()
    {
        var test = new TestWorld();
        var player = test.Join(change: character => (character.Level, character.SkillPoints) = (50, 100));
        var other = test.Join("Other");
        var hat = World.Settings.Hats.All.First(hat => hat.Id != 0);
        void Wear(int id) => test.Send(player, player.Body, "ChangeCustomization", message => message.Int32(id).Flag(true));

        Wear(hat.Id);
        Expect(player.Character.Hat, 0, "a hat that is not there");
        Expect(player.Character.Hats.SequenceEqual([0]), "only the plain leaf to begin with");
        test.Send(player, player.Body, "BuyCustomization", message => message.Int32(hat.Id));
        Expect(player.Character.SkillPoints, 100 - hat.Price, "points");
        Expect(player.Character.Hat, hat.Id, "hat");
        Expect(test.Heard(other).Exists(call => call.Name == "Synchronize" && call.ObjectNumber == player.Body.Number), "others to see it");
        Wear(0);
        Expect(player.Character.Hat, 0, "no hat");
    }

    [Rule("Nothing breaks when four players do anything at all for days")]
    private static void AnythingGoes()
    {
        const int actions = 60_000;

        var random = new Random(1);
        var test = new TestWorld();
        var players = new List<Player>();
        string[] names =
        [
            "OnInstantiated", "Pickup", "OpenTreasure", "OfferItem", "AddBrik", "EraseBrik", "AddFruit", "FillBrik", "UpgradeAdd", "InitializeClient",
            "TradeItems", "RequestEntrance", "ChangeState", "ResetWeight", "GiveItem",
            "OnClientTrigger", "EvaluateInteraction", "OnDialogClosed", "StartPose", "StopPose", "ToggleTweenAlpha", "Teleport", "Kill", "SummonCrit",
            "DropItem", "AddToHouseStorage", "RemoveFromHouseStorage", "BuySkill", "BuyCustomization", "ChangeCustomization", "AddToServerStorage",
            "RemoveFromServerStorage", "ResetPollutionLevel", "ProgressQuest",
        ];
        string[] commands =
        [
            "UpdateShop", "BuyItem", "SoldItem", "InitializeClient", "TradeItems", "CraftItem", "BuyIngot", "SellIngot", "BuyDancer", "AddItem",
            "GiveItems", "RequestSeed", "AcceptQuest", "EnterBoard", "StartEditingBoard", "StopEditingBoard", "MoveQuantumObject",
        ];
        for (var i = 0; i < actions; i++)
        {
            if (players.Count < 4)
                players.Add(test.Join("Player" + i));
            var player = random.Pick(players);
            if (random.Chance(0.001))
            {
                test.World.Leave(player);
                players.Remove(player);
                continue;
            }
            if (random.Chance(0.05))
                TestWorld.Give(player, random.Pick(World.Settings.Items.All).Id);
            if (player.Character.Items.Count > Character.MaximumItems)
                player.Character.Items.RemoveRange(Character.MaximumItems, player.Character.Items.Count - Character.MaximumItems);
            if (random.Chance(0.3))
                TestWorld.MoveTo(player, random.Pick(World.Settings.Zones.All).RandomPlace(random));
            var to = random.Chance(0.4) ? player.Body : random.Pick(test.World.Objects);
            if (to is Npc npc && random.Chance(0.7))
                test.Use(player, npc.Id, random.Pick(commands), Number(), Number(), Number());
            else
                test.Send(player, random.Chance(0.1) ? GameManager.Number : to.Number, random.Pick(names), Values);
            if (random.Chance(0.02))
                test.Wait(random.Next(10));
            if (random.Chance(0.01))
                test.NextPhase();
        }
        Expect(!test.Mistakes.Any(), string.Join("\n", test.Mistakes.Take(3)));
        Expect(test.World.Objects.Count < 2000, $"a reasonable number of objects, not {test.World.Objects.Count}");
        var again = new TestWorld(ThingRules.Copy(test.World));
        Expect(again.All<Creature>().Length >= test.All<Creature>().Length, "the creatures to survive a restart");

        int Number() => random.Next(4) switch { 0 => random.Next(4), 1 => random.Next(-2, 30), 2 => random.Next(120), _ => random.Next(1000) };

        void Values(MessageWriter writer)
        {
            for (var i = 0; i < 6; i++)
                writer.Int32(Number());
        }
    }
}
