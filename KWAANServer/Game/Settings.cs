using System.Numerics;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace KwaanGame;

/// <summary>
/// The numbers the world plays by. They come from the game's own settings: make_settings.py turns those into settings.json.
/// Items, creatures and so on refer to each other by id, exactly as in the game.
/// </summary>
public sealed class Settings
{
    private static readonly JsonSerializerOptions s_options = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(), new PositionConverter() },
    };

    public static Settings Current { get; } = Load();

    public required int MaximumMaana { get; init; }
    public required int MaanaPlaces { get; init; }
    public required int PaashPlaces { get; init; }
    public required int PixelPlaces { get; init; }
    public required int Treasures { get; init; }
    public required int Spiders { get; init; }
    public required int SpiderId { get; init; }
    public required int Stones { get; init; }
    public required int MeditationSpots { get; init; }
    public required int MeditationTime { get; init; }
    public required int FlowerLife { get; init; }
    public required int DiseaseProbability { get; init; }
    public required int BloomPrice { get; init; }
    public required int SummonPrice { get; init; }
    public required int ErasePrice { get; init; }
    public required int BranchPrice { get; init; }
    public required int FlowerPrice { get; init; }
    public required int[] RitualSlots { get; init; }
    public required int PollutionPerLevel { get; init; }
    public required int MaximumPollution { get; init; }
    public required int[] MaximumItems { get; init; }

    /// <summary>Experience needed to leave each level.</summary>
    public required int[] XpByLevel { get; init; }

    public required int[] DailyDeeds { get; init; }
    public required int[] PriorityMysteries { get; init; }
    public required Behaviour[] CommonBehaviours { get; init; }

    public required Table<ItemKind> Items { get; init; }
    public required Table<FruitKind> Fruits { get; init; }
    public required Table<CreatureKind> Creatures { get; init; }
    public required Table<Skill> Skills { get; init; }
    public required Table<Addon> Addons { get; init; }
    public required Table<Hat> Hats { get; init; }
    public required Table<Gift> Gifts { get; init; }

    public required Table<NpcKind> Npcs { get; init; }
    public required Dictionary<string, Interaction> Interactions { get; init; }

    /// <summary>The game refers to these by their place in this list.</summary>
    public required Scenario[] Scenarios { get; init; }

    public required Table<Taaz> Taaz { get; init; }
    public required Table<Mystery> Mysteries { get; init; }
    public required Table<QuestKind> Quests { get; init; }

    public required Vector3 PlayerSpawn { get; init; }
    public required Vector3 TreeSpawn { get; init; }
    public required Table<Zone> Zones { get; init; }
    public required Table<Door> Doors { get; init; }
    public required Table<Place> Respawns { get; init; }
    public required Table<MovingObjectKind> MovingObjects { get; init; }
    public required Table<ConstructionKind> Constructions { get; init; }
    public required Table<Place> MeditationPlaces { get; init; }
    public required Table<TriggerKind> Triggers { get; init; }

    /// <summary>Crystals and coins lie in groups.</summary>
    public required SpawnPoint[][] Maana { get; init; }
    public required SpawnPoint[][] Paash { get; init; }
    public required Vector3[] TreasurePlaces { get; init; }
    public required Vector3[] Pixels { get; init; }
    public required ItemPlace[] ItemPlaces { get; init; }

    /// <summary>By Taaz.</summary>
    public required Dictionary<int, CollectablePlace[]> Collectables { get; init; }

    private static Settings Load()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("settings.json")!;
        return JsonSerializer.Deserialize<Settings>(stream, s_options)!;
    }
}

public interface IHasId
{
    int Id { get; }
}

/// <summary>A list whose entries can be found by id.</summary>
[JsonConverter(typeof(TableConverterFactory))]
public sealed class Table<T>(T[] entries) where T : class, IHasId
{
    private readonly Dictionary<int, T> m_byId = entries.ToDictionary(entry => entry.Id);

    public T[] All { get; } = entries;

    /// <summary>Returns null when there is no such id. Ids also come from the network, where anything is possible.</summary>
    public T? Find(int id) => m_byId.GetValueOrDefault(id);

    public T this[int id] => m_byId[id];
}

internal sealed class TableConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type type) => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Table<>);

    public override JsonConverter CreateConverter(Type type, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(typeof(TableConverter<>).MakeGenericType(type.GetGenericArguments()))!;

    private sealed class TableConverter<T> : JsonConverter<Table<T>> where T : class, IHasId
    {
        public override Table<T> Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
            new(JsonSerializer.Deserialize<T[]>(ref reader, options)!);

        public override void Write(Utf8JsonWriter writer, Table<T> value, JsonSerializerOptions options) => throw new NotSupportedException();
    }
}

/// <summary>Reads and writes a position as [x, y, z].</summary>
public sealed class PositionConverter : JsonConverter<Vector3>
{
    public override Vector3 Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
        new(JsonSerializer.Deserialize<float[]>(ref reader, options));

    public override void Write(Utf8JsonWriter writer, Vector3 value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, (float[])[value.X, value.Y, value.Z], options);
}
