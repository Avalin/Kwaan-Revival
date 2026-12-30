using System.Globalization;
using System.Text.Json;

namespace KwaanGame;

/// <summary>Keeps things in files between two runs of the server.</summary>
public sealed class SaveFolder
{
    private static readonly JsonSerializerOptions s_options = new() { WriteIndented = true, Converters = { new PositionConverter() } };

    private const string DayFormat = "yyyy-MM-dd";

    private readonly string m_path;

    /// <param name="path">Made if it does not exist.</param>
    public SaveFolder(string path)
    {
        m_path = Path.GetFullPath(path);
        Directory.CreateDirectory(m_path);
    }

    /// <summary>Returns null when nothing was saved yet.</summary>
    /// <exception cref="InvalidDataException">The file is damaged. Starting anew would overwrite it, so do not go on.</exception>
    public T? Load<T>(string name) where T : class
    {
        var path = PathOf(name);
        if (!File.Exists(path))
            return null;
        try
        {
            using var stream = File.OpenRead(path);
            return JsonSerializer.Deserialize<T>(stream, s_options);
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"The saved file {path} is damaged. An older copy may be next to it.", e);
        }
    }

    /// <summary>Writes to a new file first, so that a crash cannot leave half a file. The previous one stays as a copy.</summary>
    /// <exception cref="IOException">The disk is full, for example, or another program is using the file.</exception>
    /// <exception cref="UnauthorizedAccessException">Something does not let us write there.</exception>
    public void Save<T>(string name, T value)
    {
        var path = PathOf(name);
        var newPath = path + ".new";
        using (var stream = File.Create(newPath))
        {
            JsonSerializer.Serialize(stream, value, s_options);
            stream.Flush(flushToDisk: true);
        }
        if (File.Exists(path))
            File.Replace(newPath, path, path + ".old");
        else
            File.Move(newPath, path);
    }

    /// <summary>Moves a saved file to a folder for old ones, so the next start does not find it. Returns where it is now.</summary>
    public string SetAside(string name, string folder, string newName)
    {
        var directory = Directory.CreateDirectory(Path.Combine(m_path, folder)).FullName;
        var path = Path.Combine(directory, newName + ".json");
        for (var i = 2; File.Exists(path); i++)
            path = Path.Combine(directory, $"{newName} ({i}).json");
        File.Move(PathOf(name), path);
        return path;
    }

    /// <summary>Keeps a copy for every day in a folder of its own, and deletes the oldest ones.</summary>
    /// <param name="most">How many days to keep.</param>
    public void KeepDailyCopy<T>(string name, T value, string folder, DateOnly day, int most) where T : class
    {
        var copies = new SaveFolder(Path.Combine(m_path, folder));
        if (File.Exists(copies.PathOf(CopyName(name, day))))
            return;
        copies.Save(CopyName(name, day), value);
        var days = Directory.GetFiles(copies.m_path, $"{name} *.json").Where(path =>
            DateOnly.TryParseExact(Path.GetFileNameWithoutExtension(path)[(name.Length + 1)..], DayFormat, out _));
        foreach (var path in days.OrderDescending(StringComparer.Ordinal).Skip(most))
            File.Delete(path);
    }

    /// <summary>Returns null if there is no copy of that day.</summary>
    /// <exception cref="InvalidDataException">The file is damaged.</exception>
    public T? LoadDailyCopy<T>(string name, string folder, DateOnly day) where T : class =>
        new SaveFolder(Path.Combine(m_path, folder)).Load<T>(CopyName(name, day));

    private static string CopyName(string name, DateOnly day) => $"{name} {day.ToString(DayFormat, CultureInfo.InvariantCulture)}";

    private string PathOf(string name) => Path.Combine(m_path, name + ".json");
}
