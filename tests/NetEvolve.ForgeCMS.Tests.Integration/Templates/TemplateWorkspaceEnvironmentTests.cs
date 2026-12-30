namespace NetEvolve.ForgeCMS.Tests.Integration.Templates;

public sealed class TemplateWorkspaceEnvironmentTests
{
    [Test]
    public async Task StripCoverageProfiler_RemovesProfilerVariables_KeepsOthers(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var environment = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["CODE_COVERAGE_DATA_PREFIX"] = "x",
            ["CODE_COVERAGE_FLAGS"] = "7",
            ["CODE_COVERAGE_PIPE_COUNT"] = "1",
            ["CODE_COVERAGE_PIPE_PATH"] = "x",
            ["CODE_COVERAGE_SESSION_NAME"] = "x",
            ["CORECLR_ENABLE_PROFILING"] = "1",
            ["CORECLR_PROFILER"] = "{x}",
            ["CORECLR_PROFILER_PATH_64"] = "x",
            ["COR_ENABLE_PROFILING"] = "1",
            ["MicrosoftInstrumentationEngine_ConfigPath64_VanguardInstrumentationProfiler"] = "x",
            ["MicrosoftInstrumentationEngine_DisableCodeSignatureValidation"] = "1",
            ["DOTNET_ROOT_X64"] = "/usr/share/dotnet",
            ["PATH"] = "/usr/bin",
        };

        TemplateWorkspace.StripCoverageProfiler(environment);

        _ = await Assert
            .That(environment.Keys.Order(StringComparer.Ordinal))
            .IsEquivalentTo(["DOTNET_ROOT_X64", "PATH"]);
    }

    [Test]
    public async Task CreateStartInfo_CarriesNoProfilerVariables(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var start = TemplateWorkspace.CreateStartInfo(Path.GetTempPath(), ["--version"]);

        var leaked = start.Environment.Keys.Where(TemplateWorkspace.IsCoverageProfilerVariable).ToArray();
        _ = await Assert.That(leaked).IsEmpty();
    }
}
