# Package icons

How the NuGet package icons in this folder are made, so they can be regenerated or extended. NuGet takes PNG or JPEG
only (128×128 recommended), so the packages get PNGs; vector sources stay here.

## `icon_128x128.png` — every Ohirok package

- **Source:** `ohirok_icon.svg`, the `<g id="icon">` part of the README logo (`ohirok_project.svg`): the cucumber, its
  base line and the flower, with only the `<defs>` they use (`fl`, `vein`, `flower-clip`), in a square
  `viewBox="-80 0 560 560"`.
- **Palette:** the logo's own — greens `#8eea00` `#b4fe0f` `#97f500` `#8cea00` `#78e000` `#58d800` `#1cc000`, outline and
  details `#00590a`, flower `#fff300` with `#ffa500` shading and `#b24600` veins.
- **PNG:** rendered from the SVG at 128×128 with resvg (any SVG renderer with proper antialiasing works). Rendering from the
  vector replaced the earlier PNG, whose green edges were antialiased against a light matte and showed a grey halo on
  dark backgrounds.

## `plugin-chains_icon_128x128.png` — `Ohirok.Reqnroll.PluginChains.Sdk`

No vector source yet; derived from the earlier PNG (a plug with an "r", a ring of chain links), shapes unchanged
(issue #10: the lime-and-white version had 1.6:1 contrast on white, and its white parts vanished on light backgrounds).

- **Palette (from the logo):** plug and alternate links `#8eea00`, the other links `#d8f797`, the "r" and a ~2 px
  outline around the whole silhouette `#00590a`. No other detail added.
- **Method:** the plug, links and "r" separated from the earlier PNG by colour; their masks upscaled 4× with smoothing,
  the outline drawn at that size, the result scaled back to 128×128.
- **To do:** redraw it as SVG, like the cucumber, for clean edges at any size.

Both are checked on white, GitHub dark (`#0d1117`) and light grey.
