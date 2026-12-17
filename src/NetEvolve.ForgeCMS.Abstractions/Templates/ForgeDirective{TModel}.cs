namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Base class of every directive slot. A directive is a normal slot that the directive API accepts exclusively.</summary>
/// <typeparam name="TModel">The model the directive renders.</typeparam>
public abstract class ForgeDirective<TModel> : ForgeTemplate<TModel>
    where TModel : ForgeModel;
