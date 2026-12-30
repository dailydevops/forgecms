namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.ContentTypes;

using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.ContentTypes;
using NetEvolve.ForgeCMS.Abstractions.Hosting;

public class ContentTypeBinderTests
{
    private enum Level
    {
        Low,
        High,
    }

    private sealed class Rich : IValidatableObject
    {
        public Level Priority { get; set; }

        public Level? Optional { get; set; }

        public int[] Numbers { get; set; } = [];

        public List<int> Scores { get; set; } = [];

        public DateTimeOffset? Date { get; set; }

        public bool Draft { get; set; }

        public int Order { get; set; }

        public string ReadOnly { get; } = "fixed";

        public string? Note { get; set; }

        IEnumerable<ValidationResult> IValidatableObject.Validate(ValidationContext validationContext)
        {
            if (Note == "whole")
            {
                yield return new ValidationResult("Whole item is invalid.");
            }

            if (Note == "dup")
            {
                yield return new ValidationResult("First.", [nameof(Note)]);
                yield return new ValidationResult("Second.", [nameof(Note)]);
            }
        }
    }

    private sealed class Builder(IServiceCollection services) : IForgeCmsBuilder
    {
        public IServiceCollection Services { get; } = services;
    }

    private static ContentItem Item(params (string Key, object? Value)[] meta) =>
        new()
        {
            Id = ContentId.New(),
            Collection = "rich",
            Path = new ContentPath("rich/a.md"),
            Title = "T",
            Draft = true,
            Order = 7,
            Metadata = meta.ToDictionary(m => m.Key, m => m.Value),
        };

    [Test]
    public async Task As_ConvertsEnumsAndCollections()
    {
        var rich = Item(
                ("priority", "high"),
                ("optional", "LOW"),
                ("numbers", new List<object?> { "1", 2 }),
                ("scores", new object?[] { 3, "4" }),
                ("note", null)
            )
            .As<Rich>();

        _ = await Assert.That(rich.Priority).IsEqualTo(Level.High);
        _ = await Assert.That(rich.Optional).IsEqualTo(Level.Low);
        _ = await Assert.That(rich.Numbers).IsEquivalentTo([1, 2]);
        _ = await Assert.That(rich.Scores).IsEquivalentTo([3, 4]);
        _ = await Assert.That(rich.Draft).IsTrue();
        _ = await Assert.That(rich.Order).IsEqualTo(7);
        _ = await Assert.That(rich.ReadOnly).IsEqualTo("fixed");
        _ = await Assert.That(rich.Note).IsNull();
    }

    [Test]
    public async Task As_UnconvertibleValues_ReportPerField()
    {
        var item = Item(("priority", "nope"), ("numbers", new List<object?> { "x" }), ("scores", "text"));

        var ex = Assert.Throws<ContentValidationException>(() => item.As<Rich>());

        _ = await Assert.That(ex.Errors.Select(e => e.Field).Order()).IsEquivalentTo(["Numbers", "Priority", "Scores"]);
    }

    [Test]
    public async Task As_ItemLevelValidationError_HasEmptyField()
    {
        var ex = Assert.Throws<ContentValidationException>(() => Item(("note", "whole")).As<Rich>());

        _ = await Assert.That(ex.Errors).HasSingleItem();
        _ = await Assert.That(ex.Errors[0].Field).IsEmpty();
        _ = await Assert.That(ex.Errors[0].Message).IsEqualTo("Whole item is invalid.");
    }

    [Test]
    public async Task As_SeveralErrorsForOneField_ReportsTheFieldOnce()
    {
        var ex = Assert.Throws<ContentValidationException>(() => Item(("note", "dup")).As<Rich>());

        _ = await Assert.That(ex.Errors).HasSingleItem();
        _ = await Assert.That(ex.Errors[0].Field).IsEqualTo("Note");
    }

    [Test]
    public async Task As_NullItem_Throws()
    {
        ContentItem item = null!;

        _ = await Assert.That(() => item.As<Rich>()).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Registry_NullItem_Throws() =>
        _ = await Assert.That(() => new ContentTypeRegistry().Validate(null!)).Throws<ArgumentNullException>();

    [Test]
    public async Task AddContentType_NullBuilder_Throws() =>
        _ = await Assert
            .That(() => ForgeCmsBuilderContentTypeExtensions.AddContentType<Rich>(null!, "rich"))
            .Throws<ArgumentNullException>();

    [Test]
    public async Task AddContentType_TwoTypes_ShareOneRegistry()
    {
        var services = new ServiceCollection();
        var builder = new Builder(services);

        _ = builder.AddContentType<Rich>("rich").AddContentType<Other>("other");
        using var provider = services.BuildServiceProvider();

        var registry = provider.GetRequiredService<ContentTypeRegistry>();
        _ = await Assert.That(registry.Types.Keys).IsEquivalentTo(["rich", "other"]);
        _ = await Assert.That(services.Count(d => d.ServiceType == typeof(ContentTypeRegistry))).IsEqualTo(1);
    }

    [Test]
    public async Task ContentValidationException_Constructors_KeepMessageAndEmptyErrors()
    {
        var inner = new InvalidOperationException("inner");

        var plain = new ContentValidationException();
        var message = new ContentValidationException("m");
        var wrapped = new ContentValidationException("m", inner);

        _ = await Assert.That(plain.Errors).IsEmpty();
        _ = await Assert.That(message.Message).IsEqualTo("m");
        _ = await Assert.That(wrapped.InnerException).IsSameReferenceAs(inner);
        _ = await Assert
            .That(() => new ContentValidationException(new ContentPath("a.md"), null!))
            .Throws<ArgumentNullException>();
    }

    private sealed class Other;
}
