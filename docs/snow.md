# Snow and frost: the `snow` material

    Material "snow" "float grainradius" 0.1 "float asymmetry" 0.89 "float sparkle" 0.3 "float glintdensity" 2000000

Code: `src/pbrt/snow.cs`, tests `src/pbrt/snow_test.cs` (`Snow.*`), scenes `scenes/snow`.

Body: the asymptotic radiative transfer of Kokhanovsky and Zege (2004), a semi-infinite cover of ice grains: `R = R0 exp(-y K0(mu0) K0(mu) / R0)`, BRDF `R / pi`. The colour comes from 1 - omega = (2/3) B (4 pi k / lambda) r with the imaginary index of ice k of Warren and Brandt 2008 (390 to 850 nm) and B = 1.6: fine snow is white, coarse snow is greyer and darker in the red. A table (33 cosines) brings the albedo of conservative scattering to 1 at all angles, and the body stays reciprocal. Tests: albedo within 3% of exp(-y K0(mu0)), never above 1; sampling matches the integral.

Glitter: a share `sparkle` of the surface is ice facets (index 1.31), a rough dielectric with the glinty distribution (`glintdensity`, `glintroughness`, ... of docs/glinty.md; the defaults are 1e6 facets per uv unit and 0.02), reflection only. The body is dimmed by the facets' reflection in and out. Polarised: the facets carry Fresnel Mueller matrices, the body depolarises. volpath, integralvolpath, bdpt and integralbdpt agree within 1% (`Snow.IntegratorsAgree`).

| Parameter | Default | |
|---|---|---|
| `grainradius` (mm, texture) | 0.1 | optical grain radius |
| `asymmetry`, `backweight`, `backasymmetry` | 0.89, 0.05, -0.4 | phase function of a grain |
| `shapefactor` | 1.6 | B |
| `sparkle` | 0.3 | share of facets |
| `roughness` | 0.35 | of the facets |
| `eta` | 1.31 | |

Frost: `snow` with small grains and a high `sparkle`, covering a panel through a `mix` with a noise mask (`scenes/snow/frost.pbrt`). Ice with bubbles: a homogeneous medium (g 0.9) inside a dielectric boundary of 1.31 (`ice_bubbles.pbrt`, control `ice_clear.pbrt`).

Left out: sideways spreading of light in the snow (the BRDF is local; thin or translucent covers), covers too shallow to be semi-infinite (mix with the ground by a texture), the opposition surge.
