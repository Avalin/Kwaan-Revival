using System.Numerics;
using KwaanGame;
using KwaanNetwork;
using KwaanWorld;
using static WorldTest.Program;

namespace WorldTest;

/// <summary>Items, dirt, maana, buildings and what else lies or stands around.</summary>
internal static class ThingRules
{
    private static Zone Zone => World.Settings.Zones.All.First(zone => zone.Kind == ZoneKind.Ground && zone.Block == BlockKind.None);

    [Rule("A dropped item can be picked up by someone else")]
    private static void DropAndPickUp()
    {
        var test = new TestWorld();
        var (one, other) = (test.Join("One"), test.Join("Other"));
        TestWorld.Give(one, 7, 8);
        TestWorld.MoveTo(one, Zone.Middle());
        test.Send(one, one.Body, "DropItem", message => message.Int32(8).Int32(1));
        Expect(one.Character.Items.SequenceEqual([7]), "only the dropped item to be gone");
        var item = test.All<DroppedItem>().Single();
        test.Send(other, item, "Pickup");
        Expect(other.Character.Items.SequenceEqual([8]), "the other player to have it");
        Expect(!item.IsInWorld, "it to be gone from the world");
    }

    [Rule("A full bag cannot take more")]
    private static void FullBag()
    {
        var test = new TestWorld();
        var player = test.Join(change: character => character.Items.AddRange(Enumerable.Repeat(7, Character.MaximumItems)));
        test.World.Items.Drop(8, Zone.Middle());
        var item = test.All<DroppedItem>().Single();
        test.Send(player, item, "Pickup");
        Expect(item.IsInWorld && player.Character.Items.Count == Character.MaximumItems, "the item to stay");
    }

    [Rule("Items rot, which leaves dirt, and dirt makes others rot faster")]
    private static void Rot()
    {
        var kind = World.Settings.Items.All.First(item => item is { Life: >= 6, Creature: 0 });
        var clean = PhasesUntilGone(0);
        var dirty = PhasesUntilGone(6);
        Expect(clean, kind.Life, "the life of an item on clean ground");
        Expect(dirty < clean, $"less than {clean} phases on dirty ground, not {dirty}");
        Expect(PhasesUntilGone(0, speed: 50), kind.Life * 2, "the life of an item if its owner halves the speed");

        int PhasesUntilGone(int level, int speed = 100)
        {
            var test = new TestWorld(options: new WorldOptions { RotSpeed = speed });
            test.Join();
            test.World.Zones.Add(Zone, level * World.Settings.PollutionPerLevel);
            var before = test.World.Save.Dirt.GetValueOrDefault(Zone.Id);
            test.World.Items.Drop(kind.Id, Zone.Middle());
            var item = test.All<DroppedItem>().Single();
            var phases = 0;
            while (item.IsInWorld)
            {
                test.NextPhase();
                test.Wait(2);
                phases++;
            }
            if (level == 0)
                Expect(test.World.Save.Dirt[Zone.Id], before + 1, "dirt afterwards");
            return phases;
        }
    }

    [Rule("Dirt lies on the ground, also for someone who comes later")]
    private static void DirtOnGround()
    {
        var test = new TestWorld();
        var player = test.Join();
        test.Heard(player);
        test.World.Zones.Add(Zone, World.Settings.PollutionPerLevel);
        foreach (var someone in (Player[])[player, test.Join("Later")])
        {
            var dirt = new MessageReader(test.Heard(someone).Single(call => call.Name == "SynchronizeInteractiveZone").Values);
            Expect(dirt.Int32(), Zone.Id, "zone");
            Expect(dirt.Int32(), 1, "dirt level");
            Expect(dirt.Single(), Zone.X + Zone.Width / 2, "middle of the dirt");
            Expect(dirt.Single(), Zone.Y, "height of the dirt");
        }
    }

    [Rule("The oldest item rots when there are too many in one place")]
    private static void TooManyItems()
    {
        var test = new TestWorld();
        test.Join();
        var most = World.Settings.MaximumItems[0];
        for (var i = 0; i < most + 5; i++)
            test.World.Items.Drop(ItemKind.Stone, Zone.Middle());
        test.Wait(2);
        Expect(test.All<DroppedItem>().Count(item => item.Zone == Zone), most, "items on the ground");
        Expect(test.World.Save.Dirt[Zone.Id], 5, "dirt");
    }

    [Rule("Honey attracts a bee")]
    private static void Attract()
    {
        var test = new TestWorld();
        test.Join();
        test.World.Items.Drop(72, Zone.Middle());
        Expect(test.World.Creatures.Count(3), 0, "bees at first");
        test.Wait(6);
        Expect(test.World.Creatures.Count(3), 1, "bees after a while");
    }

    [Rule("Eating dirt cleans and makes fat, and a bath makes thin again")]
    private static void EatAndBathe()
    {
        var test = new TestWorld();
        var player = test.Join();
        test.World.Zones.Add(Zone, 60);
        TestWorld.MoveTo(player, Zone.Middle());
        test.Send(player, player.Body, "StartPose", message => message.Int32((int)Pose.Eat));
        test.Wait(60);
        Expect(player.Character.Weight, Character.Fat, "weight");
        Expect(player.Body.Pose, Pose.None, "pose");
        Expect(test.World.Save.Dirt[Zone.Id], 60 - Character.Fat, "dirt that is left");
        Expect(player.Character.Level, 1, "level, because the daily deed also needs a bath");

        test.Heard(player);
        var bath = test.All<Bath>().First(bath => bath.IsBuilt);
        test.Send(player, bath, "RequestEntrance");
        Expect(test.Heard(player).Exists(call => call.Name == "EnterShower"), "the player to be let in");
        test.Send(player, bath, "ResetWeight");
        Expect(player.Character.Weight, 0, "weight after the bath");
        Expect(player.Character.Level, 2, "level after the experience from the daily deed");
    }

    [Rule("Every phase fills the world up again, but only to its limits")]
    private static void Refill()
    {
        var test = new TestWorld();
        var player = test.Join();
        for (var i = 0; i < 5; i++)
            test.NextPhase();
        Expect(test.All<Treasure>().Length, World.Settings.Treasures, "chests");
        Expect(test.All<Pixel>().Length, World.Settings.PixelPlaces, "pixels");
        Expect(test.All<MeditationSpot>().Length, World.Settings.MeditationSpots, "places to meditate");
        Expect(test.World.Creatures.Count(World.Settings.SpiderId), World.Settings.Spiders, "spiders");
        Expect(test.All<Crystal>().Length >= World.Settings.MaanaPlaces, "enough crystals");
        var crystals = test.All<Crystal>().Length;

        var maana = test.World.Maana.Amount;
        foreach (var crystal in test.All<Crystal>().Take(20))
            test.Send(player, crystal, "Pickup");
        Expect(test.World.Maana.Amount, maana + 20, "maana");
        Expect(test.All<Crystal>().Length, crystals - 20, "crystals left");
        test.World.Maana.Add(1000);
        test.Send(player, test.All<Crystal>()[0], "Pickup");
        Expect(test.All<Crystal>().Length, crystals - 20, "crystals left when there is enough maana");
    }

    [Rule("A chest gives pixels of every colour, but only once")]
    private static void OpenChest()
    {
        var test = new TestWorld();
        var player = test.Join();
        var chest = test.All<Treasure>()[0];
        test.Send(player, chest, "OpenTreasure");
        test.Send(player, chest, "OpenTreasure");
        Expect(player.Character.Pixels.Take(5).All(amount => amount == 100), "50 more of each");
        test.Wait(2);
        Expect(!chest.IsInWorld, "the chest to be gone");
    }

    [Rule("Collectables do not come back before the next day")]
    private static void Collectables()
    {
        var test = new TestWorld();
        var player = test.Join();
        var all = test.All<Collectable>().Length;
        test.Send(player, test.All<Collectable>()[0], "Pickup");
        test.NextPhase(3);
        Expect(test.World.Save.Collectable, 1, "how many were found");
        Expect(test.All<Collectable>().Length, all - 1, "how many are left");
        var again = new TestWorld(Copy(test.World));
        Expect(again.All<Collectable>().Length, all - 1, "how many are left after a restart");
        test.NextPhase(6 * 12);
        Expect(test.World.Save.Collectable, 0, "how many were found on the new day");
        Expect(test.All<Collectable>().Length, World.Settings.Collectables[test.World.Save.Taaz].Length, "how many there are on the new day");
    }

    [Rule("Players build an altar together and dance on it for maana")]
    private static void BuildAltar()
    {
        var test = new TestWorld();
        var (one, two) = (test.Join("One"), test.Join("Two"));
        var altar = test.All<Altar>().First();
        TestWorld.MoveTo(one, altar.Position);
        for (var slot = 0; slot < altar.Kind.Costs.Length; slot++)
        {
            for (var i = 0; i < altar.Kind.Costs[slot][1] + 3; i++)
            {
                TestWorld.Give(one, altar.Kind.Costs[slot][0]);
                test.Send(one, altar, "UpgradeAdd", message => message.Int32(slot));
                if (i < altar.Kind.Costs[slot][1])
                    Expect(one.Character.Items.Count, 0, "items that are left");
            }
            one.Character.Items.Clear();
        }
        Expect(altar.IsBuilt, "the altar to be built");
        Expect(test.Heard(two).Exists(call => call.Name == "OnComplete"), "everyone to hear of it");

        var before = test.World.Maana.Amount;
        test.Send(one, one.Body, "StartPose", message => message.Int32((int)Pose.Dance));
        test.Wait(61);
        Expect(test.World.Maana.Amount, before + 12, "maana after a minute alone");
        TestWorld.MoveTo(two, altar.Position);
        test.Send(two, two.Body, "StartPose", message => message.Int32((int)Pose.Dance));
        test.Wait(240);
        Expect(test.World.Maana.Amount, before + 50, "maana when the altar is empty");
        while (test.World.Calendar.Phase != Calendar.Night)
            test.NextPhase();
        test.Wait(20);
        Expect(test.World.Maana.Amount > before + 50, "more maana after nightfall");
    }

    [Rule("Some things can only be built during their Taaz")]
    private static void BuildOnTheDay()
    {
        const int snowman = 21;
        const int snowDay = 7;

        var test = new TestWorld();
        var player = test.Join();
        var building = test.All<Construction>().First(construction => construction.Kind.Id == snowman);
        for (var i = 0; i < 2; i++)
        {
            test.World.Save.Taaz = i == 0 ? 1 : snowDay;
            player.Character.Items.Clear();
            TestWorld.Give(player, building.Kind.Costs[0][0]);
            test.Send(player, building, "UpgradeAdd", message => message.Int32(0));
            Expect(player.Character.Items.Count, 1 - i, "items on day " + test.World.Save.Taaz);
        }
    }

    [Rule("The door of a building opens once it is built")]
    private static void BuildDoor()
    {
        const int sauna = 15;

        var test = new TestWorld();
        var player = test.Join();
        var door = World.Settings.Constructions[sauna].Door;
        var place = player.Body.Position;
        test.Send(player, player.Body, "Teleport", message => message.Int32(door));
        Expect(player.Body.Position, place, "the place while there is no sauna");
        test.World.Save.Constructions.First(progress => progress.Id == sauna).Level = 1;
        test.Send(player, player.Body, "Teleport", message => message.Int32(door));
        Expect(player.Body.Position != place, "the player to go inside");
    }

    [Rule("Shared storages work once they are built, and private ones always")]
    private static void Store()
    {
        var test = new TestWorld();
        var player = test.Join(change: character => character.Items.AddRange([7, 8, 10]));
        void Put() => test.Send(player, GameManager.Number, "AddToServerStorage", message => message.Int32(0).Int32(1));

        Put();
        Expect(player.Character.Items.Count, 3, "items before it is built");
        test.World.Save.Constructions.First(progress => progress.Id == 8).Level = 1;
        Put();
        Expect(test.World.Save.Storages[1].SequenceEqual([7]) && player.Character.Items.SequenceEqual([8, 10]), "the item to be stored");
        test.Send(player, GameManager.Number, "RemoveFromServerStorage", message => message.Int32(0).Int32(1));
        Expect(player.Character.Items.SequenceEqual([8, 10, 7]), "the item to be back");

        test.Send(player, player.Body, "AddToHouseStorage", message => message.Int32(1));
        Expect(player.Character.HouseItems.SequenceEqual([12, 24, 98, 10]), "the item to be at home");
        test.Send(player, player.Body, "RemoveFromHouseStorage", message => message.Int32(3));
        Expect(player.Character.Items.SequenceEqual([8, 7, 10]), "the item to be back from home");
    }

    [Rule("A locked door takes its key, and stays shut without one")]
    private static void LockedDoor()
    {
        var test = new TestWorld();
        var player = test.Join();
        var door = World.Settings.Doors.All.First(door => door is { Item: > 0, TakesItem: true });
        var start = player.Body.Position;
        void Enter() => test.Send(player, player.Body, "Teleport", message => message.Int32(door.Id));

        test.Heard(player);
        Enter();
        Expect(player.Body.Position, start, "place without the key");
        Expect(test.Heard(player).Exists(call => call.Name == "AfterTeleport"), "the game to get an answer anyway");
        TestWorld.Give(player, door.Item);
        Enter();
        Expect(player.Body.Position, door.Position, "place with the key");
        Expect(player.Character.Items.Count, 0, "keys that are left");
    }

    [Rule("From Kwaan level 25 on, a chest on the hatch holds a Key Card, and another one follows later")]
    private static void KeyCard()
    {
        Chest[] Stashes(TestWorld test) => [.. test.All<Chest>().Where(chest => chest is not Treasure)];

        var smaller = WorldOfHeight(new WorldOptions().GravityRoomHeight - 1);
        smaller.NextPhase();
        Expect(Stashes(smaller).Length, 0, "chests while Kwaan is smaller");

        var test = WorldOfHeight(new WorldOptions().GravityRoomHeight);
        var player = test.Join(change: character => character.Items.AddRange(Enumerable.Repeat(7, Character.MaximumItems)));
        test.NextPhase(3);
        var first = Stashes(test).Single();
        test.Send(player, first, "OpenTreasure");
        Expect(Stashes(test).Single() != first && !player.Character.Items.Contains(GravityRoom.KeyCard),
            "a new chest for someone whose bag is full");
        player.Character.Items.Clear();
        test.Send(player, Stashes(test).Single(), "OpenTreasure");
        test.Wait(2);
        Expect(player.Character.Items.SequenceEqual([GravityRoom.KeyCard]), "the player to have the card");
        Expect(Stashes(test).Length, 0, "chests right after that");
        test.NextPhase();
        Expect(Stashes(test).Length, 1, "chests in the next phase");
    }

    [Rule("The hatch lets through who rests on it with the Key Card, and nobody else")]
    private static void Hatch()
    {
        var onHatch = new Vector3(7340, -7279, 0);

        var test = WorldOfHeight(new WorldOptions().GravityRoomHeight);
        var player = test.Join();
        Stop(test, player, onHatch);
        test.Wait(5);
        Expect(player.Body.Position, onHatch, "place without the card");
        test.Send(player, test.All<Chest>().Single(chest => chest is not Treasure), "OpenTreasure");
        test.Send(player, player.Body, "MoveTo", message => message.Position(onHatch));
        test.Wait(5);
        Expect(player.Body.Position, onHatch, "place while walking over it");
        test.Heard(player);
        Stop(test, player, onHatch);
        test.Wait(2);
        Expect(player.Body.Position.Y < -7318, "the player to be below the hatch");
        Expect(player.Character.Items.Contains(GravityRoom.KeyCard), "the card to be left for the door");
        Expect(test.Heard(player).Count(call => call.Name == "AfterTeleport"), 1, "times that the game was told");
    }

    [Rule("The door in the pit takes the Key Card, brings the camera along, and later leads back up")]
    private static void PitDoor()
    {
        var atDoor = new Vector3(7309, -8108.5f, 0);
        var room = World.Settings.Doors[GravityRoom.Entrance].Position;

        var test = WorldOfHeight(new WorldOptions().GravityRoomHeight);
        var player = test.Join();
        TestWorld.Give(player, GravityRoom.KeyCard);
        test.Heard(player);
        Stop(test, player, atDoor);
        test.Wait(3);
        Expect(player.Body.Position, room, "place with the card");
        Expect(player.Character.Items.Count, 0, "cards that are left");
        Expect(test.Heard(player).Where(call => call.Name is "AfterTeleport" or "Respawn").Select(call => call.Name)
            .SequenceEqual(["AfterTeleport", "Respawn"]), "the camera to come along after the door");

        test.Send(player, player.Body, "Teleport", message => message.Int32(134));
        Stop(test, player, atDoor);
        test.Wait(3);
        Expect(player.Body.Position, atDoor, "place right after leaving the room");
        test.Wait(6);
        Expect(player.Body.Position, test.All<RespawnBooth>().Single(booth => booth.Id == 12).Exit, "place some time later");
    }

    [Rule("An item opens a gate for a while")]
    private static void Gate()
    {
        var test = new TestWorld();
        var player = test.Join(change: character => character.Items.Add(13));
        var (step, gate) = (Find("Dungeon Door Step"), Find("Dungeon Door"));
        test.Send(player, step, "GiveItem", message => message.Int32(13));
        test.Wait(1);
        Expect(step.IsActive && gate.IsActive, "both to be on");
        Expect(player.Character.Items.Count, 0, "items that are left");
        test.Wait(30);
        Expect(!step.IsActive && !gate.IsActive, "both to be off again");

        Trigger Find(string name)
        {
            var position = World.Settings.Triggers.All.First(kind => kind.Name == name).Position;
            return test.All<Trigger>().First(trigger => trigger.Position == position);
        }
    }

    [Rule("Things that only last a day are gone the next one")]
    private static void DailyBuilding()
    {
        var test = new TestWorld();
        var player = test.Join();
        var fire = test.World.Save.Constructions.First(progress => progress.Id == 26);
        fire.Level = 1;
        test.NextPhase(6 * 12);
        Expect(fire.Level, 0, "level on the next day");
        var heard = test.Heard(player).Select(call => call.Name).ToList();
        Expect(heard.LastIndexOf("SynchronizeGameData") > heard.LastIndexOf("OnDestroyUpgrade"), "the state to come after that");
    }

    [Rule("The whole world survives a restart")]
    private static void Restart()
    {
        var test = new TestWorld();
        test.Join();
        test.World.Zones.Add(Zone, 25);
        test.World.Items.Drop(ItemKind.Stone, Zone.Middle());
        test.World.Creatures.Spawn(World.Settings.Creatures[1], Zone, Zone.Middle(), "Tester");
        test.World.Flowers.Plant(Zone, Zone.Middle());
        test.World.Tree.GrowStars(2);
        test.World.Save.Board[0] = "Hello";
        test.NextPhase();

        var again = new TestWorld(Copy(test.World));
        Expect(again.All<DroppedItem>().Length, test.All<DroppedItem>().Length, "items");
        Expect(again.All<Creature>().Length, test.All<Creature>().Length, "creatures");
        Expect(again.All<Flower>().Length, 1, "flowers");
        Expect(again.All<Fruit>().Length, test.All<Fruit>().Length, "fruit and leaves");
        Expect(again.World.Zones.LevelOf(Zone), 2, "dirt");
        Expect(again.World.Save.Board[0], "Hello", "board");
        Expect(again.World.Save.PhasesSinceStart, test.World.Save.PhasesSinceStart, "phases");
        Expect(again.World.Save.Taaz, test.World.Save.Taaz, "Taaz");
    }

    private static TestWorld WorldOfHeight(int height) =>
        new(new WorldSave { Day = new DateOnly(2027, 3, 10), Height = height, RitualDemands = { new(), new(), new(), new() } });

    /// <summary>What a game sends when the character stops walking or lands.</summary>
    private static void Stop(TestWorld test, Player player, Vector3 place) =>
        test.Send(player, player.Body, "SynchronizePosition", message => message.Position(place));

    /// <summary>What a restart would read, through a real file.</summary>
    internal static WorldSave Copy(World world)
    {
        var path = Directory.CreateTempSubdirectory("kwaan-test").FullName;
        try
        {
            world.PrepareSave();
            var folder = new SaveFolder(path);
            folder.Save("world", world.Save);
            return folder.Load<WorldSave>("world")!;
        }
        finally
        {
            Directory.Delete(path, recursive: true);
        }
    }
}
