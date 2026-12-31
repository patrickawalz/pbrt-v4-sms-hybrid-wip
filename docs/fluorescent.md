# Fluorescent materials (branch pbr-fluorescent)

Fluorescence in the way of Jarabo and Arellano, "Bidirectional Rendering of Vector Light Transport" (Computer Graphics Forum 2017): light is a vector over bins of wavelength and a scattering is a matrix on it. The diagonal is the elastic reflection, the off-diagonal entries are the re-radiation at a longer wavelength (the Stokes shift).

## Method

- **Three wavelengths.** A scene with a `fluorescent` material runs with three live wavelengths per path (`pbrt.SpectralLanes = 3`, the fourth lane is dead: pdf 0, masked in every reduction). Other scenes keep their four.
- **Hero sampling kept.** The wavelengths of a path are `u`, `u + 1/3`, `u + 2/3` in the CDF of the visible density, so one lies in each of three bins that each hold a third of that density (edges about 487 nm and 589 nm).
- **The matrix.** At a point with reflectance `R`, for the lanes `i, j`: `K[i][j] = R(λi) δij + e(λi) A(bin(j))`. `e` is the emission shape (integral 1 per nm), `A(bin) = η / λe ∫bin a(l) l dl` with `a` the absorption (clamped to [0, 1], times the concentration), `η` the quantum yield and `λe` the mean emission wavelength. The energy that a bin absorbs comes out as `η` times the energy in photons. The surface is Lambertian and depolarising.
- **Camera paths** carry the matrix as a chain: at a fluorescent vertex `F := F diag(beta) K` and the throughput restarts at 1, so every site that multiplies `beta` is unchanged. Light is gathered as `F (beta · radiance)`. Next event estimation and the once-more estimates at a fluorescent vertex are multiplied by its `K` before the gather.
- **Light paths** (bdpt) are vectors: `beta := K beta` at a fluorescent vertex.
- **Connections** (bdpt, integralbdpt) are Eq. 17 of the paper: the camera side's matrices are applied to what the strategy computes with the camera vertex's throughput taken as 1 and the light vertex's vector after its matrix. The MIS weights are pdf ratios on the wavelength of lane 0 and are unchanged.
- **Polarisation** is supported: a fluorescent vertex depolarises, the polarisation state of the camera path before the first fluorescent vertex is kept for the light that leaves it, the state after the last one is carried on.

## Integrators

`volpath`, `integralvolpath`, `bdpt`, `integralbdpt`, each also with `"bool polarised" true`. Other integrators, and these with `nnee`, `snee`, `omvnee`, `sms`, `specularnee`, `proxytracing` or with the spectral line or emitter wavelength sampling, stop with an error: their paths do not carry the matrices. The `lightsegments "path"` mode is switched off in a fluorescent scene.

## Bias

The only bias is the discretisation of the paper: the radiance at the wavelength of a lane stands for the radiance of its bin when the absorption is integrated. Chains of fluorescent events carry the same discretisation at each step. The elastic part is exact, and with no absorption (`"float concentration" 0`) the material is a diffuse one (test `NoAbsorptionIsDiffuse`). Everything else is unbiased: the four integrators agree to within noise (test `IntegratorsAgree`, polarised and not).

## Material `fluorescent`

| parameter | meaning |
| --- | --- |
| `reflectance` | the elastic reflectance (texture), default 0.5 |
| `fluorophore` | `chlorophyll`, `fluorescein`, `rhodamine6g`, `rhodamineb`, `brightener`, `daylightorange`, `highlighteryellow`, `highlightergreen`, `highlighterorange`, `highlighterpink`, `hivisyellow`, or `none` |
| `absorption`, `emission` | spectra that replace the preset's (or define a dye with no preset) |
| `quantumyield` | photons out over photons in, at most 1 |
| `concentration` | scale of the absorption (clamped to 1 per wavelength) |
| `displacement` | as for the other materials |

The presets are model spectra (sums of Gaussians with typical yields), not measurements: use `absorption` and `emission` for measured data.

## Materials that hold others

`mix` and `twosided` choose one of their materials at a hit, so a fluorescent material inside them is the one that scatters, with its own matrix (a 50/50 `mix` of a fluorescent and a diffuse material renders as the mean of the two, to 0.1%; the `twosided` front gives the fluorescent render exactly). The layers of the film (AOVs, light path expressions) take the path's matrix: a `lpe:all=C.*L` layer equals the image in `volpath`, `integralvolpath` and `bdpt`.

Scenes: `scenes/fluorescent` (a control and the five dyes with `integralvolpath`, fluorescein with polarised `integralbdpt`, and an everyday desk: paper with an optical brightener, four highlighters, a hi-vis ball and a safety orange cone, with a control and a polarised `integralbdpt` version). Tests: suite `Fluorescent`.
