using KwaanGame;

namespace KwaanWorld;

/// <summary>
/// The game's numbers for painted pixels: 0 is none, then five shades for each of the five colours, and one more brown.
/// </summary>
internal static class PixelType
{
    internal const int None = 0;
    internal const int Darkest = 1;
    internal const int ShadesPerColour = 5;
    internal const int Highest = 26;

    // The tree's editor leaves out the darkest brown.
    internal static bool IsBranchShade(int type) => type is > Darkest and <= ShadesPerColour;

    internal static bool IsBrown(int type) => type != None && ColourOf(type) == PixelColour.Brown;

    internal static PixelColour ColourOf(int type) => type == Highest ? PixelColour.Brown : (PixelColour)((type - 1) / ShadesPerColour);

    /// <summary>Whether players can paint with it.</summary>
    internal static bool IsPaint(int type) => type is >= Darkest and < Highest;
}
