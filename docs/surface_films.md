# Smudged glass, oil slicks, anodised metals and weathering

## Already in Magi (no new code)
- Anodised and tempered metals: `Material "oxidized"` (oxidized.cs), and any thin film on a conductor with `thinfilm` (`substrateeta`/`substratek`, `layerthickness`, `layereta`).
- Oil on water: `Material "thinfilm"` with `"float layereta" [1.47] "float layerthickness" [400] "texture layerthicknessscale" ... "float substrateeta" 1.333` (scenes/oilslick). Interference follows the thickness map; the film is not a geometric-optics layer.

## smudged (wetmaterial.cs)
`MakeNamedMaterial "x" "string type" "smudged" "string base" "glass" "texture coverage" "..."`: a film of grease over any base, in the layer stack of the wet material, with a scattering layer (haze). Parameters: `coverage` (float texture 0..1, chosen per point by a hash), `eta` 1.47, `roughness` 0.35, `thickness` 0.002, `sigma_s` 300 per unit thickness, `g` 0.3, `albedo`, `absorption`. A pane is best a `thindielectric` base. With coverage 0 it is the base exactly.

## weathered (weatheredmaterial.cs)
Dust, run-off streaks and grime over any base, as stacked scattering coats of index 1 (see the header of the file for all parameters). Each layer has `coverage`, `albedo` (colour of a thick coat; the single-scattering albedo follows from Hapke's relation), `thickness`, `sigmas`, `absorption`. `dustupfacing` makes dust settle on up-facing surfaces (`up`), `streakdown` puts streaks on down-facing ones; give streaks a texture stretched along the run. No coverage gives the base exactly.

Limits: the coats are flat layers on the base (no height, no change of shape), no interference in the smudge or weathering layers.

Tests: `Smudged.*`, `Weathered.*`. Scenes: `scenes/smudged`, `scenes/oilslick`, `scenes/weathered`.
