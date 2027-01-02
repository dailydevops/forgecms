namespace NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>One ignored alias value: the English text and its parts (kind "value" or "limit").</summary>
/// <param name="Message">The English text without the file.</param>
/// <param name="Kind">The kind of the problem.</param>
/// <param name="Value">The shown value, for kind "value".</param>
/// <param name="Reason">The reason key, for kind "value".</param>
internal sealed record AliasProblem(string Message, string Kind, string? Value = null, string? Reason = null);
