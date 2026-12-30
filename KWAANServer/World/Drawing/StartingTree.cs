using System.Reflection;

namespace KwaanWorld;

/// <summary>
/// The tree that a new world starts with. The original was only on Ankama's servers, so StartingTree.txt was read cell by cell from
/// players' screenshots and recordings: it is what the trees of up to fourteen servers had in common.
/// Research/STARTING-TREE.md explains how.
/// </summary>
internal static class StartingTree
{
    // The game never lets anyone paint or erase here, so this part was the same everywhere.
    internal const int TrunkLeft = 246;
    internal const int TrunkRight = 267;
    internal const int TrunkTop = 926;

    // Where the first character of both files goes.
    private const int Left = 128;
    private const int Top = 990;

    // The bark and its hollows come back after this many rows.
    private const int BarkRepeat = 232;

    private const char Nothing = '.';

    /// <param name="hasLaunchDayBranches">
    /// The original worlds started without them. They are what players had painted on the server Fraakka by the day after the launch.
    /// </param>
    internal static void Draw(Drawing drawing, bool hasLaunchDayBranches)
    {
        var y = Draw(drawing, "StartingTree.txt");

        // Guess: no picture shows Kwaan taller than level 34, so what is further down goes on like the part above it.
        for (; y >= 0; y--)
        {
            for (var x = 0; x < drawing.Width; x++)
            {
                if (drawing.TypeAt(x, y + BarkRepeat) is var type and not PixelType.None)
                    drawing.Paint(x, y, type);
            }
        }

        if (hasLaunchDayBranches)
            Draw(drawing, "LaunchDayBranches.txt");
    }

    /// <summary>Returns the row below the last one in the file.</summary>
    private static int Draw(Drawing drawing, string file)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(file)!;
        using var reader = new StreamReader(stream);
        var y = Top;
        for (; reader.ReadLine() is { } line; y--)
        {
            for (var i = 0; i < line.Length; i++)
            {
                if (line[i] != Nothing)
                    drawing.Paint(Left + i, y, TypeOf(line[i]));
            }
        }
        return y;
    }

    /// <summary>The files have 2 to 5 for the shades of bark, # for the dark inside of a hollow, and 6 to 9 and A for the blue eye.</summary>
    private static int TypeOf(char character) => character switch
    {
        >= '1' and <= '9' => character - '0',
        'A' => 10,
        '#' => PixelType.Highest,
        _ => throw new InvalidDataException($"The starting tree has an unknown character: {character}"),
    };
}
