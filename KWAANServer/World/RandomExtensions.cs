namespace KwaanWorld;

internal static class RandomExtensions
{
    internal static T Pick<T>(this Random random, IReadOnlyList<T> choices) => choices[random.Next(choices.Count)];

    /// <summary>Picks one. An entry with twice the weight comes twice as often.</summary>
    internal static T Pick<T>(this Random random, IReadOnlyList<T> choices, Func<T, float> weight)
    {
        var rest = random.NextSingle() * choices.Sum(weight);
        foreach (var choice in choices)
        {
            rest -= weight(choice);
            if (rest < 0)
                return choice;
        }
        return choices[^1];
    }

    /// <summary>Picks that many different entries, or all if there are fewer.</summary>
    internal static T[] PickSeveral<T>(this Random random, IEnumerable<T> choices, int count)
    {
        var shuffled = choices.ToArray();
        random.Shuffle(shuffled);
        return shuffled[..Math.Clamp(count, 0, shuffled.Length)];
    }

    /// <param name="probability">From 0 to 1.</param>
    internal static bool Chance(this Random random, double probability) => random.NextDouble() < probability;

    internal static float Between(this Random random, float from, float to) => from + random.NextSingle() * (to - from);
}
