namespace NetEvolve.ForgeCMS.Uploads;

/// <summary>An upload that passed the check: its bytes and the media type derived from its signature.</summary>
internal readonly record struct ValidatedUpload(byte[] Buffer, int Length, string ContentType)
{
    internal MemoryStream OpenRead() => new(Buffer, 0, Length, writable: false);
}
