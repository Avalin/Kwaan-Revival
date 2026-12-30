using System.Diagnostics;
using System.Reflection;
using System.Text;
using KwaanGame;

namespace WorldTest;

/// <summary>Marks a method that checks a rule.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class RuleAttribute(string text) : Attribute
{
    internal string Text => text;
}

/// <summary>Checks the world's rules without a network and without the game. All rules, or only those whose text contains the argument.</summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        var rules = Assembly.GetExecutingAssembly().GetTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Static | BindingFlags.NonPublic))
            .Select(method => (Method: method, method.GetCustomAttribute<RuleAttribute>()?.Text))
            .Where(rule => rule.Text != null && args.All(arg => rule.Text.Contains(arg, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
        var failed = 0;

        // Every rule has worlds of its own, so they do not disturb each other.
        const int atOnce = 6;
        Parallel.ForEach(rules, new ParallelOptions { MaxDegreeOfParallelism = atOnce }, rule =>
        {
            var clock = Stopwatch.StartNew();
            try
            {
                rule.Method.Invoke(null, null);
                Console.WriteLine($"PASS  {rule.Text} ({clock.ElapsedMilliseconds} ms)");
            }
            catch (TargetInvocationException exception)
            {
                Interlocked.Increment(ref failed);
                Console.WriteLine($"FAIL  {rule.Text}\n      {exception.InnerException}");
            }
        });

        // A server checks the characters that come from other servers. It must not refuse any that our own rules allow.
        // Some have a name here that the game would not accept, so they do not count.
        var travellers = TestWorld.AllCharacters.Where(character => PlayerList.IsName(character.Name)).ToArray();
        var refused = travellers.Where(character => !CanTravel(character)).ToArray();
        if (refused.Length > 0)
        {
            failed++;
            Console.WriteLine($"FAIL  Every character can go to a world on another server\n      {Encoding.UTF8.GetString(CharacterCopy.Write(refused[0]))}");
        }
        Console.WriteLine($"{rules.Length - failed} of {rules.Length} passed, and {travellers.Length - refused.Length} of {travellers.Length} characters could travel");
        return failed == 0 && rules.Length > 0 ? 0 : 1;
    }

    private static bool CanTravel(Character character)
    {
        try
        {
            var bytes = CharacterCopy.Write(character);
            return CharacterCopy.Write(CharacterCopy.Read(bytes)).AsSpan().SequenceEqual(bytes);
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    internal static void Expect(bool condition, string what)
    {
        if (!condition)
            throw new InvalidOperationException($"Expected: {what}");
    }

    internal static void Expect<T>(T actual, T expected, string what) =>
        Expect(EqualityComparer<T>.Default.Equals(actual, expected), $"{what} to be {expected}, but it is {actual}");
}
