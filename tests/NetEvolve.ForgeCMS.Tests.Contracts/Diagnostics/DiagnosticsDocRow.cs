namespace NetEvolve.ForgeCMS.Tests.Contracts.Diagnostics;

/// <summary>One row of the table of the codes: a code, its kind (or <see langword="null"/>) and the argument names.</summary>
/// <param name="Code">The code.</param>
/// <param name="Kind">The kind, or <see langword="null"/>.</param>
/// <param name="Arguments">The argument names, without <c>kind</c>.</param>
public sealed record DiagnosticsDocRow(string Code, string? Kind, IReadOnlyList<string> Arguments);
