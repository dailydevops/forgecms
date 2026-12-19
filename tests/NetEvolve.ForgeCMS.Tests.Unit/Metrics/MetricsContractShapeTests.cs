namespace NetEvolve.ForgeCMS.Tests.Unit.Metrics;

using NetEvolve.Extensions.TUnit;
using NetEvolve.ForgeCMS.Abstractions.Metrics;

/// <summary>
/// Guards the privacy rule of the metrics contract: no member can carry free text of a visitor (a search text, a
/// referrer, a user agent). The only text is the dictionary key, the page address the route index confirmed, which
/// the store bounds and checks; a numeric record cannot hold anything else.
/// </summary>
[UnitTest]
public sealed class MetricsContractShapeTests
{
    private static readonly Type[] Records =
    [
        typeof(MetricsBatch),
        typeof(MetricsQuery),
        typeof(MetricsDay),
        typeof(MetricsReport),
    ];

    [Test]
    public async Task PublicRecords_HaveNoStringMember_ExceptTheKeysOfPageViews()
    {
        var offenders = Records
            .SelectMany(t => t.GetProperties().Select(p => (t, p)))
            .Where(x => x.p.Name != "EqualityContract")
            .Where(x => x.p.PropertyType == typeof(string) || x.p.PropertyType == typeof(object))
            .Select(x => $"{x.t.Name}.{x.p.Name}")
            .ToList();

        _ = await Assert.That(offenders.Count).IsEqualTo(0);
    }

    [Test]
    public async Task PublicRecords_TextOnlyInPageViewsDictionaries()
    {
        var allowed = new[]
        {
            typeof(DateOnly),
            typeof(long),
            typeof(bool),
            typeof(IReadOnlyDictionary<string, long>),
            typeof(IReadOnlyList<MetricsDay>),
        };

        var others = Records
            .SelectMany(t => t.GetProperties())
            .Where(p => p.Name != "EqualityContract")
            .Where(p => !allowed.Contains(p.PropertyType))
            .Select(p => p.Name)
            .ToList();

        _ = await Assert.That(others.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Store_HasOnlyAddAndRead_WithTheseParameters()
    {
        var methods = typeof(IMetricsStore).GetMethods().OrderBy(m => m.Name, StringComparer.Ordinal).ToList();

        _ = await Assert.That(methods.Select(m => m.Name).ToList()).IsEquivalentTo(["AddAsync", "ReadAsync"]);
        _ = await Assert
            .That(methods.SelectMany(m => m.GetParameters()).Select(p => p.ParameterType).Distinct().Count())
            .IsEqualTo(3);
    }
}
