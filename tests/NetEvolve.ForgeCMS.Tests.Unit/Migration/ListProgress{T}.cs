namespace NetEvolve.ForgeCMS.Tests.Unit.Migration;

/// <summary>Collects progress reports synchronously, unlike <see cref="Progress{T}"/>.</summary>
internal sealed class ListProgress<T> : IProgress<T>
{
    public List<T> Items { get; } = [];

    public Action<T>? OnReport { get; set; }

    public void Report(T value)
    {
        Items.Add(value);
        OnReport?.Invoke(value);
    }
}
