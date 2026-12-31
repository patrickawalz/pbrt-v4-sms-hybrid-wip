# Natural water (ocean, lake, river)

`MakeNamedMedium "sea" "string type" "homogeneous" "string phase" "ocean" "float chlorophyll" 0.5 "float cdom" 0.02 "float detritus" 0.01 "float sediment" 0`

Source: `src/pbrt/ocean_medium.cs`, `CreateOcean` in `mie_medium.cs`. Coefficients are per metre; `"float scale"` is the number of metres per scene unit.

| parameter | meaning |
|---|---|
| `chlorophyll` | phytoplankton chlorophyll, mg/m^3 (0.03 clear open ocean, 0.5 default, 5+ bloom) |
| `cdom` | dissolved organic matter absorption at 440 nm, 1/m (brown rivers 1+) |
| `detritus` | non-living organic particles, absorption at 440 nm, 1/m |
| `sediment` | mineral particles, g/m^3 |
| `relativeindex`, `junge` | particle index over water (1.06) and Junge slope (4) |

## Model
* Absorption = pure water (4 pi k / lambda from the imaginary index in `water_data.cs`) + phytoplankton (Bricaud-style 0.04 C^0.65 times a band shape with the 440 and 675 nm bands) + CDOM `exp(-0.014 (l-440))` + detritus `exp(-0.011 (l-440))` + mineral `0.04 S exp(-0.011 (l-440))`.
* Scattering = water (Morel 1974, 0.00288 (l/500)^-4.32, Rayleigh phase with depolarisation 0.09) + particles (b_p(550) = 0.3 C^0.62 + 0.5 S, spectral shape and **polarised phase matrix** from the Mie solution of a non-absorbing Junge hydrosol).
* Works in volpath, integralvolpath, bdpt, integralbdpt, polarised too (tests `Ocean.*`).

## Limits (stated in the source)
* No Raman scattering and no chlorophyll/CDOM fluorescence: the fluorescence transport carries an isotropic, unpolarised phase function and cannot hold the polarised phase matrices of water.
* The pure-water absorption comes from the imaginary index table (10 nm steps); at 440 nm it is about 0.027 /m, higher than the best laboratory values (about 0.007), so the clear ocean is a little less blue than measurement.
* The phytoplankton absorption shape is a band model, not a measured table.
* No surface (waves, refraction) in the scenes: the tank scenes use an `interface` boundary because a specular boundary blocks next event estimation.

Scenes: `scenes/ocean` (control_air, clear, coastal, bloom, river, muddy).
