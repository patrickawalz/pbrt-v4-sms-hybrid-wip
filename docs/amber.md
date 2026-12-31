# Amber and resin

Fluorophore preset `"amber"` (fossil resin: absorbs the near UV and violet, emits a broad blue-green with a peak near 515 nm, yield 0.3) in the fluorescent medium of `fluorescent_medium.cs`, plus the yellow-brown absorption and a faint turbidity (bubbles, dust) as ordinary `sigma_a` and `sigma_s`:

```
MakeNamedMedium "amber" "string type" "homogeneous" "string fluorophore" "amber" "float concentration" 6
    "spectrum sigma_a" [ 400 5 450 2.5 500 1.0 550 0.4 600 0.15 700 0.08 ] "spectrum sigma_s" [ 360 0.2 830 0.2 ]
```

Inclusions are ordinary objects inside the stone: an opaque fly (`MediumInterface "" "amber"`) and bubbles (dielectric spheres of index 0.65 inside the amber).

Tests `Amber.*`: green glow under the UV lamp is about 5 times the control (quantum yield 0), the stone is yellow-brown in white light, and the four integrators agree (polarised too).

Limits: the stone is bounded by an `interface` surface (no polished refraction or highlight), because the shadow rays of next event estimation cannot cross a specular boundary; the scattering and re-emission are isotropic and unpolarised (fluorescent medium); the renderer samples 360 to 830 nm, so UV below 360 nm is not carried.

Scenes: `scenes/amber` (amber_daylight, amber_uv, amber_uv_control). The UV lamp carries a small visible tail so the floor is not black; its power is normalised by luminance, so the tail sets the ratio between UV and visible light.
