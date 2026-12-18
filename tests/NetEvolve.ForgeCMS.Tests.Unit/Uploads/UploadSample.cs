namespace NetEvolve.ForgeCMS.Tests.Unit.Uploads;

internal sealed record UploadSample(string Name, string Extension, string ContentType, byte[] Bytes, int MinLength);
