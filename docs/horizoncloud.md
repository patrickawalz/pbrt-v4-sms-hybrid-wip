# Horizon Zero Dawn clouds: `perlinworley` and `horizoncloud`

Source: Andrew Schneider and Nathan Vos, "The Real-Time Volumetric Cloudscapes of Horizon: Zero Dawn" (SIGGRAPH 2015, Advances in Real-Time Rendering); Schneider, "Real-Time Volumetric Cloudscapes", GPU Pro 7, ch. 4 (2016).
Code: `src/pbrt/texture_horizoncloud.cs`. Tests: `HorizonCloud.*`. Scenes: `scenes/horizoncloud`.

```
Texture "pw"    "float" "perlinworley"
Texture "cloud" "float" "horizoncloud" "float coverage" 0.2
MakeNamedMedium "sky" "string type" "texture" "string density" "cloud" "point3 p0" [...] "point3 p1" [...] "rgb sigma_s" [...]
```

The density is a texture, so the medium is rendered with Magi's unbiased trackers (all integrators, polarised or not). The paper's fixed-step ray march and temporal reprojection are renderer techniques and are not ported.

## Perlin-Worley
`saturate( Remap( perlin fBm, inverted Worley fBm, 1, 0, 1 ) )`: the Perlin noise remapped with the Worley fBm as its minimum (GPU Pro 7). Perlin is pbrt's Perlin noise, `"integer perlinoctaves"` 4; Worley is 1 - F1 of the Worley noise of Simplex.h at `"float worleyfrequencies"` [1 2 4] weighted 0.625, 0.25, 0.125. `"texture perlin"` and `"texture worley"` replace either with any float texture.

## Density
The steps of `SampleCloudDensity()` in the order of the chapter: `low_freq_fBm = g 0.625 + b 0.25 + a 0.125`; `base = Remap( r, -(1 - low_freq_fBm), 1, 0, 1 )`; times the density-height gradient of the cloud type; `Remap( base, coverage, 1, 0, 1 ) * coverage`; detail Worley fBm at the point moved by `curl.xy (1 - height fraction)`; `mix( hf, 1 - hf, saturate( height fraction 10 ) )`; `Remap( base, modifier 0.2, 1, 0, 1 )`.
Note that, as in the chapter, a higher coverage value raises the floor of the remap and gives *less* cloud; the factor `* coverage` also caps the density at the coverage.

Parameters: `density`, `frequency` (4), `basefrequency`, `detailfrequency` (4 x frequency), `worleyfrequencies`, `coverage` and `cloudtype` (any float texture: the weather map), `stratus` / `stratocumulus` / `cumulus` (a b c d of `smoothstep(a,b,h) - smoothstep(c,d,h)`), `heightaxis` (x y z radial, with `center`, `minheight`, `maxheight`: `radial` is a layer on a planet), `curldistortion` (0.1), `curlfrequency` (8), `texture curl` (potential of the curl noise).

## What is not from the paper's text
The primary text of the chapter was not available. The steps above are as quoted from it; the following are the defaults of public reproductions and are parameters: the three gradients (0 .07 .08 .15 / 0 .2 .42 .6 / 0 .08 .75 .98), the blend of the types by the cloud type, the frequencies of the noise channels (1 2 4 at 4 and 16), the Perlin octave count. The precipitation channel of the weather map and the 2D cirrus layers are not modelled.

## Derivatives and bounds
Closed form by the chain rule through every step (Perlin and Worley with their analytic gradients); the curl's Hessian is a central difference of the closed form gradient. `RegionBounds` bounds the density by the height gradient over the region's height range, so a texture medium has zero majorant outside the layer.
