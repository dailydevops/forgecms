namespace NetEvolve.ForgeCMS.Tests.Unit.Markdown.Directives;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Markdown;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;

internal sealed class DirectiveTestHost : IDisposable
{
    private readonly ServiceProvider _provider;

    public DirectiveTestHost(bool disableHtml = false, Action<IForgeCmsBuilder>? configure = null)
    {
        var services = new ServiceCollection();
        _ = services.AddLogging(b => b.AddProvider(Logs));
        var builder = services.AddForgeCms(o => o.DisableHtml = disableHtml).UseTempAuditDirectory();
        configure?.Invoke(builder);
        _provider = services.BuildServiceProvider();
    }

    public LogSink Logs { get; } = new();

    public IServiceProvider Services => _provider;

    public async Task<string> RenderAsync(string markdown, CancellationToken cancellationToken) =>
        await _provider.GetRequiredService<IMarkdownRenderer>().RenderAsync(markdown, cancellationToken);

    public void Dispose() => _provider.Dispose();

    internal sealed class LogSink : ILoggerProvider
    {
        public List<string> Warnings { get; } = [];

        public ILogger CreateLogger(string categoryName) => new SinkLogger(Warnings);

        public void Dispose() { }

        private sealed class SinkLogger(List<string> warnings) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter
            )
            {
                if (logLevel == LogLevel.Warning)
                {
                    warnings.Add(formatter(state, exception));
                }
            }
        }
    }
}
