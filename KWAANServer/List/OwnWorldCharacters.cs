using System.Net;
using KwaanGame;

namespace KwaanList;

/// <summary>For a world on the same server as the list: the characters are here already, but they may be in another world.</summary>
/// <param name="world">The name of this world.</param>
public sealed class OwnWorldCharacters(ICharacterSource characters, Loans loans, string world, Action<string> log) : ICharacterSource
{
    public void Fetch(string account, IPAddress address, Action<Character?> answer)
    {
        if (loans.IsAway(account))
        {
            answer(null);
            return;
        }
        characters.Fetch(account, address, character =>
        {
            try
            {
                if (character != null)
                    loans.Begin(account, world);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                log($"{character!.Name} cannot join: {exception.Message}");
                character = null;
            }
            answer(character);
        });
    }

    public void Return(string account)
    {
        loans.End(account);
        characters.Return(account);
    }

    public void Save() => characters.Save();
}
