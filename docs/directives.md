# Directives

A directive puts a component into Markdown. It is written with colons and attributes and rendered through a template slot, so a theme or your own component decides the markup.

```markdown
:::note{kind="tip"}
Edit this file while the sample runs and the browser reloads.
:::

::alert{level="info"}
```

## Syntax

| Form | Written as | Content |
| --- | --- | --- |
| Container | `:::name{attr="value"}` ... closing `:::` | Markdown inside is rendered and passed to the component |
| Leaf | `::name{attr="value"}` on a line of its own | none |

- The name has letters, digits and `-` only. Attributes are written like generic attributes: `{kind="tip"}`.
- Containers can be nested. A page may use at most 8 nesting levels and 256 directives. Beyond that the rest is rendered as text and the diagnostics report `DirectiveLimit`.
- A directive name that is not registered in the host is not an error at start: it is rendered as plain text (the opening and closing fence are shown) and reported once per page as `UnknownDirective`. Nothing else on the page is affected.
- The markup the renderer uses internally (`<forge-directive>`) is reserved. Text that looks like it, written by hand, has no effect and is shown as text.

## Built-in directive: `note`

`:::note{kind="..."}` renders an aside. The default theme knows the kinds `tip`, `warning` and `danger`; every other value, including none, renders as a plain note. The kind comes from content, so the theme maps it to a closed list before it becomes a CSS class; do the same in your own components.

## Your own directive

A directive has three parts. All of them were compiled against the current API (see [Verification](#verification)).

**1. A model and a slot.** The model is a record that derives from `ForgeModel`. Its public constructor has `string` parameters, which bind to attributes by name (case-insensitive; an attribute that is missing gives an empty string), and at most one `RenderFragment`, which receives the inner content. The slot is an abstract class that derives from `ForgeDirective<TModel>`:

```csharp
using Microsoft.AspNetCore.Components;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Bound from <c>:::alert{level="warning"}</c> and its inner content.</summary>
public sealed record AlertModel(string Level, RenderFragment Content) : ForgeModel;

/// <summary>The slot of the <c>alert</c> directive; a component that inherits it renders the directive.</summary>
public abstract class AlertDirective : ForgeDirective<AlertModel>;
```

**2. A component that inherits the slot:**

```razor
@inherits AlertDirective
@{
    // The level comes from untrusted content: map it to a closed list before it becomes a CSS class.
    var level = Model.Level is "info" or "warning" ? Model.Level : "info";
}
<div class="alert alert-@level" role="alert">@Model.Content</div>
```

**3. The registration.** Register the name with the slot, and the component for the slot:

```csharp
builder
    .Services.AddForgeCms()
    .AddFlatFileStore()
    .AddForgeCmsTheme<DefaultTheme>()
    .AddDirective<AlertDirective>("alert")
    .ReplaceTemplate<AlertDirective, AlertComponent>();
```

Every registered directive needs a component for its slot. The order of the calls does not matter: `ReplaceTemplate` may come before `AddDirective`, and a later `ReplaceTemplate` for the same slot replaces an earlier one.

If a directive has no component, the host does not start. The check runs when the host starts and covers every registered directive, not only the slots ForgeCMS defines itself. One message lists all affected directives with their slots (the example is the output of a host that registered `alert` and `stamp` without components):

```text
Microsoft.Extensions.Options.OptionsValidationException: No component is registered for the slot of the directives: 'alert' (slot AlertDirective), 'stamp' (slot StampDirective). A directive type passed to AddDirective must be a slot class deriving from ForgeDirective<TModel>, and a component inheriting it must be registered with ReplaceTemplate<TSlot, TComponent>().
```

The same happens when the type passed to `AddDirective` is a component and not a slot class. When slots of the theme are missing as well, the message has a second sentence for them (`No component is registered for the slots: ...`); both are reported together.

Rules for the registration:

- The name is validated at registration; an invalid name, a type that is not a `ForgeDirective<TModel>`, or a model constructor that is not supported throws an `ArgumentException` at startup. A model must have exactly one public constructor whose parameters are `string` or `RenderFragment` (at most one of the latter).
- The last registration of a name wins. You can register `note` again to replace the built-in directive's model and slot.

## Verification

The model, the slot, the component and the registration above are compiled in a scratch project against the current projects, and the page below was rendered by a running host. Unknown directives rendered as text, the container rendered its Markdown content and the leaf form rendered with an empty content.

```markdown
:::alert{level="warning"}
Careful *now*.
:::

::alert{level="info"}
```
