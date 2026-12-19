namespace NetEvolve.ForgeCMS.Tests.Unit.Search;

using System.Reflection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Search;

/// <summary>One item of the fake site; every member is what the route index and the store answer for it.</summary>
internal sealed class FakeItem
{
    internal required string Path { get; init; }

    internal string Collection { get; init; } = "posts";

    internal string Title { get; set; } = "A title";

    internal string Body { get; set; } = "Body text";

    internal string[] Tags { get; set; } = [];

    internal bool Draft { get; set; }

    // The route index answers "hidden" (scheduled in the future, in review, unpublished) without a draft flag in the store.
    internal bool Hidden { get; set; }

    internal string? Language { get; init; }

    internal bool Broken { get; set; }

    internal string Address => "/" + System.IO.Path.GetFileNameWithoutExtension(Path);
}
