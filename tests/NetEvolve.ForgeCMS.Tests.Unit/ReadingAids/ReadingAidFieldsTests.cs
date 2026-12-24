namespace NetEvolve.ForgeCMS.Tests.Unit.ReadingAids;

using NetEvolve.ForgeCMS.ReadingAids;

public class ReadingAidFieldsTests
{
    private static Dictionary<string, object?> Meta(string key, object? value) => new() { [key] = value };

    [Test]
    [Arguments(true, true, false)]
    [Arguments(false, false, false)]
    [Arguments("true", true, false)]
    [Arguments("FALSE", false, false)]
    [Arguments("yes", false, true)]
    [Arguments(1, false, true)]
    [Arguments("", false, true)]
    [Arguments(null, false, true)]
    public async Task ShowToc_IsABoolean_ElseInvalid(object? value, bool shown, bool invalid)
    {
        var result = ReadingAidFields.ShowToc(Meta("showToc", value));

        _ = await Assert.That(result.Show).IsEqualTo(shown);
        _ = await Assert.That(result.Invalid).IsEqualTo(invalid);
    }

    [Test]
    public async Task ShowToc_IsOffWhenAbsent()
    {
        var result = ReadingAidFields.ShowToc(new Dictionary<string, object?>());

        _ = await Assert.That(result.Show).IsFalse();
        _ = await Assert.That(result.Invalid).IsFalse();
    }

    [Test]
    public async Task Series_NameIsTrimmed_OrderIsOptional()
    {
        var meta = new Dictionary<string, object?> { ["series"] = "  Learning Rust  ", ["seriesOrder"] = 3 };

        var result = ReadingAidFields.Series(meta);

        _ = await Assert.That(result.Name).IsEqualTo("Learning Rust");
        _ = await Assert.That(result.Order).IsEqualTo(3);
        _ = await Assert.That(result.NameInvalid || result.OrderInvalid).IsFalse();
    }

    [Test]
    public async Task Series_WithoutAnyKey_IsNoSeriesAndNotInvalid()
    {
        var result = ReadingAidFields.Series(new Dictionary<string, object?>());

        _ = await Assert.That(result.Name).IsNull();
        _ = await Assert.That(result.NameInvalid || result.OrderInvalid).IsFalse();
    }

    [Test]
    [Arguments(5)]
    [Arguments("")]
    [Arguments("   ")]
    [Arguments(null)]
    public async Task Series_NameThatIsNoText_OrEmpty_IsInvalid(object? value)
    {
        var result = ReadingAidFields.Series(Meta("series", value));

        _ = await Assert.That(result.Name).IsNull();
        _ = await Assert.That(result.NameInvalid).IsTrue();
    }

    [Test]
    public async Task Series_NameOf100Characters_Passes_101IsInvalid()
    {
        var ok = ReadingAidFields.Series(Meta("series", new string('a', 100)));
        var tooLong = ReadingAidFields.Series(Meta("series", new string('a', 101)));

        _ = await Assert.That(ok.Name?.Length).IsEqualTo(100);
        _ = await Assert.That(tooLong.NameInvalid).IsTrue();
        _ = await Assert.That(tooLong.Name).IsNull();
    }

    [Test]
    [Arguments(7, 7)]
    [Arguments(-2, -2)]
    [Arguments(4L, 4)]
    [Arguments("12", 12)]
    public async Task SeriesOrder_IsAnInteger(object value, int expected)
    {
        var meta = new Dictionary<string, object?> { ["series"] = "S", ["seriesOrder"] = value };

        var result = ReadingAidFields.Series(meta);

        _ = await Assert.That(result.Order).IsEqualTo(expected);
        _ = await Assert.That(result.OrderInvalid).IsFalse();
    }

    [Test]
    [Arguments("x")]
    [Arguments(1.5)]
    [Arguments(5_000_000_000L)]
    [Arguments(true)]
    [Arguments(null)]
    public async Task SeriesOrder_ThatIsNoInteger_IsInvalid_AndTheSeriesIsDropped(object? value)
    {
        var meta = new Dictionary<string, object?> { ["series"] = "S", ["seriesOrder"] = value };

        var result = ReadingAidFields.Series(meta);

        _ = await Assert.That(result.OrderInvalid).IsTrue();
        _ = await Assert.That(result.Name).IsNull();
    }
}
