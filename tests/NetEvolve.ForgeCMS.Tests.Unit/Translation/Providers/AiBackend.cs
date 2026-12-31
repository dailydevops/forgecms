namespace NetEvolve.ForgeCMS.Tests.Unit.Translation.Providers;

using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;

/// <summary>A fake chat client that answers the translation prompt with a JSON array; <see cref="Replies"/> overrides single answers.</summary>
internal sealed partial class AiBackend : FakeBackend, IChatClient
{
    public Exception? Throw { get; set; }

    public Queue<string> Replies { get; } = new();

    public List<string> SystemPrompts { get; } = [];

    public List<ChatOptions?> Options { get; } = [];

    [GeneratedRegex(@"^Source language \(BCP 47\): (\S+)$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex SourceLine();

    [GeneratedRegex(@"^Target language \(BCP 47\): (\S+)$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex TargetLine();

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var list = messages.ToList();
        var system = list.Single(m => m.Role == ChatRole.System).Text;
        SystemPrompts.Add(system);
        Options.Add(options);
        var user = list.Single(m => m.Role == ChatRole.User).Text;
        var texts = JsonSerializer.Deserialize<string[]>(user)!;
        var outputs = Handle(
            texts,
            SourceLine().Match(system).Groups[1].Value,
            TargetLine().Match(system).Groups[1].Value
        );
        if (Throw is not null)
        {
            throw Throw;
        }

        if (TimesOut)
        {
            throw new TimeoutException($"timed out {Secret}");
        }

        if (FailStatus is { } status && Requests >= FailFromRequest)
        {
            throw new HttpRequestException($"invalid key {Secret}", null, status);
        }

        var text =
            Replies.Count > 0 ? Replies.Dequeue()
            : Malformed ? $"I cannot do that. {Secret}"
            : Json(outputs);
        return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, text)));
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default
    ) => throw new NotSupportedException();

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose() { }
}
