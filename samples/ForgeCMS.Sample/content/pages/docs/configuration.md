---
title: Configuration
order: 2
description: How to configure the content root of the ForgeCMS sample site with the ForgeCms__ContentRoot setting.
---
The content root is set with `ForgeCms__ContentRoot`.

```csharp
builder.Services.AddForgeCms().AddFlatFileStore(o => o.ContentRoot = "content");
```
