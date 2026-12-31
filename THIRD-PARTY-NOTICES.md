# Third-party notices

ForgeCMS is licensed under the MIT license (see `LICENSE`). This file lists third-party components that ship with ForgeCMS packages under their own license.

## libvips (NetEvolve.ForgeCMS.Assets.Processing.NetVips)

The package `NetEvolve.ForgeCMS.Assets.Processing.NetVips` depends on the NuGet packages `NetVips` (MIT) and `NetVips.Native` (the native binaries of libvips and its codecs).

- Component: libvips, https://www.libvips.org/, source: https://github.com/libvips/libvips
- License: GNU Lesser General Public License, version 3.0 or later (LGPL-3.0-or-later). Full text: https://www.gnu.org/licenses/lgpl-3.0.html
- Use: the libvips binaries are used unmodified and are linked dynamically, as shared libraries delivered by the `NetVips.Native` package. The ForgeCMS code is not a derivative work of libvips.
- Replacement: you can replace the shared libraries with your own build of libvips by changing the `NetVips.Native` package version or by placing your own build next to the application, as the LGPL requires. The source code of the packaged version is available from the repositories above and from https://github.com/kleisauke/net-vips.

The native package contains further libraries (for example libwebp, libheif, aom, libjpeg-turbo, libpng) under their own licenses; their notices are part of the `NetVips.Native` package.
