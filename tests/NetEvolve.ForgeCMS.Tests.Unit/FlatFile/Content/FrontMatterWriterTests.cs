namespace NetEvolve.ForgeCMS.Tests.Unit.FlatFile.Content;

using NetEvolve.ForgeCMS.FlatFile.Content;

public class FrontMatterWriterTests
{
    [Test]
    public async Task Write_ThenRead_RoundTripsAllFields()
    {
        var id = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var values = new Dictionary<string, object?>
        {
            ["id"] = id.ToString(),
            ["title"] = "Release: 1.0",
            ["date"] = new DateTimeOffset(2027, 1, 15, 10, 30, 0, TimeSpan.FromHours(2)),
            ["order"] = 3,
            ["draft"] = true,
            ["numberLike"] = "123",
            ["boolLike"] = "true",
            ["flag"] = false,
            ["count"] = 5L,
            ["ratio"] = 1.5d,
            ["tags"] = new List<object?> { "a", "b" },
            ["nested"] = new Dictionary<string, object?> { ["k"] = "v" },
            ["none"] = null,
        };
        var read = FrontMatterReader.Read(FrontMatterWriter.Write(Doc(values, "# Body\n")));

        _ = await Assert.That(read.Id).IsEqualTo(id);
        _ = await Assert.That(read.Title).IsEqualTo("Release: 1.0");
        _ = await Assert.That(read.Date).IsEqualTo(new DateTimeOffset(2027, 1, 15, 10, 30, 0, TimeSpan.FromHours(2)));
        _ = await Assert.That(read.Order).IsEqualTo(3);
        _ = await Assert.That(read.Draft).IsTrue();
        _ = await Assert.That(read.Body).IsEqualTo("# Body\n");
        _ = await Assert.That(read.Metadata["numberLike"]).IsEqualTo("123");
        _ = await Assert.That(read.Metadata["boolLike"]).IsEqualTo("true");
        _ = await Assert.That((bool)read.Metadata["flag"]!).IsFalse();
        _ = await Assert.That(read.Metadata["count"]).IsEqualTo(5L);
        _ = await Assert.That(read.Metadata["ratio"]).IsEqualTo(1.5d);
        _ = await Assert.That(((IReadOnlyList<object?>)read.Metadata["tags"]!)[0]).IsEqualTo("a");
        _ = await Assert.That(((IReadOnlyDictionary<string, object?>)read.Metadata["nested"]!)["k"]).IsEqualTo("v");
        _ = await Assert.That(read.Metadata["none"]).IsNull();
    }

    [Test]
    public async Task Write_NoValues_WritesBodyOnly() =>
        _ = await Assert.That(FrontMatterWriter.Write(Doc([], "Body"))).IsEqualTo("Body");

    private static FrontMatterDocument Doc(Dictionary<string, object?> values, string body) =>
        new(null, null, null, null, false, values, values, body);
}
