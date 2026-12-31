namespace NetEvolve.ForgeCMS.Tests.Unit.Import;

using NetEvolve.ForgeCMS.Abstractions.Import;

/// <summary>An importer with a parameterless constructor, so the container can create it.</summary>
internal sealed class RegisteredImporter : IContentImporter
{
    public string Id => "registered";

    public string NameKey => "Registered";

    public IReadOnlyCollection<string> Extensions => [".zip"];

    public ValueTask<ImportReport> ImportAsync(
        ImportRequest request,
        IProgress<ImportProgress>? progress,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        return ValueTask.FromResult(request.Sink.CreateReport());
    }
}
