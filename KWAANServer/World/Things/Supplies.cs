using KwaanGame;

namespace KwaanWorld;

/// <summary>What lies around for everyone and comes back: crystals, coins, pixels, chests and so on.</summary>
internal sealed class Supplies
{
    // Guess. A creature digs out single ones.
    private const int PixelsInOnePlace = 10;

    // The wiki says that snow lies on the ground on this day. How much is a guess: enough for all snowmen by the evening.
    private const int SnowDay = 7;
    private const int SnowPlaces = 20;

    private readonly World m_world;
    private readonly Action[] m_refills;
    private readonly Action m_refillSnow;
    private readonly ItemSpot[] m_itemSpots = [.. World.Settings.ItemPlaces.Select(place => new ItemSpot(place))];

    internal Supplies(World world)
    {
        m_world = world;
        var settings = World.Settings;
        m_refills =
        [
            Supply(settings.Maana, settings.MaanaPlaces, group => group.Select(place => new Crystal(world, place.Position))),
            Supply(settings.Paash, settings.PaashPlaces, group => group.Select(place => new Coin(world, place))),
            Supply(settings.Pixels, settings.PixelPlaces,
                place => [new Pixel(world, place, world.Random.Pick(Enum.GetValues<PixelColour>()), PixelsInOnePlace)]),
            Supply(settings.TreasurePlaces, settings.Treasures, place => [new Treasure(world, place)]),
            Supply(settings.MeditationPlaces.All, settings.MeditationSpots, place => [new MeditationSpot(world, place.Position)]),
            Supply(Caves, settings.Stones, zone => [new Rubble(world, zone, zone.RandomPlace(world.Random))]),
        ];
        m_refillSnow = Supply(settings.Zones.All.Where(zone => zone.Kind == ZoneKind.Ground), SnowPlaces,
            zone => [new Item(world, settings.Items[ItemKind.Snow], zone.RandomPlace(world.Random))]);
        PlaceCollectables();
    }

    private static Zone[] Caves => [.. World.Settings.Zones.All.Where(zone => zone.Kind == ZoneKind.Underground)];

    /// <summary>Replaces what was taken. Runs in every phase.</summary>
    internal void Refill()
    {
        foreach (var refill in m_refills)
            refill();
        if (m_world.Save.Taaz == SnowDay)
            m_refillSnow();
        GrowItems();

        var missing = World.Settings.Spiders - m_world.Creatures.Count(World.Settings.SpiderId);
        foreach (var cave in m_world.Random.PickSeveral(Caves, missing))
            m_world.Creatures.Spawn(World.Settings.Creatures[World.Settings.SpiderId], cave, cave.RandomPlace(m_world.Random), string.Empty);
    }

    /// <summary>The new Taaz has other collectables. The wiki says that they do not come back during the day.</summary>
    internal void StartDay()
    {
        m_world.Save.Collectable = 0;
        m_world.Save.TakenCollectables.Clear();
        foreach (var collectable in m_world.Objects.OfType<Collectable>().ToArray())
            collectable.Remove();
        foreach (var snow in m_world.Objects.OfType<Item>().Where(item => item.Kind.Id == ItemKind.Snow).ToArray())
            snow.Remove();
        PlaceCollectables();
    }

    private void PlaceCollectables()
    {
        var places = World.Settings.Collectables.GetValueOrDefault(m_world.Save.Taaz, []);
        for (var i = 0; i < places.Length; i++)
        {
            if (!m_world.Save.TakenCollectables.Contains(i))
                m_world.Add(new Collectable(m_world, i, places[i]));
        }
    }

    /// <summary>Returns what fills up empty places until enough are taken.</summary>
    private Action Supply<TPlace>(IEnumerable<TPlace> places, int wanted, Func<TPlace, IEnumerable<WorldObject>> create)
    {
        var all = places.Select(place => (Place: place, Things: new List<WorldObject>())).ToArray();
        return () =>
        {
            foreach (var (_, things) in all)
                things.RemoveAll(thing => !thing.IsInWorld);
            var empty = all.Where(place => place.Things.Count == 0).ToArray();
            foreach (var (place, things) in m_world.Random.PickSeveral(empty, wanted - (all.Length - empty.Length)))
                things.AddRange(create(place).Select(m_world.Add));
        };
    }

    private void GrowItems()
    {
        foreach (var spot in m_itemSpots)
        {
            if (spot.Item is { IsInWorld: true })
                continue;
            if (spot.Item != null)
            {
                // Someone took it since the last phase began.
                spot.Item = null;
                spot.ReturnsAt = m_world.Save.PhasesSinceStart + (int)spot.Place.Timer - 1;
            }
            if (m_world.Save.PhasesSinceStart >= spot.ReturnsAt && World.Settings.Items.Find(spot.Place.Item) is { } kind)
                spot.Item = m_world.Add(new Item(m_world, kind, spot.Place.Position));
        }
    }

    /// <summary>Where an item grows, such as algae in a cave. It does not rot, and comes back some phases after it was taken.</summary>
    private sealed class ItemSpot(ItemPlace place)
    {
        internal ItemPlace Place => place;

        internal Item? Item { get; set; }

        internal int ReturnsAt { get; set; }
    }
}
