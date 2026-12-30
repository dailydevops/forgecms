namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.ContentTypes;

using System.ComponentModel.DataAnnotations;
using Bunit;
using Microsoft.AspNetCore.Components;
using NetEvolve.ForgeCMS.Admin.ContentTypes;

public class ContentTypeFormTests
{
    [Test]
    public async Task Fields_AreGeneratedFromTheType()
    {
        var fields = ContentTypeFields.For(typeof(FormProduct));

        _ = await Assert
            .That(fields.Select(f => f.InputType))
            .IsEquivalentTo(["text", "number", "checkbox", "date", "select"]);
        _ = await Assert.That(fields[0].Label).IsEqualTo("Article number");
        _ = await Assert.That(fields[0].Required).IsTrue();
    }

    [Test]
    public async Task Form_RendersOneControlPerField_Snapshot()
    {
        using var context = new BunitContext();
        var cut = context.Render<ContentTypeForm>(p =>
            p.Add(c => c.ContentType, typeof(FormProduct))
                .Add(c => c.Values, new Dictionary<string, object?> { ["Sku"] = "A-1" })
        );

        _ = await Verify(cut.Markup, "html");
    }

    [Test]
    public async Task Form_Change_WritesTheValue()
    {
        using var context = new BunitContext();
        var values = new Dictionary<string, object?>();
        var cut = context.Render<ContentTypeForm>(p =>
            p.Add(c => c.ContentType, typeof(FormProduct)).Add(c => c.Values, values)
        );

        await cut.Find("#ct-Sku").ChangeAsync(new ChangeEventArgs { Value = "B-2" });
        await cut.Find("#ct-Featured").ChangeAsync(new ChangeEventArgs { Value = true });

        _ = await Assert.That(values["Sku"]).IsEqualTo("B-2");
        _ = await Assert.That(values["Featured"]).IsTrue();
    }
}
