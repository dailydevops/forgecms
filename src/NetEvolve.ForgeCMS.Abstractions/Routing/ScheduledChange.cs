namespace NetEvolve.ForgeCMS.Abstractions.Routing;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>One item whose visibility changed because of its <c>publishAt</c>, see <see cref="ReEvaluation"/>.</summary>
/// <param name="Id">The identifier of the item.</param>
/// <param name="Path">The content path of the item.</param>
/// <param name="IsPublic"><see langword="true"/> when the item became visible; <see langword="false"/> when it is hidden again (a clock that went back).</param>
public sealed record ScheduledChange(ContentId Id, ContentPath Path, bool IsPublic);
