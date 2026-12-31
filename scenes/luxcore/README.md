# LuxCore test scenes ported to pbrt-v4 (Magi)

Scenes from [LuxCoreTestScenes](https://github.com/LuxCoreRender/LuxCoreTestScenes) (Apache 2.0), converted by `lux2pbrt.py`.
Meshes and image maps are the original files; the `.pbrt` files are the conversion.

| Scene | Author (LuxCoreTestScenes) | Size |
|---|---|---|
| `hotel/` (LuxMark-Hotel) | Peter Sandbacka | 1024x576, as in LuxCore |
| `prism/` (Prism) | Lighting_freak | 1920x1080, as in LuxCore |

## Hotel variants (`hotel/`)

All use the independent sampler, 64 samples (or 64 mutations per pixel) and a path depth of 6, unless the name says otherwise.

| File | What it is |
|---|---|
| `hotel_faithful.pbrt` | LuxCore's materials as pbrt-v4 ones: `diffuse`, `coateddiffuse`, `conductor`, `thindielectric`. Velvet is `diffuse`. |
| `hotel.pbrt` | Upgraded materials: `multiscatterconductor` (metal2, mirror), `sggxsheen` (velvet), and `archglass` for the window panes. |
| `hotel_thinglass.pbrt` | As `hotel.pbrt`, but the panes are `thindielectric`, to compare with `archglass`. |
| `hotel_sobol.pbrt` | `hotel.pbrt` with the `sobol` sampler. |
| `hotel_mlt_bdpt.pbrt` | `hotel.pbrt` with `mlt` (default `bdpt` estimator). |
| `hotel_mlt_volpath.pbrt` | `mlt` with `"string pathestimator" "volpath"`. |
| `hotel_mlt_volpath_noise.pbrt` | As above with `"string importance" "noise"`. |

## Prism variants (`prism/`)

`prism_bdpt.pbrt` (`bdpt`, equiangular sampling of the air) and `prism_mlt.pbrt` (`mlt`, 400 mutations per pixel). The glass is SF10 with
`"float cauchy" [1.728 0.01342]`. The scene is in metres.

## `archglass`

`Material "archglass" "float eta" 1.5 "rgb kt" [1 1 1]` (in `src/pbrt/materials.cs`): the window glass of LuxCore. Camera paths see a
thin dielectric (no refraction); shadow rays pass it with the probability of the transmission `kt`, so sun and sky light the room behind
a window by direct lighting. A shadow ray takes `kt` without the reflection of the pane, as LuxCore does.

## State of the port

- The scenes were rendered here at 512x288 (64 to 128 samples); the full-size files only had a one-sample check that they load.
- Not calibrated against LuxCore: the sun and the sky (LuxCore's `sun` and `sky2` are the `hosek` light here), and the exposure. The
  reference image of LuxCore has a linear scale of 0.000777.
- Approximations: velvet (diffuse in the faithful variant), `glossy2` (`coateddiffuse`, with the index from `ks` when it is not given),
  and the roughness of LuxCore, which is passed as alpha (`remaproughness` false).
- No firefly clamp yet; the Hotel is noisy at 64 samples.

## `lux2pbrt.py`

```
python3 lux2pbrt.py <scene folder> <out.pbrt> <image.exr> <width> <height> <spp> [upgrade | upgrade-thin]
```

A prototype: reads `scene.scn`, writes pbrt-v4. Lights other than `sun` and `sky2`, textures other than `constfloat1/3`, `imagemap`,
`scale` and `fresnelapprox*`, and materials other than the ones in the table are reported as notes and approximated.

## Wallpaper (`wallpaper/`)

The LuxCoreRender wallpaper (Simon Wendsche, B.Y.O.B.; LuxCoreTestScenes, Apache 2.0): a dispersive glass prism, a logo cut out of a grid
plane, and an area light. Three variants at 1920x1080, 64 spp, depth 12: `wallpaper_bdpt.pbrt`, `wallpaper_mlt.pbrt` (bdpt estimator) and
`wallpaper_onesample.pbrt` (the `onesample` integrator). The film `iso` is 50000: LuxCore's auto-linear tone mapping has no pbrt
equivalent, and the value was set by matching the mean colour of the reference image (uncalibrated).

## Integrators of bdpt strategies

- `adjoint`: bdpt with the camera subpath ended at its first non-specular vertex (`maxeyevertices`, default 2: the camera, the specular
  vertices, one other), the light subpath to the full depth. The MIS weights are over the strategies in use.
- `onesample`: each sample is an eye sample (a camera subpath with a light sample at each vertex, `eyeprobability`, default 0.5) or a
  light sample (a light subpath connected to the camera); the weight of a strategy is f / sum(c p) over all the strategies, c being the
  probability of the technique of each.
- `mlt3`: `mlt` (bdpt estimator) with the strategies of `adjoint`: the camera subpath ends at its first non-specular vertex (`maxeyevertices`, default 2).

## Orange Juice (`orangejuice/`)

The LuxCoreRender Orange Juice scene (ibotpl; LuxCoreTestScenes, Apache 2.0), 1000x1250, 4000 spp, depth 17, `reference.png` is LuxCore's render.
Variants: `orangejuice_volpath`, `_bdpt`, `_volpath_sms`, `_volpath_bsms` (batch sms) and `_bdpt_sms`; all use the independent sampler.

- The PLY meshes are already in world space (LuxCore's `appliedtransformation` is not applied again).
- The area light uses the new `"float coneangle"` (emission cone, constant power) and `"bool cameravisible" false` (shape parameter: camera rays pass through it).
- LuxCore resolves glass/juice overlap with volume priorities at render time; here the glass and juice meshes are cut once (boolean) into
  `*_glassdry`, `*_glasswet` and `*_juice` and joined with MediumInterface transitions.
- `disney` materials become `openpbr` (Disney specular to `specular_ior`); LuxCore's `transparency.shadow` (a biased shortcut) is not ported.
- The field of view is converted: LuxCore applies it to the longer axis, pbrt to the shorter one. The environment map is converted to equal-area; its mapping was checked against the reference background.
- The film `iso` (18.64) comes from LuxCore's LuxLinear settings (fstop 4, exposure 5, sensitivity 50); it has not been calibrated against the reference.

## Cannelle et Fromage (`cannelleetfromage/`)

The LuxCoreRender Cannelle et Fromage scene (Charles Nandeya Ehouman, Sharlybg; LuxCoreTestScenes, Apache 2.0), 1080x1080, 1000 spp, depth 11;
`reference.png` is LuxCore's render. Variants (independent sampler): `cannelleetfromage_volpath`, `_bdpt`, `_volpath_sms`, `_volpath_bsms` (batch sms), `_bdpt_sms`.
`tools/` has the converter (`cef_port.py`, which reads `scene.scn`) and the mesh cut (`cef_cut.py`).

- Meshes of 73 objects are in world space already (`appliedtransformation`); the 8 instanced ones (`transformation`) keep it as a `Transform`.
- Lights: the mesh light `mesh-00000` (2 W, camera invisible) and the emissive panel `mesh-00076` (the image `emission_panel.exr` times a gain of 53.5), which is out of the frame.
- Glass: LuxCore resolves the overlap of glass and liquid with volume priorities at render time; here the carafe, the beaker, the graduated cylinder and the honey pot
  are cut once with the liquid into `*_glassdry`, `*_glasswet` and `*_juice` (`cef_cut.py`) and joined with MediumInterface transitions.
- Materials: `glossy2` and `glossytranslucent` are `openpbr` (the second thin walled, with the transmission share taken from the mean colours of kd and kt),
  `metal2` is `conductor` (the Fresnel colour as reflectance), `matte` is `diffuse`, `mattetranslucent` is `diffusetransmission`, `glass` / `roughglass` are `dielectric`,
  `mix` is `mix`. `transparency.front` is the `alpha` of the shape (stochastic, unbiased).
- The mix of the cheese and of the grinder takes its amount from the alpha of the vertices; pbrt has no such texture, so the triangles are split in sixteenths of the amount
  (`mesh-0007x_aNN.ply`).
- Not ported: the variance clamp (`path.clamping.variance`, biased) and the OIDN denoiser of LuxCore; the `transparency.shadow` of LuxCore is not used by this scene.
- The film `iso` is 120: the 0.8 of LuxCore's linear tone mapping would be 80, and it was raised to match the mean brightness of `reference.png` (the plain
  conversion came out 1.3 to 1.8 times darker). Treat it as calibrated by eye, not exact.

### Cheese variants (`cannelleetfromage_*_cheesea.pbrt`, `_cheeseb.pbrt`)

Same five integrators as above, with the cheese (`mesh-00077`, `mesh-00078`) changed. In the plain variants the cheese is a thin walled OpenPBR, so rays never enter its volume.
Both variants below make the cheese a closed solid whose volume is the scene's own scattering medium (`vol_139926908778504Volume`), and use multiscattering microfacets for the gloss.

- `_cheesea`: `openpbr` with `"string subsurface_mode" "volume"`. The gloss interface sits over the volume (the light refracts in, scatters
  and leaves elsewhere); the diffuse reflection is `kd`. The share of the light that goes into the volume is `kt (1 - kd)` from the mean colours (0.31 and 0.46).
- `_cheeseb`: `multiscatterdielectric` (the Smith microsurface of Heitz et al. 2016) over the volume alone, which gives all the colour. The two layers are then the same material.
- Both: an index above 2 (the first layer's specular colour of 0.456 is an index of 5.15) is set to 2, the index of the other layer. The mix by vertex alpha, the `alpha` of 0.2 and the other materials are as above.
- Multiscattering microfacets (Heitz et al. 2016) in both variants: every `openpbr` gloss (cheese, marble, cinnamon and the other glossy surfaces, `"string specular_lobe" "multiscatter"`) and every metal (`multiscatterconductor`, with the same reflectance and roughness as the `conductor`), all with `"integer scatterdepth" 22` (up to 22 reflections on the microsurface).
- The honey and the glass are unchanged. Unbiased: the volumes are followed with every scattering, and the multiscatter lobes sample the microsurface walk (no approximation).

### LuxCore materials (`cannelleetfromage_*_lux.pbrt`)

The same five integrators, with LuxCore's own `glossy2` and `glossytranslucent` as Magi materials, `luxglossy2` and `luxglossytranslucent` (`src/pbrt/luxglossy.cs`), parameter for
parameter (`kd`, `kt`, `ks`, `ks_bf`, `uroughness`, `vroughness` and their `_bf`, `ka`, `d`, `index`, `multibounce`, `doublesided`), with LuxCore's defaults. It is the SuperLuxCore code:
a Schlick coating (Schlick's distribution with its anisotropy, Fresnel `ks` or the index, the absorbing layer `ka`/`d`, the `multibounce` term) over a Lambertian `kd` that gets what the
coating lets through, (1 - S); the translucent material has half of its samples on a diffuse transmission, `kt (1 - kd)` times the Fresnel transmission of both faces and the
absorption, and the back face has its own parameters. Nothing of the thin walled OpenPBR mapping is used, so the cheese, the marble and the leaves are LuxCore's, and the volumes
of the cheese and of the marble are entered by the diffuse transmission as in LuxCore. The metals are multiscattering conductors (`scatterdepth` 22).

- Film `iso` 80, the 0.8 of LuxCore's linear tone mapping, with no calibration: the mean of a 2 spp test at 200 x 200 is 1.13 times that of `reference.png` (which is denoised and clamped).
- One change to LuxCore's sampling, none to its BSDF values: its Schlick lobe is sampled with an azimuth (`GetPhi`) that is not the one of its density when `uroughness` differs from
  `vroughness`, so its anisotropic coatings are biased under MIS. The density here is the one of the samples. The `distribution` `ggx` option of the SuperLuxCore fork is not ported
  (the scene does not use it); the material stops with an error if it is given.
- Scattering is depolarising, as the other BxDFs here without a Mueller matrix.

### Glass tint (all variants)

LuxCore's `glass` and `roughglass` have `kr` and `kt`, the colours that the light reflected and transmitted at each surface is multiplied by. The first conversion kept only the index, so the amber vase
(`glass__orange__dark`: `kt` a texture of amber and dark brown, `kr` 0.55) came out clear. The dielectric has `"spectrum reflectiontint"` and `"spectrum transmissiontint"` for them (applied to the scalar f of the BxDF, so
the Mueller matrices of the polarised integrators are not changed); the files of all the variants have them, and `imagemap-00031.png` is the image of the amber texture.

### Metals (metal2)

LuxCore's metal2 is anisotropic and its Fresnel is its own approximation. The port gives the conductors `uroughness` and `vroughness` (LuxCore's isotropic Schlick roughness u v is the square of a GGX alpha, so the alphas are u and v) and `"bool luxfresnel" true`: the (eta, k) of the colour are LuxCore's, eta = (1 + sqrt(r)) / (1 - sqrt(r)) and k = 2 sqrt(r / (1 - r)), which reflects more than r at normal incidence (copper 0.68 0.42 0.17 for 0.66 0.36 0.12). `luxfresnel` is a parameter of `conductor` and `multiscatterconductor` (default false, pbrt's own).

## Metal roughness (GGX metal2)

The metals follow SuperLuxCore's metal2 with `distribution "ggx"`: `luxggx` on `conductor` and `multiscatterconductor` sets
alpha = max(roughness squared, 1e-4) for u and v separately, the roughness being clamped to 1e-9..1 (`LuxFresnel.GgxAlpha`).
The lobe is Magi's own anisotropic GGX with visible normal sampling and height-correlated Smith G2, as in the fork. The Fresnel
stays `luxfresnel`. The plain variants are single scattering (metal2 without `multibounce`); the cheese and `_lux` variants use
`multiscatterconductor` (the fork's `multibounce`).

## Band textures with backwards offsets

LuxCore does not sort the stops of a band texture. The stripe mask of the copper (Cuivre) has offset0 0.22 and offset1 0, and
LuxCore evaluates that as a hard step: the first written value below 0.22, the last written value from 0.22 up. The generator
writes such a band as a two stop "none" band with that step, instead of the sorted ramp it wrote before, which had the stripes
reversed (black where LuxCore has copper). It is the only band in the scene with backwards offsets.

## Bump and normal maps on mix materials

A LuxCore mix material applies its own bump or normal map before it picks a child. The generator now gives each child that has no bump of its own the mix's bump (cheese normal map, cheese label bump, three glass mixes). Earlier scenes dropped these.

## Cheese: things that were tried and not applied

- The transparency of the cheese mix's two children (0.2) is not applied: it turns the cheese into a ghost, while the reference cheese is solid.
- Recalibrating the cheese volume absorption (to compensate for spectral versus RGB random-walk albedo) made no measurable difference, so the source values are kept.

## Transparency that enters the volume (`luxopacity`)

In LuxCore a ray that passes a `transparency` surface still crosses it as a surface, so it enters the interior volume of the object. The cheese has `transparency 0.2` on both children of its mix and an interior volume with a scattering coefficient of about 500, so 80 percent of the rays enter that volume. `"float alpha"` on a shape skips the surface and never enters the volume, which left the cheese looking like its surface colour only (too yellow-green). The material parameter `"float luxopacity" w` makes a ray go through the surface as a null interface, with probability 1 - w, for paths and for shadow rays alike (a hash of the point and the direction, as for `thincoat`). The cheese mix levels and the two cheese materials carry `"float luxopacity" 0.2`.
The marble plate (`transparency 0.5`, interior volume with sigma_s about 360 to 500 and no absorption) uses `"float luxopacity" 0.5` for the same reason; its shape no longer has `"float alpha"`.
