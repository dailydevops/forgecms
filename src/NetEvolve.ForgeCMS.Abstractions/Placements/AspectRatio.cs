namespace NetEvolve.ForgeCMS.Abstractions.Placements;

using System.Globalization;

/// <summary>An aspect ratio as <c>width:height</c>, both positive.</summary>
public readonly record struct AspectRatio
{
    /// <summary>Initializes a new instance of the <see cref="AspectRatio"/> struct.</summary>
    /// <param name="width">The width part, greater than zero.</param>
    /// <param name="height">The height part, greater than zero.</param>
    /// <exception cref="ArgumentOutOfRangeException">A part is not greater than zero.</exception>
    public AspectRatio(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        Width = width;
        Height = height;
    }

    /// <summary>Gets the width part.</summary>
    public int Width { get; }

    /// <summary>Gets the height part.</summary>
    public int Height { get; }

    /// <summary>Gets the ratio as a number (<c>width / height</c>).</summary>
    public double Value => (double)Width / Height;

    /// <summary>Parses <c>width:height</c>, for example <c>16:9</c>.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The aspect ratio.</returns>
    /// <exception cref="FormatException">The text is not two positive integers separated by a colon.</exception>
    public static AspectRatio Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var parts = text.Split(':');
        if (
            parts.Length != 2
            || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var w)
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var h)
            || w <= 0
            || h <= 0
        )
        {
            throw new FormatException(
                $"'{text}' is not an aspect ratio of the form width:height with positive integers."
            );
        }

        return new AspectRatio(w, h);
    }

    /// <inheritdoc />
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Width}:{Height}");
}
