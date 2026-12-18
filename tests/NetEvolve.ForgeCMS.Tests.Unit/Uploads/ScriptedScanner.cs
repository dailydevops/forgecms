namespace NetEvolve.ForgeCMS.Tests.Unit.Uploads;

using NetEvolve.ForgeCMS.Abstractions.Assets;

internal sealed class ScriptedScanner(Func<ScanCall, ValueTask<UploadScanResult>> script) : IUploadScanner
{
    private int _calls;

    internal int Calls => Volatile.Read(ref _calls);

    internal string? LastPath { get; private set; }

    internal string? LastContentType { get; private set; }

    public ValueTask<UploadScanResult> ScanAsync(
        AssetPath path,
        string contentType,
        Stream content,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = Interlocked.Increment(ref _calls);
        LastPath = path.Value;
        LastContentType = contentType;
        return script(new ScanCall(content, cancellationToken));
    }
}
