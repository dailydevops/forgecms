extern alias Benchmarks;

namespace NetEvolve.ForgeCMS.Tests.Integration.Benchmarks;

using System.Reflection;
using System.Text.Json;
using Benchmarks::NetEvolve.ForgeCMS.Benchmarks.Rendering;
using Benchmarks::NetEvolve.ForgeCMS.Benchmarks.Store;
using BenchmarkAttribute = BenchmarkDotNet.Attributes.BenchmarkAttribute;
using ParamsAttribute = BenchmarkDotNet.Attributes.ParamsAttribute;

/// <summary>Checks that the allocation budget files are valid and name every benchmark case (a method, and each parameter value).</summary>
public class BenchmarkBudgetTests
{
    [Test]
    [Arguments("Rendering")]
    [Arguments("Store")]
    public async Task BudgetFile_CoversEveryBenchmarkCase(string folder, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(folder);
        cancellationToken.ThrowIfCancellationRequested();
        var path = Path.Combine(
            RepositoryRoot(),
            "benchmarks",
            "NetEvolve.ForgeCMS.Benchmarks",
            folder,
            "budgets.json"
        );
        _ = await Assert.That(File.Exists(path)).IsTrue();
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(path, cancellationToken));
        var budgets = document.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value);

        var expected = Cases(folder == "Rendering" ? typeof(PageRenderingBenchmarks) : typeof(ContentStoreBenchmarks))
            .ToList();
        _ = await Assert
            .That(budgets.Keys.OrderBy(k => k, StringComparer.Ordinal))
            .IsEquivalentTo(expected.OrderBy(k => k, StringComparer.Ordinal));
        foreach (var budget in budgets.Values)
        {
            _ = await Assert.That(budget.GetProperty("maxAllocatedBytes").GetInt64()).IsGreaterThan(0);
            // Time budgets are not set yet (they wait for a default-job run on the CI runner).
            _ = await Assert.That(budget.TryGetProperty("maxMeanNanoseconds", out _)).IsFalse();
        }
    }

    private static IEnumerable<string> Cases(Type benchmarkClass)
    {
        var parameters = benchmarkClass
            .GetProperties()
            .Select(p => (p, p.GetCustomAttribute<ParamsAttribute>()))
            .Where(x => x.Item2 is not null)
            .ToList();
        foreach (
            var method in benchmarkClass.GetMethods().Where(m => m.GetCustomAttribute<BenchmarkAttribute>() is not null)
        )
        {
            if (parameters.Count == 0)
            {
                yield return method.Name;
                continue;
            }

            foreach (var (property, attribute) in parameters)
            {
                foreach (var value in attribute!.Values)
                {
                    yield return $"{method.Name}({property.Name}={value})";
                }
            }
        }
    }

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ForgeCMS.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("ForgeCMS.slnx not found above the test output.");
    }
}
