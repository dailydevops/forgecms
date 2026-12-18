namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Content;

using NetEvolve.ForgeCMS.Abstractions.Content;

public class PublishAtRulesTests
{
    [Test]
    [Arguments("2027-03-01", "2027-03-01T00:00:00+00:00")]
    [Arguments("2027-03-01T09:30", "2027-03-01T09:30:00+00:00")]
    [Arguments("2027-03-01T09:30:15", "2027-03-01T09:30:15+00:00")]
    [Arguments("2027-03-01T09:30:15.5", "2027-03-01T09:30:15.5+00:00")]
    [Arguments("2027-03-01T09:30:15Z", "2027-03-01T09:30:15+00:00")]
    [Arguments("2027-03-01T09:30:15+02:00", "2027-03-01T09:30:15+02:00")]
    [Arguments("2027-03-01T09:30-05:00", "2027-03-01T09:30:00-05:00")]
    public async Task TryParse_ValidValue_ReturnsTheInstant(string value, string expected)
    {
        var ok = PublishAtRules.TryParse(value, out var instant);

        _ = await Assert.That(ok).IsTrue();
        _ = await Assert
            .That(instant)
            .IsEqualTo(DateTimeOffset.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments(" ")]
    [Arguments("tomorrow")]
    [Arguments("2027-13-01")]
    [Arguments("2027-02-30")]
    [Arguments("2027-03-01 09:30")]
    [Arguments("03/01/2027")]
    [Arguments("2027")]
    [Arguments("2027-03-01T25:00")]
    [Arguments(" 2027-03-01")]
    public async Task TryParse_InvalidValue_ReturnsFalse(string? value) =>
        _ = await Assert.That(PublishAtRules.TryParse(value, out _)).IsFalse();

    [Test]
    public async Task TryParse_TooLongValue_ReturnsFalse()
    {
        var value = "2027-03-01T09:30:00" + new string('0', PublishAtRules.MaxLength);

        _ = await Assert.That(PublishAtRules.TryParse(value, out _)).IsFalse();
    }
}
