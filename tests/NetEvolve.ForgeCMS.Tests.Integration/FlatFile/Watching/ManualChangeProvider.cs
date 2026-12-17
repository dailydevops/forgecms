namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Watching;

using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Primitives;

/// <summary>
/// A file provider that only signals changes when the test says so. The polling provider of the framework takes
/// its baseline lazily, so a change made right after the watch was opened may never be seen; this makes the tests
/// independent of that timing.
/// </summary>
internal sealed class ManualChangeProvider : IFileProvider, IDisposable
{
    private CancellationTokenSource _source = new();

    public void Dispose() => _source.Dispose();

    public void Trigger() => Interlocked.Exchange(ref _source, new CancellationTokenSource()).Cancel(); // the old source stays for its token's callbacks

    public IChangeToken Watch(string filter) => new CancellationChangeToken(_source.Token);

    public IFileInfo GetFileInfo(string subpath) => new NotFoundFileInfo(subpath);

    public IDirectoryContents GetDirectoryContents(string subpath) => NotFoundDirectoryContents.Singleton;
}
