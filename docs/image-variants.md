# Image variants

For every image that is uploaded, ForgeCMS generates one derived asset per size, placement and format (WebP and AVIF) and stores it through `IAssetStore`. It needs an `IAssetProcessor` (`AddForgeAssetProcessing()`) and the placements of the theme or the site (`AddPlacement`); without a processor nothing is generated.

## Storage scheme

The variants of `dir/name.jpg` are stored in the folder `dir/_variants/name.jpg/` as `<placement>-<width>.<ext>`, for example `media/_variants/photo.jpg/hero-640.avif`. The folder is derived from the path of the original alone, so the link to the original is the naming rule. Deleting the original deletes the whole folder. `IVariantCatalog.ListAsync(path)` lists the variants of an original. Assets below a `_variants` folder are never processed themselves.

## When variants are generated

- After an upload or a replacement: a background worker generates them one image at a time; the upload does not wait. Imported and migrated images are handled the same way: they are announced like uploads. A failure is logged and never fails the upload. Generation is idempotent: existing variants are replaced, variants that are no longer planned are removed.
- After a crop is saved with `IVariantCropService.SaveCropAsync`. The crop (`crop.json` in the variant folder) is the area of the upright image the variants are cut from; a placement with another aspect ratio takes a centered section of it. Without a crop the section is centered in the whole image. `IAssetCropService` (in the Abstractions) stores one crop per placement: `SaveCropAsync(path, placementName, crop)` regenerates only the variants of that placement, `GetCropsAsync(path)` lists the crops by placement name. `crop.json` then holds a map such as `{"hero": {"X": 0, "Y": 0, "Width": 200, "Height": 100}}`; the older single crop is read as the crop of every placement and is written out for the other placements when one placement is saved. That happens once, for the placements that exist at that time: a placement added later has no crop and starts with the centered section. The editor starts with what the variants are cut from: a saved crop that does not have the aspect ratio of the placement (as a single older crop usually does not for all placements) is shown as the centered section of it, and no saved crop as the centered section of the image (where rounding needs it, one pixel larger in one direction, which generation cuts off again). Saving without changes therefore leaves the variants as they are. A section narrower than 16 pixels is shown but not accepted for saving. The admin offers the editor at `/assets/crop?path=media/photo.jpg` (linked from the assets list for actors who may replace assets): arrow keys move the crop, Shift with Right or Up arrow or `+` enlarges it, Shift with Left or Down arrow or `-` shrinks it (the aspect ratio of the placement is kept), Enter saves, Escape resets (the arrow keys do not scroll the page while the crop area has the focus); numeric fields offer the same without keys.
- At host start, when the placements differ from the ones of the last complete generation. The hash of the placement definitions (names, ratios, sizes) is recorded in the asset `media/_variants/placements.json` once all images were generated successfully; a failed run is repeated at the next start. Changes are therefore picked up by a restart.

After each of these runs the worker drops the cached and stored pages through `ISiteCacheInvalidator`, so a page rendered before the variants existed does not keep showing the original. The first clear is immediate; further ones within 60 seconds are merged into one at the end of that time.

Each size is a width. A size above the width of the section is delivered at the width of the section (images are never enlarged) under the declared name. Only one image is processed at a time, which keeps the AVIF encodes within `AssetProcessingOptions.MaxConcurrentAvifEncodes`. A host that stores assets only below `media/` (flat-file store) can only create variants of images below `media/`.

## Rendering a picture

The default theme declares the `post-card` and `post-hero` placements, so their variants are generated, but it renders no picture: themes compile against the Abstractions only, `PlacementPicture` is part of the core, and the post models carry no image. This is intended; a site that wants images renders them in its own templates.

Templates and plugins render an image for a placement with the component `PlacementPicture` (namespace `NetEvolve.ForgeCMS.Pictures`):

```razor
<PlacementPicture AssetPath="@(new AssetPath("media/photo.jpg"))" Placement="hero" Alt="A cat" />
```

Parameters: `AssetPath` (the original), `Placement` (name), `Alt` (required; an empty string marks a decorative image), `Sizes` (default `100vw`), `Eager` (default `false`: `loading="lazy"`; use `true` above the fold) and `Class` (optional CSS class of the `<img>`). `decoding="async"` is always set.

The component lists the existing variants through `IVariantCatalog` and never guesses files. It renders a `<picture>` with one `<source>` per format (AVIF first, then WebP) whose `srcset` carries the widths from the variant names. The `<img>` is the largest WebP variant (the original when only AVIF exists) with `width` and `height` of the largest variant and the aspect ratio of the placement. Because a size above the cropped section is delivered under its declared name, a width descriptor can be slightly larger than the real width of that file. Without a usable variant, or for an unknown placement (one warning is logged), the original is rendered as a plain `<img>` without `<picture>`. All attribute values are HTML-encoded and every path segment is URL-encoded. Assets are addressed as `/<asset path>`, for example `/media/photo.jpg`.
