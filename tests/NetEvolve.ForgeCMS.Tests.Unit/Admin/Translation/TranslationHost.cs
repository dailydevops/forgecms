namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Translation;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Translation;
using NetEvolve.ForgeCMS.Admin.Translation;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

/// <summary>The role host with a multilingual site and translation providers.</summary>
internal sealed class TranslationHost : IDisposable
{
    public TranslationHost(string? role = RoleHost.AuthorClaim, int providers = 1)
    {
        Roles = new RoleHost(role);
        for (var i = 0; i < providers; i++)
        {
            Providers.Add(new FakeTranslationProvider(i == 0 ? "Fake Translator" : $"Other Translator {i}"));
        }

        _ = Roles
            .Context.Services.AddSingleton<ISiteConfigurationProvider>(new LanguageSite())
            .AddForgeAdminTranslation();
        foreach (var provider in Providers)
        {
            _ = Roles.Context.Services.AddSingleton<ITranslationProvider>(provider);
        }
    }

    private static readonly string[] Tags = ["a"];

    public RoleHost Roles { get; }

    public List<FakeTranslationProvider> Providers { get; } = [];

    public FakeTranslationProvider Provider => Providers[0];

    public TranslationWorkflow Workflow => Roles.Context.Services.GetRequiredService<TranslationWorkflow>();

    public async Task<ContentItem> SeedAsync(string path = "blog/hello.md") =>
        await Roles.SeedAsync(
            "hello",
            "author-1",
            draft: false,
            metadata: new Dictionary<string, object?>
            {
                ["description"] = "A short description",
                ["tags"] = Tags,
                ["permalink"] = "/custom",
            },
            path: path
        );

    public void Dispose() => Roles.Dispose();
}
