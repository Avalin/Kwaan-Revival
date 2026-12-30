using System.Net;

namespace KwaanGame;

/// <summary>Where a world gets the characters of its players.</summary>
public interface ICharacterSource
{
    /// <summary>Asks for the character of someone who wants to come in.</summary>
    /// <param name="answer">Gets the character, or null if they may not come in. This can happen at once or a moment later.</param>
    void Fetch(string account, IPAddress address, Action<Character?> answer);

    /// <summary>Someone who came in has left, or could not stay.</summary>
    void Return(string account);

    /// <summary>Keeps what has changed.</summary>
    /// <exception cref="IOException">It could not be written.</exception>
    /// <exception cref="UnauthorizedAccessException">Something does not let us write there.</exception>
    void Save();
}
