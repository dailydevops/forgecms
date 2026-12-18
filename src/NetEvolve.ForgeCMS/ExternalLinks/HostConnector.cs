namespace NetEvolve.ForgeCMS.ExternalLinks;

using System.Net;

/// <summary>Opens a connection to one already validated address.</summary>
internal delegate ValueTask<Stream> HostConnector(IPAddress address, int port, CancellationToken cancellationToken);
