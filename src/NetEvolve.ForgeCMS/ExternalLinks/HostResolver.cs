namespace NetEvolve.ForgeCMS.ExternalLinks;

using System.Net;

/// <summary>Resolves a host name to addresses.</summary>
internal delegate ValueTask<IPAddress[]> HostResolver(string host, CancellationToken cancellationToken);
