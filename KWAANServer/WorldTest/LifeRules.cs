using System.Numerics;
using KwaanGame;
using KwaanNetwork;
using KwaanWorld;
using static WorldTest.Program;

namespace WorldTest;

/// <summary>Creatures, flowers, the tree and rituals.</summary>
internal static class LifeRules
{
    private const int Grub = 1;
    private const int Sheep = 2;
    private const int BabySheep = 23;
    private const int Rabbit = 48;

    /// <summary>Where the ritual takes place.</summary>
    private static readonly Vector3 s_hut = new(3587, 1560, 0);

    private static Zone Zone => World.Settings.Zones.All.First(zone => zone.Kind == ZoneKind.Ground && zone.Block == BlockKind.None);

    [Rule("Summoning takes the recipe and maana, and needs the skill and the right place")]
    private static void Summon()
    {
        var test = new TestWorld();
        var player = test.Join();
        var recipe = World.Settings.Creatures[Grub].Recipe;
        void Try(int creature = Grub) => test.Send(player, player.Body, "SummonCrit", message => message.Int32(creature));

        TestWorld.MoveTo(player, Zone.Middle());
        Try();
        Expect(test.World.Creatures.Count(Grub), 0, "grubs without the recipe");
        TestWorld.Give(player, recipe);
        TestWorld.MoveTo(player, new Vector3(0, 30_000, 0));
        Try();
        Expect(test.World.Creatures.Count(Grub), 0, "grubs in the sky");
        TestWorld.MoveTo(player, Zone.Middle());
        var maana = test.World.Maana.Amount;
        Try();
        Expect(test.World.Creatures.Count(Grub), 1, "grubs");
        Expect(player.Character.Items.Count, 0, "items that are left");
        Expect(test.World.Maana.Amount, maana - World.Settings.SummonPrice, "maana");
        TestWorld.Give(player, World.Settings.Creatures[Sheep].Recipe);
        Try(Sheep);
        Expect(test.World.Creatures.Count(Sheep), 0, "sheep without the skill");
    }

    [Rule("Creatures grow old and die, unless they are healed")]
    private static void Age()
    {
        var test = new TestWorld();
        var player = test.Join();
        var one = Spawn(test, Sheep);
        var other = Spawn(test, Rabbit);
        one.Save.Birth -= one.Kind.Life - 1;
        other.Save.Birth -= other.Kind.Life - 1;
        TestWorld.Give(player, 59);
        test.Send(player, one, "OfferItem", message => message.Int32(0));
        Expect(player.Character.Items.Count, 0, "the smoothie to be gone");
        test.NextPhase();
        Expect(one.IsAlive && !other.IsAlive, "only the healed one to live");
        test.Wait(5);
        Expect(!other.IsInWorld, "the dead one to be gone");
    }

    [Rule("A sick creature can be cured, and an unwanted item stays in the bag")]
    private static void Cure()
    {
        var test = new TestWorld();
        var player = test.Join(change: character => character.Items.AddRange([16, 16]));
        var sheep = Spawn(test, Sheep);
        sheep.Save.IsSick = false;
        test.Send(player, sheep, "OfferItem", message => message.Int32(0));
        Expect(player.Character.Items.Count, 2, "medicine for a healthy one");
        sheep.FallSick();
        test.Send(player, sheep, "OfferItem", message => message.Int32(0));
        Expect(!sheep.Save.IsSick && player.Character.Items.Count == 1, "the medicine to help");
    }

    [Rule("Babies grow up")]
    private static void GrowUp()
    {
        var test = new TestWorld();
        test.Join();
        var baby = Spawn(test, BabySheep);
        test.NextPhase(baby.Find(BehaviourKind.Grow)!.Phases);
        Expect(!baby.IsInWorld, "the baby to be gone");
        Expect(test.World.Creatures.Count(Sheep), 1, "adults");
    }

    [Rule("Two of a kind have a baby after a Queen in Yellow, but not one alone")]
    private static void HaveBaby()
    {
        var test = new TestWorld();
        var player = test.Join(change: character => character.Items.Add(45));
        var sheep = Spawn(test, Sheep);
        test.Send(player, sheep, "OfferItem", message => message.Int32(0));
        Expect(test.World.Creatures.Count(BabySheep), 0, "babies of one alone");
        Spawn(test, Sheep);
        test.Send(player, sheep, "OfferItem", message => message.Int32(0));
        Expect(test.World.Creatures.Count(BabySheep), 1, "babies of two");
    }

    [Rule("Every creature takes the items that the game's settings name, with the promised effect")]
    private static void TakeItems()
    {
        foreach (var kind in World.Settings.Creatures.All.Where(kind => kind.IsConfigured))
        {
            foreach (var behaviour in kind.Behaviours.Where(behaviour => behaviour.Kind == BehaviourKind.React))
            {
                foreach (var zone in World.Settings.Zones.All.Where(zone => (zone.Kind & behaviour.Places) != 0).DistinctBy(zone => zone.Kind))
                {
                    foreach (var item in behaviour.Items)
                        Take(kind, behaviour, zone, item);
                }
            }
        }

        static void Take(CreatureKind kind, Behaviour behaviour, Zone zone, int item)
        {
            var test = new TestWorld();
            var player = test.Join(change: character => character.Items.Add(item));
            var creature = test.World.Creatures.Spawn(kind, zone, zone.Middle(), "Tester");
            var birth = creature.Save.Birth -= 1;
            creature.Save.IsSick = behaviour.Reaction == Reaction.CureDisease;
            var items = test.All<DroppedItem>().Length;
            var what = $"{kind.Name}, {World.Settings.Items[item].Name}, {behaviour.Reaction}";
            test.Send(player, creature, "OfferItem", message => message.Int32(0));
            Expect(player.Character.Items.Count, 0, what + ": items left in the bag");
            switch (behaviour.Reaction)
            {
                case Reaction.Kill:
                    Expect(test.World.Creatures.Count(kind.Id), 0, what);
                    break;
                case Reaction.CureDisease:
                    Expect(!creature.Save.IsSick, what);
                    break;
                case Reaction.Heal1 or Reaction.Heal2:
                    Expect(creature.Save.Birth > birth, what);
                    break;
                case Reaction.Regress when creature.Has(BehaviourKind.Grow):
                    Expect(creature.Save.Birth > birth, what);
                    break;
                case Reaction.Regress:
                    Expect(test.World.Creatures.Count(kind.Relative), 1, what);
                    break;
                case Reaction.TransformItemToItem:
                    test.Wait(behaviour.Delay + 1);
                    Expect(test.All<DroppedItem>().Skip(items).Any(dropped => dropped.Kind.Id == behaviour.ItemInReturn), what);
                    break;
                case Reaction.PlantFlower:
                    test.Wait(behaviour.Delay + 1);
                    Expect(test.All<Flower>().Length, 1, what);
                    break;
                default:
                    Expect(false, what + ": no check for this");
                    break;
            }
        }
    }

    [Rule("A frog that ate enough darkflies blows up and floats")]
    private static void FeedFrog()
    {
        const int frog = 18;
        const int darkfly = 77;
        const int balloon = 82;

        var test = new TestWorld();
        test.Join();
        Spawn(test, frog);
        for (var i = 0; i < 3; i++)
            Spawn(test, darkfly);
        test.Wait(120);
        Expect(test.World.Creatures.Count(darkfly), 0, "darkflies");
        Expect(test.World.Creatures.Count(frog), 1, "frogs that are still hungry");
        Spawn(test, darkfly);
        test.Wait(60);
        Expect(test.World.Creatures.Count(frog), 0, "frogs that are full");
        Expect(test.World.Creatures.Count(balloon), 1, "floating frogs");
    }

    [Rule("Smoothies make a creature sleep, wake it, and make it work faster")]
    private static void SleepAndWake()
    {
        const int molly = 48;
        const int dawn = 44;
        const int special = 46;

        var test = new TestWorld();
        var player = test.Join();
        var grub = Spawn(test, Grub);
        void Offer(int item, bool isTaken)
        {
            player.Character.Items.Clear();
            player.Character.Items.Add(item);
            test.Send(player, grub, "OfferItem", message => message.Int32(0));
            Expect(player.Character.Items.Count, isTaken ? 0 : 1, World.Settings.Items[item].Name);
        }
        Offer(dawn, isTaken: false);
        Offer(molly, isTaken: true);
        Expect(grub.IsAsleep, "a sleeping grub");
        Offer(molly, isTaken: false);
        Offer(dawn, isTaken: true);
        Expect(!grub.IsAsleep, "a grub that is awake");
        Offer(special, isTaken: true);
        Offer(special, isTaken: false);
    }

    [Rule("Creatures work: a grub digs things out, a badger cleans, a mole breaks walls")]
    private static void Work()
    {
        var test = new TestWorld();
        test.Join();
        Spawn(test, Grub);
        test.World.Zones.Add(Zone, 15);
        Spawn(test, 80);
        var wall = test.All<Block>()[0];
        test.World.Creatures.Spawn(World.Settings.Creatures[12], wall.Zone, wall.Zone.Middle(), "Tester");
        var pixels = test.All<Pixel>().Length;
        test.Wait(500);
        Expect(test.All<Pixel>().Length + test.All<DroppedItem>().Length > pixels, "something new on the ground");
        Expect(test.World.Save.Dirt[Zone.Id] < 15, "less dirt");
        var joining = test.Join("Later");
        test.Heard(joining);
        test.Send(joining, wall, "InitializeClient");
        Expect(test.Heard(joining).Single().Numbers[0], 0, "state of the wall");
    }

    [Rule("Enough dirt opens the nest of a Triffid, which eats what lives there")]
    private static void Triffid()
    {
        var test = new TestWorld();
        var player = test.Join();
        var sheep = Spawn(test, Sheep);
        void Report() => test.Send(player, GameManager.Number, "ResetPollutionLevel", message => message.Int32(Zone.Id));

        test.World.Zones.Add(Zone, 39);
        Report();
        Expect(test.World.Creatures.Count(CreatureKind.Triffid), 0, "Triffids too early");
        test.World.Zones.Add(Zone, 1);
        Report();
        Report();
        Expect(test.World.Creatures.Count(CreatureKind.Triffid), 1, "Triffids");
        Expect(test.World.Zones.LevelOf(Zone), 0, "dirt");
        test.NextPhase();
        Expect(!sheep.IsAlive, "the sheep to be eaten");
    }

    [Rule("A rabbit plants a seed, players draw the flower, and it blooms")]
    private static void DrawFlower()
    {
        const int pink = 21;

        var test = new TestWorld();
        var player = test.Join(change: character => character.Items.Add(ItemKind.Seed));
        test.Send(player, Spawn(test, Rabbit), "OfferItem", message => message.Int32(0));
        test.Wait(20);
        var flower = test.All<Flower>().Single();
        void Paint(int x, int y) => test.Send(player, flower, "AddBrik", message => message.Int32(x).Int32(y).Int32(pink));
        void Bloom(string name) => test.Send(player, flower, "Bloom", message => message.Text(name));

        Paint(0, 18);
        Expect(player.Character.Pixels[(int)PixelColour.Pink], 50, "pixels after painting in the air");
        Bloom("Lily");
        Expect(!flower.Save().HasBloomed, "that a flower with only a stem cannot bloom");
        for (var y = 2; y < 19; y++)
        {
            for (var i = 0; i < 4; i++)
                Paint(9, y);
        }
        Expect(player.Character.Pixels[(int)PixelColour.Pink] < 50, "pixels to be used");
        var maana = test.World.Maana.Amount;
        Bloom("Lily");
        Expect(flower.Save() is { HasBloomed: true, Name: "Lily", Creator: "Tester" }, "the flower to bloom");
        Expect(test.World.Maana.Amount, maana - World.Settings.BloomPrice, "maana");
        flower.Save().Life = 1;
        test.NextPhase();
        Expect(!flower.IsInWorld, "it to wither");
    }

    [Rule("Players extend a branch, but not in the air and not without pixels")]
    private static void DrawBranch()
    {
        const int brown = 2;

        var test = new TestWorld();
        var player = test.Join();
        void Paint(int x, int y) => test.Send(player, test.World.Tree, "AddBrik", message => message.Int32(x).Int32(y).Int32(brown));

        Paint(5, 1000);
        Expect(player.Character.Pixels[0], 50, "pixels after painting in the air");
        for (var y = 870; y < 1024 && player.Character.Pixels[0] > 0; y++)
        {
            for (var x = 60; x < 460 && player.Character.Pixels[0] > 0; x++)
                Paint(x, y);
        }

        // Painting where a gift is hidden costs a pixel too, but the cell stays empty at first.
        var painted = test.Heard(player).Count(call => call.Name is "OnBrikAdded" or "OnMarkerShieldChanged");
        Expect(painted, 50, "painted cells");
        Paint(200, 900);
        Expect(!test.Heard(player).Exists(call => call.Name == "OnBrikAdded"), "nothing without pixels");
    }

    [Rule("Branches take the four shades that the tree's editor offers")]
    private static void PaintShades()
    {
        const int darkest = 1;

        var test = new TestWorld();
        var player = test.Join();
        for (var shade = darkest; shade <= PixelType.ShadesPerColour; shade++)
        {
            test.Heard(player);
            for (var x = 128; x < 246; x++)
                test.Send(player, test.World.Tree, "AddBrik", message => message.Int32(x).Int32(930).Int32(shade));
            Expect(test.Heard(player).Exists(call => call.Name == "OnBrikAdded"), shade != darkest, $"painting with shade {shade}");
            player.Character.Pixels[(int)PixelColour.Brown] = 50;
        }
    }

    [Rule("The trunk has no holes in it, however tall Kwaan gets")]
    private static void FillTrunk()
    {
        var drawing = new Drawing(512, 1024);
        StartingTree.Draw(drawing, hasLaunchDayBranches: false);
        for (var y = 0; y <= StartingTree.TrunkTop; y++)
        {
            for (var x = StartingTree.TrunkLeft; x <= StartingTree.TrunkRight; x++)
                Expect(drawing.TypeAt(x, y) != PixelType.None, $"something at {x}, {y}");
        }
    }

    [Rule("A gift comes out of the tree after three tries")]
    private static void OpenGift()
    {
        const int koala = 45;
        const int brown = 2;

        var save = new WorldSave { Day = new DateOnly(2027, 3, 10), RitualDemands = { new(), new(), new(), new() } };
        var plain = new TestWorld(save);
        plain.World.PrepareSave();
        var gift = World.Settings.Gifts.All.First(gift => gift.Kind == "CRIT" && gift.Value == koala);

        // Find a free cell next to a branch by trying.
        var player = plain.Join();
        plain.Heard(player);
        (int X, int Y) free = default;
        for (var y = 940; y < 1024 && free == default; y++)
        {
            for (var x = 60; x < 460 && free == default; x++)
            {
                plain.Send(player, plain.World.Tree, "AddBrik", message => message.Int32(x).Int32(y).Int32(brown));
                if (plain.Heard(player).Exists(call => call.Name == "OnBrikAdded"))
                    free = (x, y);
            }
        }
        var again = ThingRules.Copy(new TestWorld(new WorldSave { Day = new DateOnly(2027, 3, 10), RitualDemands = { new(), new(), new(), new() } }).World);
        again.Tree!.Gifts.Clear();
        again.Tree.Gifts.Add(new HiddenGift(free.X, free.Y, gift.Id, 3));
        again.Fruits.Clear();
        var test = new TestWorld(again);
        player = test.Join();
        for (var i = 1; i <= 3; i++)
        {
            Expect(test.World.Creatures.Count(koala), 0, $"koalas before try {i}");
            test.Send(player, test.World.Tree, "AddBrik", message => message.Int32(free.X).Int32(free.Y).Int32(brown));
        }
        Expect(test.World.Creatures.Count(koala), 1, "koalas");
        Expect(player.Character.Pixels[0], 47, "pixels");
    }

    [Rule("Walls and the easel take a drawing up to their edges, and keep it")]
    private static void PaintWalls()
    {
        const int pink = 24;

        var test = new TestWorld();
        var player = test.Join(change: character => Array.Fill(character.Pixels, 999));
        var paintings = test.All<Painting>();
        Expect(paintings.Length, 5, "paintings");
        foreach (var painting in paintings)
        {
            var (width, height) = SizeOf(painting);
            Expect((width, height) is (40, 20) or (32, 32), "a size that fits the game's picture of it");
            Paint(0, 0);
            Paint(width - 1, height - 1);
            Paint(width, 0);
            Paint(0, height);
            Paint(-1, 0);
            Expect(test.Heard(player).Count(call => call.Name == "OnBrikAdded"), 2, "cells");

            void Paint(int x, int y) => test.Send(player, painting, "AddBrik", message => message.Int32(x).Int32(y).Int32(pink));
        }
        test.World.PrepareSave();

        var later = new TestWorld(test.World.Save);
        var visitor = later.Join();
        foreach (var (painting, old) in later.All<Painting>().Zip(paintings))
            Expect(Look(later, visitor, painting).SequenceEqual(Look(test, player, old)), "the same drawing after a restart");

        (int Width, int Height) SizeOf(Painting painting)
        {
            var size = new MessageReader(Look(test, player, painting));
            return (size.Int32(), size.Int32());
        }

        static byte[] Look(TestWorld world, Player player, Painting painting)
        {
            world.Heard(player);
            world.Send(player, painting, "OnInstantiated");
            return world.Heard(player).Single(call => call.ObjectNumber == painting.Number && call.Name == "Synchronize").Values;
        }
    }

    [Rule("A painted fruit drops items")]
    private static void PaintFruit()
    {
        const int fruit = 1;

        var test = new TestWorld();
        var player = test.Join(change: character => Array.Fill(character.Pixels, 999));
        var kind = World.Settings.Fruits[fruit];
        test.Heard(player);
        for (var y = 1000; y > 880 && !test.All<Fruit>().Any(one => one.Save.Fruit == fruit); y--)
        {
            for (var x = 60; x < 460 && !test.All<Fruit>().Any(one => one.Save.Fruit == fruit); x++)
                test.Send(player, test.World.Tree, "AddFruit", message => message.Int32(x).Int32(y).Int32(fruit));
        }
        var hanging = test.All<Fruit>().Single(one => one.Save.Fruit == fruit);
        Expect(test.World.Maana.Amount, 50 - kind.Cost, "maana");
        foreach (var cell in kind.Cells)
            test.Send(player, hanging, "FillBrik", message => message.Int32(cell[0] % 32).Int32(cell[0] / 32));
        Expect(hanging.Save.IsFull, "the fruit to be finished");
        var before = test.World.Objects.OfType<DroppedItem>().Count(item => item.Kind.Id == kind.Item);
        test.Wait(kind.MaxInterval + 1);
        Expect(test.All<DroppedItem>().Count(item => item.Kind.Id == kind.Item) > before, "something to fall down");
        test.NextPhase(3);
        Expect(!hanging.IsInWorld, "the fruit to be gone after three phases");
    }

    [Rule("A whole day of rituals makes Kwaan happier and taller, and drops Tears")]
    private static void Rituals()
    {
        const int tears = 43;

        var test = new TestWorld();
        var dancers = Enumerable.Range(1, 8).Select(i => test.Join("Dancer " + (char)('A' + i))).ToArray();
        test.NextPhase(6 * 12);
        var save = test.World.Save;
        Expect(save.RitualDemands.Select(step => step.Count).SequenceEqual(World.Settings.RitualSlots), "the usual number of demands");
        Expect(save.Health, 2, "mood after a day without a ritual");

        foreach (var dancer in dancers)
        {
            TestWorld.MoveTo(dancer, s_hut);
            test.Send(dancer, dancer.Body, "StartPose", message => message.Int32((int)Pose.Dance));
        }
        test.Wait(20);
        Expect(save.RitualStep, 0, "steps without creatures");
        for (var step = 0; step < 4; step++)
        {
            foreach (var demand in save.RitualDemands[step])
            {
                if (demand.IsCollectable)
                    save.Collectable = demand.Amount;
                else
                    SpawnWanted(test, demand);
            }
            var wanted = save.RitualDemands[step].Where(demand => !demand.IsCollectable).Select(demand => demand.Id).ToArray();
            test.Wait(12);
            Expect(save.RitualStep, step + 1, "steps");
            Expect(wanted.All(kind => test.World.Creatures.Count(kind) == 0), "the creatures to be offered");
        }
        Expect((save.Health, save.Height), (3, 1), "mood and height");
        Expect(test.All<Fruit>().Count(leaf => leaf.Save.Fruit == FruitKind.LeafStar) > 0, "leaves with Tears");
        test.Wait(600);
        Expect(test.All<DroppedItem>().Any(item => item.Kind.Id == tears), "Tears on the ground");
        test.NextPhase(6 * 24);
        Expect(save.RitualStep, 0, "steps on the next day");
        Expect(save.Health, 3, "mood after a day with a ritual");
        Expect(!test.Mistakes.Any(), string.Join("\n", test.Mistakes.Take(1)));
    }

    [Rule("Every day without the first step makes Kwaan sadder, and doing it saves him even when he looks dead")]
    private static void Neglect()
    {
        var test = new TestWorld();
        test.NextPhase(6 * 12);
        Expect(test.World.Save.Health, 2, "mood after a day on which nobody came");
        test.NextPhase(6 * 24 * 4);
        Expect(test.World.Save.Health, 0, "mood after many such days");

        var save = ThingRules.Copy(test.World);
        save.Height = 7;
        test = new TestWorld(save);
        var dancers = Enumerable.Range(1, 4).Select(i => test.Join("Dancer " + (char)('A' + i))).ToArray();
        test.NextPhase(6 * 12);
        Expect((test.World.Save.Health, test.World.Save.Height), (0, 7), "mood and height of a dead Kwaan the next day");
        foreach (var dancer in dancers)
        {
            TestWorld.MoveTo(dancer, s_hut);
            test.Send(dancer, dancer.Body, "StartPose", message => message.Int32((int)Pose.Dance));
        }
        foreach (var demand in test.World.Save.RitualDemands[0])
            SpawnWanted(test, demand);
        test.Wait(12);
        Expect((test.World.Save.RitualStep, test.World.Save.Health), (1, 1), "steps and mood");
        test.NextPhase(6 * 24);
        Expect(test.World.Save.Health, 1, "mood after a day with the first step");
    }

    [Rule("Kwaan also misses the days on which the server was off, but not in a new world")]
    private static void DaysOff()
    {
        var noon = new DateTime(2027, 3, 10, 12, 25, 0, DateTimeKind.Utc);
        Expect(After(new WorldSave(), days: 0), 3, "mood in a new world");
        Expect(After(Saved(step: 0), days: 0), 3, "mood after a restart on the same day");
        Expect(After(Saved(step: 0), days: 2), 1, "mood after two days without the first step");
        Expect(After(Saved(step: 1), days: 2), 2, "mood after one day with it and one without");
        Expect(After(Saved(step: 1), days: 1), 3, "mood after one day with it");
        Expect(After(Saved(step: 0), days: 100), 0, "mood after a long time");
        Expect(After(Saved(step: 0), days: -3), 3, "mood after the clock was set back");
        Expect(After(Saved(step: 1), days: -3), 3, "mood after a day with the first step and a clock that was set back");

        int After(WorldSave save, int days) => new TestWorld(save, noon.AddDays(days)).World.Save.Health;

        WorldSave Saved(int step) =>
            new() { Day = DateOnly.FromDateTime(noon), RitualDemands = { new(), new(), new(), new() }, RitualStep = step };
    }

    [Rule("The owner of the server decides how fast Kwaan gets sadder, and whether days off count")]
    private static void Forgiveness()
    {
        var noon = new DateTime(2027, 3, 10, 12, 25, 0, DateTimeKind.Utc);
        Expect(MoodAfter(6, new WorldOptions { DaysUntilSadder = 3 }), 1, "mood after six days, if it takes three to get sadder");
        Expect(MoodAfter(5, new WorldOptions { DaysUntilSadder = 3 }), 2, "mood after five days, if it takes three to get sadder");
        Expect(MoodAfter(100, new WorldOptions { DaysUntilSadder = 0 }), 3, "mood of a Kwaan who never gets sadder");
        Expect(MoodAfter(100, new WorldOptions { CountsDaysOff = false }), 2, "mood after 100 days, if only the one with the server running counts");

        // Days that did not make a difference yet are remembered, until someone does the first step.
        var threeDays = new WorldOptions { DaysUntilSadder = 3 };
        var save = ThingRules.Copy(new TestWorld(Saved(), noon.AddDays(2), threeDays).World);
        Expect((save.Health, save.MissedDays), (3, 2), "mood and missed days");
        save.RitualStep = 1;
        save = new TestWorld(save, noon.AddDays(3), threeDays).World.Save;
        Expect((save.Health, save.MissedDays), (3, 0), "mood and missed days after the first step");

        int MoodAfter(int days, WorldOptions options) => new TestWorld(Saved(), noon.AddDays(days), options).World.Save.Health;

        WorldSave Saved() => new() { Day = DateOnly.FromDateTime(noon), RitualDemands = { new(), new(), new(), new() } };
    }

    [Rule("A world only ends if its owner wants that, and after a whole day on which Kwaan already looked dead")]
    private static void End()
    {
        var test = new TestWorld(options: new WorldOptions { StartsOverWhenDead = true });
        test.NextPhase(6 * 12 + 6 * 24 * 2);
        Expect((test.World.Save.Health, test.World.HasEnded), (0, false), "mood, and whether the world has ended, on the first day like that");
        test.NextPhase(6 * 24);
        Expect(test.World.HasEnded, "the world to end on the day after it");

        test = new TestWorld();
        test.NextPhase(6 * 24 * 6);
        Expect((test.World.Save.Health, test.World.HasEnded), (0, false), "mood, and whether the world has ended, if its owner did not ask for it");
    }

    [Rule("One player and hired dancers are enough for the first step")]
    private static void HireDancers()
    {
        var test = new TestWorld();
        var player = test.Join();
        test.NextPhase(6 * 12);
        foreach (var demand in test.World.Save.RitualDemands[0])
            SpawnWanted(test, demand);
        for (var i = 0; i < 5; i++)
        {
            test.World.Maana.Add(1000);
            test.Use(player, 28, "BuyDancer");
        }
        Expect(test.World.Maana.Amount, World.Settings.MaximumMaana, "that nobody pays for more than three");
        TestWorld.MoveTo(player, s_hut);
        test.Wait(15);
        Expect(test.World.Save.RitualStep, 0, "steps while nobody dances");
        TestWorld.MoveTo(player, s_hut with { X = s_hut.X + 200 });
        test.Send(player, player.Body, "StartPose", message => message.Int32((int)Pose.Dance));
        test.Wait(15);
        Expect(test.World.Save.RitualStep, 0, "steps while the player dances somewhere else");
        TestWorld.MoveTo(player, s_hut);
        test.Wait(12);
        Expect(test.World.Save.RitualStep, 1, "steps");
    }

    [Rule("One player can do the third step only if the owner of the server allows it")]
    private static void DanceAlone()
    {
        var test = new TestWorld(options: new WorldOptions { CanDanceAlone = true });
        var player = test.Join();
        test.NextPhase(6 * 12);
        test.World.Save.RitualStep = 2;
        test.World.Save.RitualDemands[2].Clear();
        for (var i = 0; i < 10; i++)
        {
            test.World.Maana.Add(1000);
            test.Use(player, 28, "BuyDancer");
        }
        TestWorld.MoveTo(player, s_hut);
        test.Send(player, player.Body, "StartPose", message => message.Int32((int)Pose.Dance));
        test.Wait(15);
        Expect(test.World.Save.RitualStep, 3, "steps with seven hired dancers and one player");
    }

    [Rule("The third step needs two players, however many dancers are hired")]
    private static void DanceTogether()
    {
        var test = new TestWorld();
        var (one, two) = (test.Join("One"), test.Join("Two"));
        test.NextPhase(6 * 12);
        test.World.Save.RitualStep = 2;
        test.World.Save.RitualDemands[2].Clear();
        for (var i = 0; i < 10; i++)
        {
            test.World.Maana.Add(1000);
            test.Use(one, 28, "BuyDancer");
        }
        Dance(one);
        test.Wait(15);
        Expect(test.World.Save.RitualStep, 2, "steps with six hired dancers and one player");
        Dance(two);
        test.Wait(12);
        Expect(test.World.Save.RitualStep, 3, "steps with eight dancers, two of them players");

        void Dance(Player player)
        {
            TestWorld.MoveTo(player, s_hut);
            test.Send(player, player.Body, "StartPose", message => message.Int32((int)Pose.Dance));
        }
    }

    [Rule("Kwaan only asks for creatures that fit his height")]
    private static void AskForLittle()
    {
        var test = new TestWorld();
        for (var day = 0; day < 20; day++)
        {
            test.NextPhase(6 * 24);
            foreach (var demand in test.World.Save.RitualDemands.SelectMany(step => step).Where(demand => !demand.IsCollectable))
            {
                var kind = World.Settings.Creatures[demand.Id];
                Expect(kind.RitualHeight, 0, "height for " + kind.Name);
                Expect(demand.Amount, kind.RitualMinimum, "amount of " + kind.Name);
            }
        }
    }

    [Rule("Leaves and twigs fall from Kwaan while someone is there")]
    private static void FallFromTree()
    {
        var test = new TestWorld();
        test.Wait(600);
        Expect(Fallen().Length, 0, "things that fell without anyone there");
        var player = test.Join();
        test.Wait(570);
        var fallen = Fallen();
        Expect(fallen.Length is >= 4 and <= 12, $"some things on the ground after a while, not {fallen.Length}");
        test.Send(player, fallen[0], "Pickup");
        Expect(player.Character.Items.SequenceEqual([fallen[0].Kind.Id]), "to have one of them");
        test.Wait(3600);
        Expect(Fallen().Length <= 12, "that they do not pile up");

        // Chance decides which one falls next.
        var kinds = new HashSet<int>();
        for (var i = 0; i < 20 && kinds.Count < 2; i++)
        {
            foreach (var item in Fallen())
            {
                kinds.Add(item.Kind.Id);
                item.Remove();
            }
            test.Wait(240);
        }
        Expect(kinds.Count, 2, "kinds of things that fell");

        DroppedItem[] Fallen() => [.. test.All<DroppedItem>().Where(item => item.Kind.Id is ItemKind.Leaf or ItemKind.Twig)];
    }

    [Rule("Snow lies on the ground during its Taaz, and melts")]
    private static void Snow()
    {
        const int snowDay = 7;

        var test = new TestWorld();
        test.NextPhase();
        Expect(Lying(), 0, "snow on another day");
        test.World.Save.Taaz = snowDay;
        test.NextPhase();
        Expect(Lying(), 20, "snow");
        var player = test.Join();
        test.Send(player, test.All<Item>().First(item => item.Kind.Id == ItemKind.Snow), "Pickup");
        Expect(player.Character.Items.SequenceEqual([ItemKind.Snow]), "to have some of it");
        test.NextPhase();
        Expect(Lying(), 20, "snow after more has fallen");
        test.NextPhase(6 * 24);
        Expect(Lying(), 0, "snow the next day");

        int Lying() => test.All<Item>().Count(item => item.Kind.Id == ItemKind.Snow);
    }

    [Rule("There is never more than one Turtle")]
    private static void OnlyOne()
    {
        const int turtle = 14;

        var test = new TestWorld();
        var zone = World.Settings.Zones[23];
        var kind = World.Settings.Creatures[turtle];
        var first = test.World.Creatures.Spawn(kind, zone, zone.RandomPlace(new Random(1)), "Tester");
        var second = test.World.Creatures.Spawn(kind, zone, zone.RandomPlace(new Random(1)), "Tester");
        Expect((first.IsAlive, second.IsAlive), (false, true), "the first and the second to live");
    }

    /// <summary>Not all of them can live in a meadow.</summary>
    private static void SpawnWanted(TestWorld test, RitualDemand demand)
    {
        var kind = World.Settings.Creatures[demand.Id];
        var zone = World.Settings.Zones.All.First(zone =>
            !kind.Behaviours.Any(behaviour => behaviour.Kind == BehaviourKind.WrongPlace && (behaviour.Places & zone.Kind) != 0));
        for (var i = 0; i < demand.Amount; i++)
            test.World.Creatures.Spawn(kind, zone, zone.Middle(), "Tester");
    }

    private static Creature Spawn(TestWorld test, int kind) =>
        test.World.Creatures.Spawn(World.Settings.Creatures[kind], Zone, Zone.Middle(), "Tester");
}
