namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.ContentTypes;

using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.ContentTypes;
using NetEvolve.ForgeCMS.Abstractions.Hosting;

public class ContentTypeTests
{
    private sealed class Product
    {
        [Required]
        public string? Sku { get; set; }

        [Range(1, 100)]
        public int Stock { get; set; }

        public decimal? Price { get; set; }

        public bool Featured { get; set; }

        public IReadOnlyList<string> Tags { get; set; } = [];

        public string? Title { get; set; }
    }

    private sealed class Builder(IServiceCollection services) : IForgeCmsBuilder
    {
        public IServiceCollection Services { get; } = services;
    }

    private static ContentItem Item(string path, params (string Key, object? Value)[] meta) =>
        new()
        {
            Id = ContentId.New(),
            Collection = "products",
            Path = new ContentPath(path),
            Title = "Fallback title",
            Metadata = meta.ToDictionary(m => m.Key, m => m.Value),
        };

    [Test]
    public async Task As_ValidFrontMatter_BindsTypedValues()
    {
        var item = Item(
            "products/a.md",
            ("sku", "A-1"),
            ("stock", 5),
            ("price", "9.5"),
            ("featured", true),
            ("tags", new List<object?> { "x", "y" })
        );

        var product = item.As<Product>();

        _ = await Assert.That(product.Sku).IsEqualTo("A-1");
        _ = await Assert.That(product.Stock).IsEqualTo(5);
        _ = await Assert.That(product.Price).IsEqualTo(9.5m);
        _ = await Assert.That(product.Featured).IsTrue();
        _ = await Assert.That(product.Tags).IsEquivalentTo(["x", "y"]);
        _ = await Assert.That(product.Title).IsEqualTo("Fallback title");
    }

    [Test]
    public async Task As_InvalidFrontMatter_ReportsFieldAndFile()
    {
        var item = Item("products/bad.md", ("stock", 500), ("price", "abc"));

        var ex = Assert.Throws<ContentValidationException>(() => item.As<Product>());

        _ = await Assert.That(ex.Path.Value).IsEqualTo("products/bad.md");
        var fields = ex.Errors.Select(e => e.Field).Order().ToArray();
        _ = await Assert.That(fields).IsEquivalentTo(["Price", "Sku", "Stock"]);
        _ = await Assert.That(ex.Message).Contains("products/bad.md").And.Contains("Stock");
    }

    [Test]
    public async Task Registry_Validate_UsesTheTypeNamedLikeTheCollection()
    {
        var services = new ServiceCollection();
        _ = new Builder(services).AddContentType<Product>("products");
        using var provider = services.BuildServiceProvider();
        var registry = provider.GetRequiredService<ContentTypeRegistry>();

        var errors = registry.Validate(Item("products/bad.md"));
        var other = registry.Validate(Item("products/x.md") with { Collection = "posts" });

        _ = await Assert.That(errors.Select(e => e.Field)).IsEquivalentTo(["Sku", "Stock"]);
        _ = await Assert.That(other).IsEmpty();
    }

    [Test]
    public async Task AddContentType_SameNameOtherType_Throws()
    {
        var builder = new Builder(new ServiceCollection());
        _ = builder.AddContentType<Product>("products");

        _ = builder.AddContentType<Product>("products");
        _ = await Assert.That(() => builder.AddContentType<Other>("products")).Throws<ArgumentException>();
        _ = await Assert.That(() => builder.AddContentType<Product>(" ")).Throws<ArgumentException>();
    }

    private sealed class Other;
}
