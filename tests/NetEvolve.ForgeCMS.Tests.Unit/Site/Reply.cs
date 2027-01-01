namespace NetEvolve.ForgeCMS.Tests.Unit.Site;

using Microsoft.AspNetCore.Http;

/// <summary>What the test server answered.</summary>
internal sealed record Reply(int Status, IHeaderDictionary Headers, string Body);
