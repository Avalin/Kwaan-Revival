using System.Text.Json;

namespace KwaanGame;

/// <summary>A character as bytes, for sending it to another server. What comes from there can be anything, so it is checked.</summary>
public static class CharacterCopy
{
    // Far more than anyone has.
    private const int MaximumSmallNumber = 100_000;
    private const int MaximumHouseItems = 1000;

    public static byte[] Write(Character character) => JsonSerializer.SerializeToUtf8Bytes(character);

    /// <exception cref="InvalidDataException">The game could not have made a character like this.</exception>
    public static Character Read(ReadOnlySpan<byte> bytes)
    {
        Character? character;
        try
        {
            character = JsonSerializer.Deserialize<Character>(bytes);
        }
        catch (JsonException e)
        {
            throw new InvalidDataException("Not a character", e);
        }
        return character != null && IsPossible(character) ? character : throw new InvalidDataException("Not a possible character");
    }

    /// <summary>Whether the game can show it. This does not notice whether someone has cheated.</summary>
    private static bool IsPossible(Character character)
    {
        var settings = Settings.Current;
        return PlayerList.IsName(character.Name)
            && character.Level is >= 1 and <= Character.MaximumLevel
            && character.Xp is >= 0 and <= MaximumSmallNumber
            && character.SkillPoints is >= 0 and <= MaximumSmallNumber
            && character.Colour is >= 0 and <= MaximumSmallNumber
            && character.Paash is >= 0 and <= Character.MaximumPaash
            && character.Zazen is >= 0 and <= Character.MaximumZazen
            && character.Weight is >= 0 and <= Character.Fat
            && HasLength(character.Pixels, Character.PixelColours) && character.Pixels.All(amount => amount is >= 0 and <= Character.MaximumPixels)
            && HasOnly(character.Items, settings.Items, Character.MaximumItems)
            && HasOnly(character.HouseItems, settings.Items, MaximumHouseItems)
            && HasEachOnce(character.Skills, settings.Skills)
            && HasEachOnce(character.Hats, settings.Hats) && character.Hats.Contains(character.Hat)
            && HasEachOnce(character.CompletedMysteries, settings.Mysteries)
            && HasLength(character.DailyDeeds, settings.DailyDeeds.Length)
            && character.Mysteries != null && character.Mysteries.All(mystery => mystery != null && IsPossible(mystery.Quest))
            && HasEachOnce(character.Mysteries.Select(mystery => mystery.Id).ToList(), settings.Mysteries)
            && character.SideQuests is { Count: <= Character.MaximumSideQuests } && character.SideQuests.All(IsPossible)
            && character.Addons != null && character.Addons.All(addon => addon != null)
            && character.Addons.Select(addon => addon.Id).SequenceEqual(settings.Addons.All.Select(addon => addon.Id))
            && character.Addons.All(addon => addon.Level >= 0 && addon.Level <= settings.Addons[addon.Id].Levels.Length
                && HasLength(addon.Slots, BuildProgress.SlotCount) && addon.Slots.All(amount => amount is >= 0 and <= MaximumSmallNumber));

        bool IsPossible(QuestProgress? quest) =>
            quest is { Progress: >= 0 and <= MaximumSmallNumber } && settings.Quests.Find(quest.Id) != null;
    }

    private static bool HasLength<T>(T[]? values, int length) => values?.Length == length;

    private static bool HasOnly<T>(List<int>? ids, Table<T> known, int most) where T : class, IHasId =>
        ids != null && ids.Count <= most && ids.All(id => known.Find(id) != null);

    private static bool HasEachOnce<T>(List<int>? ids, Table<T> known) where T : class, IHasId =>
        HasOnly(ids, known, known.All.Length) && ids!.Distinct().Count() == ids!.Count;
}
