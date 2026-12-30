namespace ForgePluginProject;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>The slot of the <c>greeting</c> directive. A host can replace its component with <c>ReplaceTemplate</c>.</summary>
public abstract class GreetingDirective : ForgeDirective<GreetingModel>;
