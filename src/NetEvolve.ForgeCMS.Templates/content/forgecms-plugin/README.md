# ForgePluginProject

A ForgeCMS plugin created with `dotnet new forgecms-plugin`. It compiles against `NetEvolve.ForgeCMS.Abstractions` only.

- `GreetingPlugin` adds the directive `::greeting{name="Ada"}`.
- `DefaultGreeting.razor` renders it with `ForgeTexts`: English in `GreetingTexts.resx`, German in `GreetingTexts.de.resx`.
- A host adds the plugin with `builder.Services.AddForgeCms().AddGreeting()`.
