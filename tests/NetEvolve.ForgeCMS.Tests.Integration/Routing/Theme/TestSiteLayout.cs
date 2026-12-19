namespace NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Test theme component for <see cref="SiteLayout"/>.</summary>
public sealed class TestSiteLayout : SiteLayout
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddMarkupContent(0, "<!DOCTYPE html>");
        builder.OpenElement(1, "html");
        builder.AddAttribute(2, "lang", Model.Language);
        builder.OpenElement(3, "head");
        builder.OpenElement(4, "title");
        builder.AddContent(5, Model.PageTitle);
        builder.CloseElement();
        if (Model.Head.CanonicalUrl is { } canonical)
        {
            builder.OpenElement(30, "link");
            builder.AddAttribute(31, "rel", "canonical");
            builder.AddAttribute(32, "href", canonical.AbsoluteUri);
            builder.CloseElement();
        }

        foreach (var alternate in Model.Head.Alternates)
        {
            builder.OpenElement(33, "link");
            builder.AddAttribute(34, "rel", "alternate");
            builder.AddAttribute(35, "hreflang", alternate.Language);
            builder.AddAttribute(36, "href", alternate.Url.AbsoluteUri);
            builder.CloseElement();
        }

        builder.CloseElement();
        builder.OpenElement(6, "body");
        if (Model.LanguageSwitcher is { } switcher)
        {
            builder.OpenElement(40, "nav");
            builder.AddAttribute(41, "class", "switcher");
            foreach (var language in switcher.Languages)
            {
                builder.OpenElement(42, "a");
                builder.AddAttribute(43, "hreflang", language.Language);
                builder.AddAttribute(44, "href", language.Url.OriginalString);
                if (language.IsCurrent)
                {
                    builder.AddAttribute(45, "aria-current", "true");
                }

                builder.AddContent(46, language.Name);
                builder.CloseElement();
            }

            builder.CloseElement();
        }

        builder.OpenElement(7, "header");
        builder.OpenComponent<ForgeTemplate>(8);
        builder.AddAttribute(9, nameof(ForgeTemplate.Slot), typeof(Header));
        builder.AddAttribute(10, nameof(ForgeTemplate.Model), Model.Header);
        builder.CloseComponent();
        builder.CloseElement();
        if (Model.Search is { } search)
        {
            builder.OpenComponent<ForgeTemplate>(50);
            builder.AddAttribute(
                51,
                nameof(ForgeTemplate.Slot),
                typeof(NetEvolve.ForgeCMS.Abstractions.Search.SearchForm)
            );
            builder.AddAttribute(52, nameof(ForgeTemplate.Model), search);
            builder.CloseComponent();
        }

        builder.OpenElement(11, "aside");
        builder.OpenComponent<ForgeTemplate>(12);
        builder.AddAttribute(13, nameof(ForgeTemplate.Slot), typeof(Sidebar));
        builder.AddAttribute(14, nameof(ForgeTemplate.Model), Model.Sidebar);
        builder.CloseComponent();
        builder.CloseElement();
        builder.OpenElement(15, "main");
        builder.AddContent(16, Model.Content);
        builder.CloseElement();
        builder.OpenElement(17, "footer");
        builder.OpenComponent<ForgeTemplate>(18);
        builder.AddAttribute(19, nameof(ForgeTemplate.Slot), typeof(Footer));
        builder.AddAttribute(20, nameof(ForgeTemplate.Model), Model.Footer);
        builder.CloseComponent();
        builder.CloseElement();
        builder.CloseElement();
        builder.CloseElement();
    }
}
