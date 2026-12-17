namespace NetEvolve.ForgeCMS.Abstractions.Hosting;

using Microsoft.Extensions.DependencyInjection;

/// <summary>Builder returned by <c>AddForgeCms()</c>. Packages add their registration methods as extensions on this interface.</summary>
public interface IForgeCmsBuilder
{
    /// <summary>Gets the service collection ForgeCMS registers into.</summary>
    IServiceCollection Services { get; }
}
