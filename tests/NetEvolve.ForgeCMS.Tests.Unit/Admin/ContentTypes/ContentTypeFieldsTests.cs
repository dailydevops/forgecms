namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.ContentTypes;

using Bunit;
using Microsoft.AspNetCore.Components;
using NetEvolve.ForgeCMS.Admin.ContentTypes;

public class ContentTypeFieldsTests
{
    private sealed class Mixed
    {
        public DateTime When { get; set; }

        public DateTimeOffset? At { get; set; }

        public char Letter { get; set; }

        public decimal Money { get; set; }

        public string ReadOnly { get; } = string.Empty;
    }

    [Test]
    public async Task For_MapsInputTypesAndOptions()
    {
        _ = new Mixed().ReadOnly;
        var mixed = ContentTypeFields.For(typeof(Mixed));
        var product = ContentTypeFields.For(typeof(FormProduct));

        _ = await Assert.That(mixed.Select(f => f.InputType)).IsEquivalentTo(["date", "date", "text", "number"]);
        _ = await Assert.That(mixed[0].Label).IsEqualTo("When");
        _ = await Assert.That(mixed[0].Required).IsFalse();
        _ = await Assert.That(product[4].Options).IsEquivalentTo(["Low", "High"]);
        _ = await Assert.That(product[0].Options).IsEmpty();
    }

    [Test]
    public async Task For_NullType_Throws() =>
        _ = await Assert.That(() => ContentTypeFields.For(null!)).Throws<ArgumentNullException>();

    [Test]
    public async Task Form_SelectAndTextAndCheckbox_WriteValues()
    {
        using var context = new BunitContext();
        var values = new Dictionary<string, object?> { ["Priority"] = "High", ["Featured"] = true };
        var cut = context.Render<ContentTypeForm>(p =>
            p.Add(c => c.ContentType, typeof(FormProduct)).Add(c => c.Values, values)
        );

        await cut.Find("#ct-Priority").ChangeAsync(new ChangeEventArgs { Value = "Low" });
        await cut.Find("#ct-Stock").ChangeAsync(new ChangeEventArgs { Value = null });
        await cut.Find("#ct-Featured").ChangeAsync(new ChangeEventArgs { Value = false });

        _ = await Assert.That(values["Priority"]).IsEqualTo("Low");
        _ = await Assert.That(values["Stock"]).IsNull();
        _ = await Assert.That(values["Featured"]).IsFalse();
    }
}
