using ForgeSiteProject;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.Abstractions.ContentTypes;
using NetEvolve.ForgeCMS.Abstractions.Forms;
using NetEvolve.ForgeCMS.Abstractions.Settings;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Enrichers;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.Forms;
using NetEvolve.ForgeCMS.Http;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.ForgeCMS.SecurityHeaders;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Theme.Standard;
using NetEvolve.ForgeCMS.Theming;

var builder = WebApplication.CreateBuilder(args);

// The content root is ./content; set ForgeCms__ContentRoot to change it. The audit log needs a directory outside the
// project directory, the content root and wwwroot: use a persistent location for a real site.
builder
    .Services.AddForgeCms(o => o.Audit.DataDirectory = Path.Combine(Path.GetTempPath(), "ForgeSiteProject-audit"))
    .AddFlatFileStore()
    .AddForgeCmsTheme<DefaultTheme>()
    // Content type: the front matter of the collection "posts" is bound to PostFrontMatter and validated.
    .AddContentType<PostFrontMatter>("posts")
    // Settings: the section "footer" of forgecms.yaml is bound to FooterSettings and editable in the admin.
    .AddSiteSettings<FooterSettings>("footer")
    // Enricher: attaches the footer note to the model of the footer, which SiteFooter then renders.
    .AddModelEnricher<FooterModel, FooterNoteEnricher>()
    .ReplaceTemplate<Footer, SiteFooter>()
    // Form: put it on a page with :::form{name="contact"}. The core stores nothing: handle the event FormSubmitted.
    .AddForm<ContactForm>("contact")
    .ReplaceTemplate<FormTemplate<ContactForm>, ContactFormComponent>();

var app = builder.Build();

app.UseForgeCmsSecurityHeaders();
app.UseRouting();
app.UseForgeCmsCompression();
app.MapStaticAssets();
app.MapForgeCms();

await app.RunAsync();
