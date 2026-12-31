namespace NetEvolve.ForgeCMS.Tests.Unit.Translation.Providers;

using System.Net;
using System.Text.Json;

/// <summary>Scripted behavior and recorded requests shared by the fake backends of all three providers.</summary>
internal abstract class FakeBackend
{
    /// <summary>A synthetic secret; every fake error carries it so the tests can prove that it is never copied into a reason or a log.</summary>
    public const string Secret = "synthetic-secret-key-0042";

    public Func<string, string> Translate { get; set; } = static s => "t:" + s;

    public HttpStatusCode? FailStatus { get; set; }

    public int FailFromRequest { get; set; } = 1;

    public bool Malformed { get; set; }

    public bool TimesOut { get; set; }

    public bool WrongCount { get; set; }

    public List<IReadOnlyList<string>> Batches { get; } = [];

    public string? Source { get; protected set; }

    public string? Target { get; protected set; }

    public int Requests => Batches.Count;

    /// <summary>Records one request and returns the translated texts, or throws or flags the scripted failure.</summary>
    protected IReadOnlyList<string> Handle(IReadOnlyList<string> texts, string? source, string? target)
    {
        Batches.Add(texts);
        (Source, Target) = (source, target);
        var outputs = texts.Select(Translate).ToList();
        if (WrongCount && outputs.Count > 0)
        {
            outputs.RemoveAt(outputs.Count - 1);
        }

        return outputs;
    }

    protected static string Json(IReadOnlyList<string> values) => JsonSerializer.Serialize(values);
}
