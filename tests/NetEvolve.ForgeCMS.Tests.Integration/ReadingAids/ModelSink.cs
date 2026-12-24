namespace NetEvolve.ForgeCMS.Tests.Integration.ReadingAids;

using System.Collections.Concurrent;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Keeps the models the layouts received, by title.</summary>
public sealed class ModelSink
{
    public ConcurrentDictionary<string, ForgeModel> Models { get; } = new();

    public PostModel Post(string title) => (PostModel)Models[title];

    public PageModel Page(string title) => (PageModel)Models[title];
}
