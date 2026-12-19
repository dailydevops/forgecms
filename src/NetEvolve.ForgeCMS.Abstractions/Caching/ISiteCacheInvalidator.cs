namespace NetEvolve.ForgeCMS.Abstractions.Caching;

/// <summary>
/// Lets a plugin drop every cached rendered page, for example after a background service has fetched new data that a
/// directive of the plugin shows. The core registers the implementation as a singleton; plugins call it and never
/// implement it.
/// </summary>
/// <remarks>
/// <para>
/// The call drops all rendered pages including feeds and the sitemap, and the files of static on demand (those first,
/// then the page cache). It has the same effect on these caches as a change of the site configuration, but publishes no
/// content event, writes no audit entry and does not rebuild the search index. Markdown fragments stay cached.
/// </para>
/// <para>
/// Update the data first, then call. A render that started before the call may still keep the old data until the next
/// invalidation.
/// </para>
/// <para>
/// Calls are rate limited. The first call clears at once; calls within the following 60 seconds are merged into exactly
/// one more clear at the end of that time, so the last change is never lost. The returned task completes when the call is
/// accepted; a merged or delayed call is not visible to the caller.
/// </para>
/// </remarks>
public interface ISiteCacheInvalidator
{
    /// <summary>Drops every cached rendered page and every file of static on demand.</summary>
    /// <param name="cancellationToken">
    /// Cancels the call before it starts. A delayed clear runs without it.
    /// </param>
    /// <returns>A task that completes when the call is accepted. A failure of the cache or the file system is logged and never thrown.</returns>
    /// <exception cref="OperationCanceledException">The token was already cancelled when the method was called.</exception>
    Task InvalidateAllAsync(CancellationToken cancellationToken = default);
}
