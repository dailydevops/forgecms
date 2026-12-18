namespace NetEvolve.ForgeCMS.Tests.Unit.Uploads;

internal readonly record struct ScanCall(Stream Content, CancellationToken Token);
