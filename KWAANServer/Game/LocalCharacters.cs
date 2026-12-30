using System.Net;

namespace KwaanGame;

/// <summary>The characters that this server keeps itself.</summary>
public sealed class LocalCharacters(CharacterStore characters, Doorkeeper doorkeeper, Action<string> log) : ICharacterSource
{
    public void Fetch(string account, IPAddress address, Action<Character?> answer)
    {
        var character = characters.Find(account);
        var isAdmitted = doorkeeper.Admits(account, character?.Name, address);
        if (isAdmitted && character == null)
            log("Refused a player without a character");
        answer(isAdmitted ? character : null);
    }

    public void Return(string account)
    {
        // The world changes the character itself, so there is nothing to bring back.
    }

    public void Save() => characters.Save();
}
