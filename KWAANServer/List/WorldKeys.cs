using System.Security.Cryptography;
using KwaanGame;

namespace KwaanList;

/// <summary>
/// With these a world shows that its name belongs to it. There is one for every list, so the owner of one list cannot
/// use what they learn about a world to pretend to be it in another list.
/// </summary>
public static class WorldKeys
{
    private const string FileName = "list-keys";

    /// <summary>Makes a new one at the first time.</summary>
    /// <param name="list">The address of the list.</param>
    /// <exception cref="InvalidDataException">The saved keys are damaged.</exception>
    public static ECDsa Load(SaveFolder folder, string list)
    {
        var saved = folder.Load<Dictionary<string, string>>(FileName) ?? [];
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        if (!saved.TryGetValue(list, out var text))
        {
            saved[list] = Convert.ToBase64String(key.ExportPkcs8PrivateKey());
            folder.Save(FileName, saved);
            return key;
        }
        try
        {
            key.ImportPkcs8PrivateKey(Convert.FromBase64String(text), out _);
            return key;
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            throw new InvalidDataException($"The key for the list {list} in {FileName}.json is damaged.", exception);
        }
    }
}
