namespace NetEvolve.ForgeCMS.Abstractions.Import;

/// <summary>A problem found while importing. The message is plain English text for the operator and never carries exception details.</summary>
/// <param name="Severity">How serious the problem is.</param>
/// <param name="Message">What is wrong.</param>
/// <param name="Path">The content path the problem belongs to, or <see langword="null"/> when it concerns the whole source.</param>
public sealed record ImportProblem(ImportProblemSeverity Severity, string Message, string? Path = null);
