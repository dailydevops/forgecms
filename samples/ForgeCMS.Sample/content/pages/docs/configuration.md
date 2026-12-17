---
title: Configuration
order: 2
---
The content root is set with `ForgeCms__ContentRoot`.

```csharp
builder.Services.AddForgeCms().AddFlatFileStore(o => o.ContentRoot = "content");
```
