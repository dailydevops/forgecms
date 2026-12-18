namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Slot: posts related to a post. Optional; a theme or the core may provide the component.</summary>
[OptionalSlot]
public abstract class RelatedPosts : ForgeTemplate<RelatedPostsModel>;
