namespace NetEvolve.ForgeCMS.Benchmarks.Store;

using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Toolchains.InProcess.Emit;

/// <summary>A short job (3 warm-up and 3 measured iterations, one launch) that runs in process, so the large store cases stay cheap.</summary>
internal sealed class ShortInProcessConfig : ManualConfig
{
    public ShortInProcessConfig() => AddJob(Job.ShortRun.WithToolchain(InProcessEmitToolchain.Instance));
}
