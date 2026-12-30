using System.Text.Json.Serialization;
using KwaanNetwork;

namespace KwaanGame;

/// <summary>Everything about a player that lasts between visits.</summary>
public sealed class Character
{
    public const int PixelColours = 6;
    public const int MaximumPixels = 9999;
    public const int MaximumItems = 18;
    public const int MaximumZazen = 10;
    public const int MaximumPaash = 10;
    public const int MaximumLevel = 50;
    public const int MaximumSideQuests = 3;

    /// <summary>From this weight on, the character is fat and slow.</summary>
    public const int Fat = 15;

    private const int HouseItemsPerLevel = 12;

    public required string Name { get; init; }

    public int Level { get; set; } = 1;

    /// <summary>Experience since the last level.</summary>
    public int Xp { get; set; }

    public int SkillPoints { get; set; }

    public int Colour { get; set; }

    /// <summary>The hat that is worn, or 0.</summary>
    public int Hat { get; set; }

    public int Paash { get; set; }

    /// <summary>The game calls this Zaaz.</summary>
    public int Zazen { get; set; }

    public int Weight { get; set; }

    /// <summary>In the order of <see cref="PixelColour"/>.</summary>
    public int[] Pixels { get; init; } = new int[PixelColours];

    public List<int> Items { get; init; } = [];

    public List<int> HouseItems { get; init; } = [];

    public List<int> Skills { get; init; } = [];

    /// <summary>A recording shows that the plain leaf does not have to be bought.</summary>
    public List<int> Hats { get; init; } = [0];

    /// <summary>When each daily deed was last done, in the order of the settings. UTC.</summary>
    public DateTime[] DailyDeeds { get; init; } = new DateTime[Settings.Current.DailyDeeds.Length];

    public List<MysteryProgress> Mysteries { get; init; } = [];

    public List<int> CompletedMysteries { get; init; } = [];

    public List<QuestProgress> SideQuests { get; init; } = [];

    public List<BuildProgress> Addons { get; init; } = [.. Settings.Current.Addons.All.Select(addon => new BuildProgress { Id = addon.Id })];

    /// <summary>
    /// Someone who has never played before. Recordings show the pixels and what they find at home. The first creature costs
    /// nothing to learn and the game's introduction asks for it, so (a guess) everyone knows it from the start.
    /// </summary>
    public static Character CreateNew(string name)
    {
        const int pixels = 50;
        const int firstSkill = 0;

        var character = new Character
        {
            Name = name,
            Skills = [firstSkill],
            HouseItems = [ItemKind.Candy, ItemKind.Seed, ItemKind.BalloonTicket],
        };
        foreach (var colour in Enum.GetValues<PixelColour>())
            character.Pixels[(int)colour] = pixels;
        return character;
    }

    [JsonIgnore]
    public int MaximumHouseItems => HouseItemsPerLevel * (Addon(KwaanGame.Addon.Storage).Level + 1);

    public BuildProgress Addon(int id) => Addons.First(addon => addon.Id == id);

    /// <summary>The order is that of the "Player" row in Research/NETWORK-MESSAGES.md. The weight is sent separately.</summary>
    public void Write(MessageWriter writer)
    {
        writer.Text(Name);
        writer.Text(string.Empty).Text(string.Empty); // Home server: name and key
        writer.Int32(Level).Int32(Xp).Int32(SkillPoints);
        writer.Int32(Colour).Int32(Hat).Int32(Paash).Int32(Zazen);
        foreach (var amount in Pixels)
            writer.Int32(amount);
        WriteList(writer, Items);
        WriteList(writer, HouseItems);
        WriteList(writer, Skills);
        foreach (var time in DailyDeeds)
            writer.Int64(time.Ticks);
        writer.Int32(Mysteries.Count);
        foreach (var mystery in Mysteries)
        {
            writer.Int32(mystery.Id);
            mystery.Quest.Write(writer);
        }
        WriteList(writer, CompletedMysteries);
        writer.Int32(SideQuests.Count);
        foreach (var quest in SideQuests)
            quest.Write(writer);
        WriteList(writer, Hats);
        writer.Int32(Addons.Count);
        foreach (var addon in Addons)
            addon.Write(writer);
    }

    private static void WriteList(MessageWriter writer, List<int> values)
    {
        writer.Int32(values.Count);
        foreach (var value in values)
            writer.Int32(value);
    }
}

/// <summary>The numbers are the game's.</summary>
public enum PixelColour
{
    Brown = 0,
    Blue = 1,
    Green = 2,
    Yellow = 3,
    Pink = 4,
}

public sealed class QuestProgress
{
    public required int Id { get; init; }

    public int Progress { get; set; }

    /// <summary>UTC.</summary>
    public DateTime StartedAt { get; init; }

    /// <summary>Decides what a quest with several possibilities is about.</summary>
    public int Seed { get; init; }

    internal void Write(MessageWriter writer) => writer.Int32(Id).Int32(Progress).Int64(StartedAt.Ticks).Int32(Seed);
}

/// <summary>A story that the player has begun.</summary>
public sealed class MysteryProgress
{
    public required int Id { get; init; }

    public required QuestProgress Quest { get; set; }
}

/// <summary>Something that is built or improved by giving items: a building of the village or something in a bedroom.</summary>
public sealed class BuildProgress
{
    public const int SlotCount = 3;

    public required int Id { get; init; }

    public int Level { get; set; }

    /// <summary>How many of each wanted item have been given.</summary>
    public int[] Slots { get; init; } = new int[SlotCount];

    public void Write(MessageWriter writer)
    {
        writer.Int32(Id).Int32(Level).Int32(Slots.Length);
        foreach (var amount in Slots)
            writer.Int32(amount);
    }
}
