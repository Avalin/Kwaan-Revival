using System.IO.Compression;
using KwaanNetwork;

namespace KwaanWorld;

/// <summary>The numbers are the game's.</summary>
internal enum CellState : byte
{
    Empty = 0,
    Painted = 1,
    Filled = 2,
    Locked = 3,
}

/// <summary>A grid of pixels that players paint. Row 0 is at the bottom.</summary>
internal sealed class Drawing
{
    private const int TypeBits = 0x3F;
    private const int StateShift = 6;

    // Column by column, as the game wants it.
    private readonly byte[] m_cells;

    internal Drawing(int width, int height)
    {
        Width = width;
        Height = height;
        m_cells = new byte[width * height];
    }

    /// <exception cref="InvalidDataException">The saved drawing has a different size.</exception>
    internal Drawing(int width, int height, byte[] compressed) : this(width, height)
    {
        using var cells = new MemoryStream();
        using (var zlib = new ZLibStream(new MemoryStream(compressed), CompressionMode.Decompress))
            zlib.CopyTo(cells);
        if (cells.Length != m_cells.Length)
            throw new InvalidDataException("A saved drawing has the wrong size");
        cells.ToArray().CopyTo(m_cells, 0);
    }

    internal int Width { get; }

    internal int Height { get; }

    internal int PaintedCells => m_cells.Count(cell => (cell & TypeBits) != PixelType.None);

    internal bool Contains(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

    /// <summary>The kind of pixel, also for places outside, which are always empty.</summary>
    internal int TypeAt(int x, int y) => Contains(x, y) ? m_cells[IndexOf(x, y)] & TypeBits : PixelType.None;

    internal CellState StateAt(int x, int y) => Contains(x, y) ? (CellState)(m_cells[IndexOf(x, y)] >> StateShift) : CellState.Locked;

    internal void Paint(int x, int y, int type) => Set(x, y, type, type == PixelType.None ? CellState.Empty : CellState.Painted);

    internal void Lock(int x, int y) => Set(x, y, PixelType.None, CellState.Locked);

    internal byte[] Compress() => Compress(m_cells);

    /// <summary>Size, then every cell.</summary>
    internal void Write(MessageWriter writer) => writer.Int32(Width).Int32(Height).Bytes(m_cells);

    /// <summary>Size, then the part that has something on it, compressed. The part cannot be empty.</summary>
    internal void WriteUsedPart(MessageWriter writer)
    {
        int left = Width, right = 0, bottom = Height, top = 0;
        for (var x = 0; x < Width; x++)
        {
            for (var y = 0; y < Height; y++)
            {
                if (m_cells[IndexOf(x, y)] == 0)
                    continue;
                (left, right) = (Math.Min(left, x), Math.Max(right, x));
                (bottom, top) = (Math.Min(bottom, y), Math.Max(top, y));
            }
        }
        if (left > right)
            left = bottom = 0;

        using var part = new MemoryStream();
        for (var x = left; x <= right; x++)
            part.Write(m_cells, IndexOf(x, bottom), top - bottom + 1);
        var compressed = Compress(part.ToArray());
        writer.Int32(Width).Int32(Height).Int32(left).Int32(right).Int32(bottom).Int32(top);
        writer.ShortNumber(compressed.Length).Bytes(compressed);
    }

    private static byte[] Compress(byte[] cells)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal))
            zlib.Write(cells);
        return output.ToArray();
    }

    private int IndexOf(int x, int y) => x * Height + y;

    private void Set(int x, int y, int type, CellState state) => m_cells[IndexOf(x, y)] = (byte)((int)state << StateShift | type);
}
