# NetEvolve.ForgeCMS.Assets.Processing.NetVips

Image processing (crop, resize, convert to JPEG, PNG, WebP and AVIF) for ForgeCMS, implementing `IAssetProcessor` on libvips through NetVips.

```csharp
builder.AddForgeAssetProcessing(o =>
{
    o.Limits = new AssetProcessingLimits { MaxInputBytes = 10 * 1024 * 1024, MaxWidth = 6000, MaxHeight = 6000 };
    o.AvifEffort = 4;   // 0 (fast) to 9 (slow)
    o.Threads = 2;      // process-wide libvips setting
});
```

- The input size is checked before the stream is read completely, the dimensions from the header before any pixel is decoded. Expected rejections are failed results (`ImageProcessingResult.Failure`), not exceptions.
- The type is detected from the content (JPEG, PNG, WebP, AVIF); everything else, including SVG, is refused.
- Metadata is removed from the output; the EXIF orientation is applied. Nothing is enlarged. Animations are reduced to the first frame.
- AVIF encoding is slow and needs a lot of memory: call it from a background job. At most `MaxConcurrentAvifEncodes` (default 1) run at the same time.

libvips is licensed under the LGPL-3.0-or-later and used unmodified as a shared library; see [THIRD-PARTY-NOTICES.md](../../THIRD-PARTY-NOTICES.md).
