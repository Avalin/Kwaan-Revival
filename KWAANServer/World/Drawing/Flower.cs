using KwaanGame;
using KwaanNetwork;

namespace KwaanWorld;

/// <summary>A flower that players draw on its stem. While they do, they find butterflies.</summary>
internal sealed class Flower : PaintedObject
{
    // The editor shows this many cells at once, and for a flower it cannot be moved.
    private const int Size = 19;

    // Guesses: how many butterflies hide in a flower, and what water does for it.
    private const int GiftCount = 2;
    private const int LifeFromWater = 36;

    private const int MinNameLength = 2;
    private const int MaxNameLength = 20;
    private const int PixelsBeforeBloom = 10;

    private readonly FlowerSave m_save;
    private readonly HiddenGifts m_gifts;

    private Flower(World world, FlowerSave save, Drawing drawing, List<HiddenGift> gifts) : base(world, ObjectNames.Flower, save.Position, drawing)
    {
        m_save = save;
        m_gifts = new HiddenGifts(world, gifts, "FLOWER");
        Zone = World.Settings.Zones[save.Zone];
    }

    internal Zone Zone { get; }

    internal static Flower Plant(World world, FlowerSave save)
    {
        const int green = 11;
        const int middle = Size / 2;

        // Cells can only be painted next to others, so the stem must reach into the drawing.
        var drawing = new Drawing(Size, Size);
        drawing.Paint(middle, 0, green);
        drawing.Paint(middle, 1, green);

        var flower = new Flower(world, save, drawing, []);
        while (flower.m_gifts.Count < GiftCount)
            flower.m_gifts.Hide(world.Random.Next(1, Size - 1), world.Random.Next(middle / 2, Size - 1));
        return flower;
    }

    internal static Flower Load(World world, FlowerSave save) =>
        new(world, save, new Drawing(Size, Size, save.Drawing!.Cells), save.Drawing.Gifts);

    internal FlowerSave Save()
    {
        m_save.Drawing = new DrawingSave { Cells = Drawing.Compress(), Gifts = m_gifts.All };
        return m_save;
    }

    public override void Receive(Player player, string name, MessageReader values)
    {
        switch (name)
        {
            case "OnInstantiated":
                Call(player, "Synchronize", WriteState);
                break;
            case "AddBrik" when !m_save.HasBloomed:
                Paint(player, values.Int32(), values.Int32(), values.Int32());
                break;
            case "Bloom":
                Bloom(player, values.Text());
                break;
            case "OfferItem":
                Water(player, values.Int32());
                break;
            case "AddBrik":
                break;
            default:
                World.LogUnknown(this, name);
                break;
        }
    }

    internal override void StartPhase()
    {
        if (World.Save.PhasesSinceStart - m_save.Birth >= m_save.Life)
            Remove();
    }

    protected override void WriteData(MessageWriter writer) =>
        writer.Int32(m_save.Shape).Int32(m_save.Zone).Text(m_save.Creator).Text(m_save.Name);

    /// <summary>Only on or next to what is there, corners included.</summary>
    protected override bool CanPaint(int x, int y)
    {
        for (var i = -1; i <= 1; i++)
        {
            for (var j = -1; j <= 1; j++)
            {
                if (Drawing.TypeAt(x + i, y + j) != PixelType.None)
                    return true;
            }
        }
        return false;
    }

    protected override void AfterPainting(Player player, int x, int y)
    {
        if (m_gifts.At(x, y) is not { } gift)
            return;

        // The game lets a player paint a cell with a gift like any other, but the gift only comes out after a few times.
        gift = m_gifts.Hit(gift);
        CallEveryone("OnMarkerShieldChanged", message => message.Int32(x).Int32(y).Int32(gift.Shield));
        if (gift.Shield > 0)
        {
            Drawing.Paint(x, y, PixelType.None);
            CallEveryone("OnBrikAdded", message => message.Int32(x).Int32(y).Int32(PixelType.None));
        }
        else if (m_gifts.Open(player, gift) is { } butterfly)
        {
            World.Creatures.SetFree(player, butterfly, Zone, Position);
        }
    }

    private void WriteState(MessageWriter writer)
    {
        Drawing.Write(writer);
        writer.Int32(m_save.Birth).Int32(m_save.Life).Flag(m_save.HasBloomed);
        if (m_save.HasBloomed)
            writer.Text(m_save.Creator).Text(m_save.Name);
        else
            m_gifts.Write(writer);
    }

    private void Bloom(Player player, string name)
    {
        if (m_save.HasBloomed || name.Length is < MinNameLength or > MaxNameLength || !name.All(letter => char.IsAsciiLetter(letter) || letter is '-' or '_'))
            return;
        if (Drawing.PaintedCells <= PixelsBeforeBloom || !World.Maana.TrySpend(World.Settings.BloomPrice))
            return;
        m_save.HasBloomed = true;
        m_save.Creator = player.Character.Name;
        m_save.Name = name;
        m_gifts.Clear();
        World.Log($"{player} made the flower \"{name}\"");
        CallEveryone("OnBloom", message => message.Text(m_save.Creator).Text(name));
    }

    private void Water(Player player, int slot)
    {
        var isWater = player.ItemAt(slot) == ItemKind.BottleOfWater;
        player.Body.ShowGift(isWater);
        if (!isWater)
            return;
        player.RemoveItemAt(slot);
        m_save.Life += LifeFromWater;
        CallEveryone("Heal", message => message.Int32(m_save.Life));
    }
}

internal sealed class Flowers(World world)
{
    private const int Shapes = 3;

    // Guess: how much ground each needs.
    private const float Space = 14;

    internal void Start()
    {
        foreach (var save in world.Save.Flowers.Where(save => save.Drawing != null && World.Settings.Zones.Find(save.Zone) != null).ToArray())
            world.Add(Flower.Load(world, save));
    }

    internal void Save(WorldSave save)
    {
        save.Flowers.Clear();
        save.Flowers.AddRange(world.Objects.OfType<Flower>().Select(flower => flower.Save()));
    }

    internal bool HasRoomIn(Zone zone) => FreePlaces(zone).Any();

    /// <summary>A rabbit puts a seed into the ground, as near as there is room.</summary>
    internal void Plant(Zone zone, System.Numerics.Vector3 position)
    {
        if (!HasRoomIn(zone))
            return;
        var x = FreePlaces(zone).MinBy(place => Math.Abs(place - position.X));
        world.Add(Flower.Plant(world, new FlowerSave
        {
            Shape = world.Random.Next(1, Shapes + 1),
            Zone = zone.Id,
            Position = new System.Numerics.Vector3(x, zone.Centre.Y, 1),
            Birth = world.Save.PhasesSinceStart,
            Life = World.Settings.FlowerLife,
        }));
    }

    private IEnumerable<float> FreePlaces(Zone zone)
    {
        var taken = world.Objects.OfType<Flower>().Where(flower => flower.Zone == zone).Select(flower => flower.Position.X).ToArray();
        for (var x = zone.X + Space / 2; x < zone.X + zone.Width; x += Space)
        {
            if (taken.All(other => Math.Abs(other - x) >= Space - 1))
                yield return x;
        }
    }
}
