namespace NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>
/// A diagnostic code of a plugin together with the names of its arguments. The plugin's resources hold the texts of the code
/// (key <c>Diag.{Code}</c>); only the declared arguments may appear in a text, as <c>{argumentName}</c>.
/// </summary>
public sealed class ForgePluginDiagnosticCode
{
    /// <summary>Initializes a new instance of the <see cref="ForgePluginDiagnosticCode"/> class.</summary>
    /// <param name="code">The code; the rules are checked when it is registered.</param>
    /// <param name="arguments">The argument names of the entries with this code; the list is copied.</param>
    /// <exception cref="ArgumentNullException"><paramref name="code"/> or <paramref name="arguments"/> is <see langword="null"/>, or an argument name is <see langword="null"/>.</exception>
    public ForgePluginDiagnosticCode(string code, params string[] arguments)
    {
        ArgumentNullException.ThrowIfNull(code);
        ArgumentNullException.ThrowIfNull(arguments);
        if (Array.Exists(arguments, static a => a is null))
        {
            throw new ArgumentNullException(nameof(arguments), "An argument name is null.");
        }

        Code = code;
        Arguments = [.. arguments];
    }

    /// <summary>Gets the code.</summary>
    public string Code { get; }

    /// <summary>Gets the argument names.</summary>
    public IReadOnlyList<string> Arguments { get; }
}
