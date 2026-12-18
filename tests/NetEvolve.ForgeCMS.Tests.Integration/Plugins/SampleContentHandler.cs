namespace NetEvolve.ForgeCMS.Tests.Integration.Plugins;

using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.Pulse.Extensibility;

/// <summary>An event handler of the sample plugin; counts the events and can be told to fail.</summary>
public sealed class SampleContentHandler : IEventHandler<ContentChanged>
{
    private int _handled;

    public int Handled => Volatile.Read(ref _handled);

    public bool Fail { get; set; }

    public Task HandleAsync(ContentChanged message, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = Interlocked.Increment(ref _handled);
        return Fail ? throw new InvalidOperationException("synthetic handler failure") : Task.CompletedTask;
    }
}
