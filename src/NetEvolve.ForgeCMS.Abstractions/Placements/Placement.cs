namespace NetEvolve.ForgeCMS.Abstractions.Placements;

/// <summary>Describes where images are used: a name, an aspect ratio and the widths in which the image is delivered.</summary>
public sealed class Placement
{
    /// <summary>Initializes a new instance of the <see cref="Placement"/> class.</summary>
    /// <param name="name">The name: lowercase letters, digits and hyphens, starting with a letter or digit.</param>
    /// <param name="aspectRatio">The aspect ratio.</param>
    /// <param name="sizes">The widths in pixels: at least one, each greater than zero, strictly ascending (so unique).</param>
    /// <exception cref="ArgumentException">The name or the sizes are invalid.</exception>
    public Placement(string name, AspectRatio aspectRatio, IEnumerable<int> sizes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(sizes);
        if (!IsValidName(name))
        {
            throw new ArgumentException(
                $"'{name}' is not a valid placement name; use lowercase letters, digits and hyphens.",
                nameof(name)
            );
        }

        if (aspectRatio.Width <= 0 || aspectRatio.Height <= 0)
        {
            throw new ArgumentException("The aspect ratio must be positive.", nameof(aspectRatio));
        }

        var list = sizes.ToArray();
        if (list.Length == 0)
        {
            throw new ArgumentException("A placement needs at least one size.", nameof(sizes));
        }

        for (var i = 0; i < list.Length; i++)
        {
            if (list[i] <= 0 || (i > 0 && list[i] <= list[i - 1]))
            {
                throw new ArgumentException(
                    "The sizes must be greater than zero, ascending and unique.",
                    nameof(sizes)
                );
            }
        }

        Name = name;
        AspectRatio = aspectRatio;
        Sizes = Array.AsReadOnly(list);
    }

    /// <summary>Gets the name.</summary>
    public string Name { get; }

    /// <summary>Gets the aspect ratio.</summary>
    public AspectRatio AspectRatio { get; }

    /// <summary>Gets the widths in pixels, ascending.</summary>
    public IReadOnlyList<int> Sizes { get; }

    private static bool IsValidName(string name)
    {
        foreach (var c in name)
        {
            if (!(c is >= 'a' and <= 'z' || c is >= '0' and <= '9' || c == '-'))
            {
                return false;
            }
        }

        return name[0] != '-';
    }
}
