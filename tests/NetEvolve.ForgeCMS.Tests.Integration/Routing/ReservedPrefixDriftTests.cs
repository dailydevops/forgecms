namespace NetEvolve.ForgeCMS.Tests.Integration.Routing;

using System.Reflection;
using NetEvolve.ForgeCMS.FlatFile.Lookup;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.ForgeCMS.Tests.Contracts.Routing;

/// <summary>The fixed reserved prefixes live in three private lists; this keeps them from drifting apart.</summary>
public class ReservedPrefixDriftTests
{
    private static string[] Read(Type type, string field) =>
        (string[])type.GetField(field, BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;

    [Test]
    public async Task FixedReservedPrefixes_AreTheSameInRoutingAndBothIndexes()
    {
        var routing = Read(typeof(ReservedPathPolicy), "Fixed").Select(p => p[1..]).Order().ToArray();
        var flatFile = Read(typeof(PermalinkRules), "Reserved").Order().ToArray();
        var inMemory = Read(typeof(InMemoryContentRouteIndex), "Reserved").Order().ToArray();

        _ = await Assert.That(routing).IsNotEmpty();
        _ = await Assert.That(flatFile).IsEquivalentTo(routing);
        _ = await Assert.That(inMemory).IsEquivalentTo(routing);
    }
}
