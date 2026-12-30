using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;

namespace SafetyTest;

/// <summary>Marks a method that checks something.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class CheckAttribute(string text) : Attribute
{
    internal string Text => text;

    /// <summary>Whether this mostly waits. Such checks start first, so that the others run meanwhile.</summary>
    public bool IsSlow { get; init; }
}

/// <summary>Attacks servers of its own, and checks the settings and the player list. All checks, or only those whose text contains the argument.</summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        var checks = Assembly.GetExecutingAssembly().GetTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Static | BindingFlags.NonPublic))
            .Select(method => (Method: method, Details: method.GetCustomAttribute<CheckAttribute>()!))
            .Where(check => check.Details != null && args.All(arg => check.Details.Text.Contains(arg, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(check => check.Details.IsSlow)
            .ToArray();
        var failed = 0;

        // Every check has servers and ports of its own, and most of them wait more than they work.
        var atOnce = Math.Clamp(Environment.ProcessorCount / 2, 2, 8);
        Parallel.ForEach(Partitioner.Create(checks, EnumerablePartitionerOptions.NoBuffering), new ParallelOptions { MaxDegreeOfParallelism = atOnce }, check =>
        {
            var clock = Stopwatch.StartNew();
            try
            {
                check.Method.Invoke(null, null);
                Console.WriteLine($"PASS  {check.Details.Text} ({clock.ElapsedMilliseconds} ms)");
            }
            catch (TargetInvocationException exception)
            {
                Interlocked.Increment(ref failed);
                Console.WriteLine($"FAIL  {check.Details.Text}\n      {exception.InnerException}");
            }
        });
        Console.WriteLine($"{checks.Length - failed} of {checks.Length} passed");
        return failed == 0 && checks.Length > 0 ? 0 : 1;
    }

    internal static void Expect(bool condition, string what)
    {
        if (!condition)
            throw new InvalidOperationException($"Expected: {what}");
    }

    internal static void Expect<T>(T actual, T expected, string what) =>
        Expect(EqualityComparer<T>.Default.Equals(actual, expected), $"{what} to be {expected}, but it is {actual}");
}
