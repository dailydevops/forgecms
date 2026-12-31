namespace NetEvolve.ForgeCMS.Translation.AI;

using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

/// <summary>Options of the chat-client translation provider, bound from the host configuration section <c>ForgeCms:Translation:AI</c>.</summary>
public sealed class AiTranslationOptions
{
    /// <summary>The configuration section the options are bound from.</summary>
    public const string SectionName = "ForgeCms:Translation:AI";

    /// <summary>Gets or sets the model id sent with each request; when empty the default model of the registered chat client is used.</summary>
    public string? ModelId { get; set; }

    /// <summary>Gets or sets the most characters of source text one request carries. The default is 6000; a single longer segment is sent alone.</summary>
    public int MaxBatchCharacters { get; set; } = 6000;
}
