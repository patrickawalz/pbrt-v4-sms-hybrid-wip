# Leaf material

`Material "leaf"` (leafmaterial.cs): a translucent leaf from the layer stack of the wet material, with two interfaces and no opaque base: the waxy cuticle (dielectric 1.45, rough 0.12, the polarised glare), the mesophyll (a scattering layer with absorption from the pigments) and the lower epidermis (rougher). It reflects and transmits, polarised or not, in all four integrators.

Parameters: `chlorophyll` (40), `carotenoid` (8), `anthocyanin` (0), float textures (veins lighter); `thickness` 0.2, `sigmas` 10, `g` 0.3, `waxroughness`, `lowerroughness`, `eta`, `remaproughness`, `polarisedinside`, `maxdepth`, `nsamples`, `displacement`, `normalmap`.

Limits: the pigment spectra are models of the shape of the real ones (Gaussian bands of chlorophyll a and b, carotenoids, anthocyanin; nothing absorbs past 720 nm), not PROSPECT or measured data. Chlorophyll fluorescence is not in the leaf: the fluorescence transport needs a Lambertian vertex, which a layer stack hides; use `Material "fluorescent" "string fluorophore" "chlorophyll"` for it.

Tests: `Leaf.*`. Scenes: `scenes/leaf`.
