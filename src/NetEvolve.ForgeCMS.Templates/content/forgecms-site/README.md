# ForgeSiteProject

A ForgeCMS site created with `dotnet new forgecms-site`.

```bash
dotnet run
```

What is in it:

- `Program.cs` composes the site: flat-file content, the default theme and the registrations below.
- `PostFrontMatter` is the content type of the collection `posts` (`AddContentType`).
- `FooterSettings` is the settings section `footer` (`AddSiteSettings`); its values are in `content/forgecms.yaml`.
- `FooterNoteEnricher` attaches the footer note to the footer model (`AddModelEnricher`); `SiteFooter.razor` renders it.
- `ContactForm` and `ContactFormComponent.razor` are the contact form (`AddForm`) on the page `content/pages/contact.md`. The texts are resources rendered with `ForgeTexts` (English and German).
- `content/` holds the pages and one sample post.

The audit log is written below the temporary directory of the machine. Set `Audit.DataDirectory` in `Program.cs` to a persistent directory outside the project before you run the site for real.
