namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

using System.ComponentModel.DataAnnotations;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.ContentTypes;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Admin.Content;

public class ContentEditPageValidationTests
{
    private sealed class Post
    {
        [Required]
        public string? Summary { get; set; }
    }

    private sealed class Builder(IServiceCollection services) : IForgeCmsBuilder
    {
        public IServiceCollection Services { get; } = services;
    }

    [Test]
    public async Task New_Save_InvalidForContentType_ShowsFieldErrorsAndStoresNothing()
    {
        using var host = new ContentTestHost();
        _ = new Builder(host.Context.Services).AddContentType<Post>("blog");
        var cut = host.Context.Render<ContentEditPage>(p =>
            p.Add(c => c.Collection, "blog").Add(c => c.PreviewDebounce, TimeSpan.Zero)
        );
        await cut.Find("#title").InputAsync(new ChangeEventArgs { Value = "First" });

        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(cut.Find("[data-content-type-errors]").TextContent).Contains("Summary");
        _ = await Assert.That(await host.Store.GetAsync(new ContentPath("blog/first.md"), default)).IsNull();
    }
}
