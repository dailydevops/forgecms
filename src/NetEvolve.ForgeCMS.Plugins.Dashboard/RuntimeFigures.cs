namespace NetEvolve.ForgeCMS.Plugins.Dashboard;

/// <summary>The technical figures since the start of the host; a figure the runtime has not reported yet is <see langword="null"/>.</summary>
/// <param name="WorkingSetBytes">The working set of the process.</param>
/// <param name="AllocatedBytes">The bytes allocated on the GC heap in total.</param>
/// <param name="Gen0Collections">Collections of generation 0.</param>
/// <param name="Gen1Collections">Collections of generation 1.</param>
/// <param name="Gen2Collections">Collections of generation 2.</param>
/// <param name="Threads">The thread pool threads.</param>
/// <param name="QueueLength">The work items waiting in the thread pool.</param>
/// <param name="Requests">The requests that finished.</param>
/// <param name="MeanRequestMilliseconds">The mean duration of a request, if there was one.</param>
/// <param name="ActiveRequests">The requests being served right now.</param>
internal sealed record RuntimeFigures(
    long? WorkingSetBytes,
    long? AllocatedBytes,
    long? Gen0Collections,
    long? Gen1Collections,
    long? Gen2Collections,
    long? Threads,
    long? QueueLength,
    long Requests,
    double? MeanRequestMilliseconds,
    long ActiveRequests
);
