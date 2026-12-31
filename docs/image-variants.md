# Image variants

For every image that is uploaded, ForgeCMS generates one derived asset per size, placement and format (WebP and AVIF) and stores it through `IAssetStore`. It needs an `IAssetProcessor` (`AddForgeAssetProcessing()`) and the placements of the theme or the site (`AddPlacement`); without a processor nothing is generated.

## Storage scheme

The variants of `dir/name.jpg` are stored in the folder `dir/_variants/name.jpg/` as `<placement>-<width>.<ext>`, for example `media/_variants/photo.jpg/hero-640.avif`. The folder is derived from the path of the original alone, so the link to the original is the naming rule. Deleting the original deletes the whole folder. `IVariantCatalog.ListAsync(path)` lists the variants of an original. Assets below a `_variants` folder are never processed themselves.

## When variants are generated

- After an upload or a replacement: a background worker generates them one image at a time; the upload does not wait. A failure is logged and never fails the upload. Generation is idempotent: existing variants are replaced, variants that are no longer planned are removed.
- After a crop is saved with `IVariantCropService.SaveCropAsync`. The crop (`crop.json` in the variant folder) is the area of the upright image the variants are cut from; a placement with another aspect ratio takes a centered section of it. Without a crop the section is centered in the whole image. There is no crop editor yet; the service is the entry point for it.
- At host start, when the placements differ from the ones of the last complete generation. The hash of the placement definitions (names, ratios, sizes) is recorded in the asset `media/_variants/placements.json` once all images were generated successfully; a failed run is repeated at the next start. Changes are therefore picked up by a restart.

Each size is a width. A size above the width of the section is delivered at the width of the section (images are never enlarged) under the declared name. Only one image is processed at a time, which keeps the AVIF encodes within `AssetProcessingOptions.MaxConcurrentAvifEncodes`. A host that stores assets only below `media/` (flat-file store) can only create variants of images below `media/`.
