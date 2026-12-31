# Path guiding (Open PGL)

`"bool guiding" true` on `integralvolpath`, `integralbdpt` or `vcm` draws scattering directions with a learned field of the incident radiance.
The field is the C# port of Intel Open PGL 0.8.0 (`src/ext/openpgl`, Apache-2.0), with the port of nanoflann that it uses for its
nearest-neighbour search (`src/ext/nanoflann`, BSD). The integration follows Blender Cycles (`kernel/integrator/guiding.h`).

Papers: Ruppert, Herholz, Lensch, "Robust Fitting of Parallax-Aware Mixtures for Path Guiding" (SIGGRAPH 2020); Herholz et al.,
"Volume Path Guiding Based on Zero-Variance Random Walk Theory" (ACM TOG 2019); Vorba et al., "On-line Learning of Parametric Mixture
Models for Light Transport Simulation" (SIGGRAPH 2014).

## Parameters

| parameter | default | meaning |
| --- | --- | --- |
| `bool guiding` | false | on |
| `float guidingprobability` | 0.5 | share of surface samples drawn from the guide, in [0, 1) |
| `float guidingvolumeprobability` | 0.5 | the same for points of a medium |
| `integer guidingtrainingsamples` | 128 | passes that train the field; 0 trains through the whole render |
| `float guidingroughnessthreshold` | 0.05 | glossy lobes with alpha squared below this are not guided |
| `string guidingtype` | "mis" | "mis": one-sample mixture; "ris": Cycles' resampling at the surfaces |
| `bool guidingvsp` | false | volume scattering probability guiding |
| `float guidingvspmix` | 0.75 | share of the learned target in the mixture with the transmittance probability, in [0, 0.95] |
| `bool guidingvspvariance` | false | target for least variance (second moments) instead of the contribution shares |

`MAGI_GUIDING_STATISTICS=1` prints the statistics of the field at the end of the render.

## How it sits in the integrators

- `BSDF.Guided` (`bsdf.cs`): a guided BSDF samples the one-sample mixture of the guide and its BxDF for the transport of radiance, and
  `PDF()` is the density of that mixture. Next event estimation and the emission that a path finds are weighed with it without change.
  The polarised `Sample_f` returns the Mueller matrix of the pair of directions for a direction from the guide.
- `GuidedPhaseFunction` (`cpu/pathguiding.cs`): the same for a phase function in `integralvolpath`, with the product with the
  Henyey-Greenstein lobe for an `HGPhaseFunction`.
- `PathGuiding` (`cpu/pathguiding.cs`): the device, field and sample storage, the per-thread distributions, the path segments.
- The field is updated between passes (`PreparePass`) from the samples of the passes before.
- `integralvolpath`: surfaces with a cosine product for BSDFs that only reflect; the leaf of the field is drawn among the nearest
  leaves (Open PGL's stochastic lookup).
- `integralbdpt`: the camera subpaths are guided. The vertices of the light subpaths carry the guide of their point too, so that the
  density a camera subpath would have had there is exact in the weights of the strategies (`Vertex.PDF(..., unguided)`,
  `BDPTWalkHook`). For that the leaf of the field is the one that holds the point (no stochastic lookup), and media get no
  Henyey-Greenstein product.

- `vcm` (also with `vcmplus` and `footprint`): as `integralbdpt`. The light subpaths of a pass are traced after the field update of
  the pass, with the guides of their vertices, and keep the densities as numbers; the weight of a merging takes the guided density
  for the camera direction at the merged vertex and the unguided one for the light direction (`BDPT.MergeVertices`). The light of
  the mergings trains the field with the light of the connections.

## Resampling ("guidingtype" "ris")

Cycles' RIS mode (`surface_shader_bsdf_guided_sample_closure_ris`), in `BSDF.GuidedRis` / `BSDF.RisSample`: one candidate from the
BxDF and one from the guide; each has the weight target / (half the sum of the two densities), with the target
mean(f cos) x ((1 - p) / 2 pi + p x incident radiance pdf of the field); one is kept in proportion to its weight and its estimate is
f cos / target x (sum of the weights) / 2. That factor is the unbiased contribution weight of resampling with balance-heuristic
weights over the two sources. The kept direction has no closed-form density: next event estimation and found emission are weighed
with half the sum of the two densities (as Cycles does), a function of the direction alone, so the two weights sum to one.

Differences from Cycles: a candidate is dropped only where its target or the sum of the densities is zero (Cycles also drops it
where the BSDF density is under 1e-10 or the guide density is zero, a small truncation). Resampling is used at BxDFs whose samples
are in closed form (`BxDF.SamplesInClosedForm`: diffuse, diffuse transmission, rough dielectric, rough conductor); the others keep
the mixture. Media keep the mixture (as in Cycles).

In `integralbdpt` and `vcm` (not in Cycles, which is unidirectional): the throughput of the camera subpath takes the resampling
weight, and the weights of the strategies (connections, mergings, the reverse densities at the vertices of the light subpaths) take
half the sum of the two densities as the camera-direction density of a resampled vertex. The weights of the strategies of a path sum
to one for any function that every strategy takes alike, so this is unbiased; the weights are less than optimal where resampling
concentrates the directions more than that mixture would.

## Volume scattering probability guiding ("guidingvsp")

Xu, Herholz, Manzi, Papas, Gross, "Volume Scattering Probability Guiding" (SIGGRAPH Asia 2024). The probability that a ray scatters in
the medium before the next surface is learned per direction and used in place of the probability of the transmittance.

- Library side: the `OPENPGL_VSP_GUIDING` parts of Open PGL 0.8.0 are ported and on (one extra value per lobe of the mixture, four
  extra statistics per lobe, `updateVolumeScatterProbability`, `volumeScatterProbability(direction)` on both sampling distributions,
  `varianceBasedVSP`). As in the C++ with only that option on, the zero-value sample ranges stay empty.
- Renderer side (`volumescatterguiding.cs`), from the paper (it has no public renderer code): in a medium with a majorant, all the
  candidates of ratio tracking along the ray are kept, the volume candidates are scaled towards the target and the surface towards
  its complement, mixed with the delta tracking probabilities (`guidingvspmix`), and one candidate is drawn and weighed by the ratio
  of the two probabilities. In a medium that is the same everywhere the distance is drawn in closed form with the same probability.
- Unbiased for any target: the mixture keeps every candidate reachable and the weight is the exact ratio. The candidates use one
  majorant for all wavelengths, so the spectral densities of the path stay exact.
- Where: `integralvolpath`, and the camera subpaths of `integralbdpt` and `vcm`. Only rays that leave a guided vertex have a target;
  camera rays do not yet (the paper uses an image-space buffer for those). Not used in media that gather light by their own
  strategies, emissive media, or with fluorescence.
- Cost: the walk goes through the whole ray instead of stopping at the first collision.

Scenes: `scenes/guiding/room_smoke_control.pbrt`, `room_smoke_guided.pbrt`, `room_smoke_guided_vsp.pbrt`,
`room_bdpt_smoke_guided_vsp.pbrt`, `room_vcm_smoke_guided_vsp.pbrt`, `room_haze_guided_vsp.pbrt`, `room_bdpt_haze_guided_vsp.pbrt`.

## Unbiasedness

The estimator divides by the density that the direction was drawn with, the field is fixed within a pass, and the choice of the leaf
does not depend on the direction. Tests (`cpu/pathguiding_test.cs`) compare guided against unguided image means for the three integrators on
four boxes (diffuse, fog, glass sphere, coated diffuse + rough conductor + rough glass), plain, polarised and with probability 0.9.

Guiding learns the scalar intensity (the wavelength average); it does not learn colour or polarisation state. That changes the noise
only.

## What is not guided, and what is rejected

Not guided (the vertex samples as before): specular BSDFs and lobes under the roughness threshold, fluorescent surfaces and media,
subsurface materials, shadow catchers, sparse convolution ensembles, points of a volume that gathers light by its own strategies
(joint points, once-more scattering, mixed distance sampling), path-level spectral MIS vertices.

`guiding` is an error together with `sms`, `mnee`, `specularnee`, `omvnee`, `nnee`, `snee`, `opsr`, and in `integralbdpt` also
`proxytracing` and `regularize`; in `vcm` with `regularize` or `opsr`; in `integralvolpath` it needs the version `mis`.

## What the port leaves out

Default build configuration of Open PGL only. Not ported: the directional quadtree, the non-parallax VMM field, the C API, the
experimental radiance caches and image-space buffer, and three functions that are dead or do not compile in the C++
(`PerformSplitting`, `PerformSplittingIteration`, `SplitComponentIntoThree`). embree's parallel partition is a serial partition here.
Cycles' "roughness" sampling type is not implemented.

## Scenes

`scenes/guiding/`: `room_control`, `room_guided`, `room_guided_polarised`, `room_haze_control`, `room_haze_guided` (integralvolpath) and
`room_bdpt_control`, `room_bdpt_guided`, `room_bdpt_guided_polarised`, `room_bdpt_haze_control`, `room_bdpt_haze_guided`
(integralbdpt); all include `room_geometry.pbrt`. `scenes/guiding/cornell_water_waves_{volpath,bdpt}_{control,guided}.pbrt`,
`scenes/luxcore/wallpaper/wallpaper_{volpath,integralbdpt}_{control,guided}.pbrt`, and for `vcm` with VCM+, the footprint heuristic
and guiding together:
`scenes/guiding/room_guided_ris.pbrt`, `scenes/guiding/cornell_water_waves_volpath_guided_ris.pbrt`,
`scenes/luxcore/wallpaper/wallpaper_volpath_guided_ris.pbrt` (resampling; also `room_bdpt_guided_ris`, `cornell_water_waves_bdpt_guided_ris`,
`wallpaper_integralbdpt_guided_ris`, `wallpaper_vcm_plus_footprint_guided_ris`, `scenes/vcm/cornell_water_waves_vcm_plus_footprint_guided_ris`), and `scenes/luxcore/wallpaper/wallpaper_vcm_plus_footprint_guided.pbrt` and
`scenes/vcm/cornell_water_waves_vcm_plus_footprint_guided.pbrt`.

## Radiance caches, guided Russian roulette and the image-space guiding buffer

Ported from Open PGL (its `OPENPGL_RADIANCE_CACHES` and `OPENPGL_IMAGE_SPACE_GUIDING_BUFFER` parts): the per-lobe fluence, incoming
radiance, irradiance and in-scattered radiance of the mixture, the outgoing radiance histogram of each region (8 x 8 directions),
`openpgl.RussianRoulette` (`cpp/RussianRoulette.h`), and `ImageSpaceGuidingBuffer` with its `Denoiser` on the C# port of Open Image
Denoise (`src/oidn`). The buffer stores and loads with pbrt's `Image` in place of tinyexr, with the same layer names.

| Parameter | Default | Meaning |
| --- | --- | --- |
| `bool guidingrr` | false | The Russian roulette of Open PGL (`GuidedRussianRoulette`, the roulette of adjoint-driven Russian roulette and splitting, Vorba and Krivanek 2016, without the splitting) in place of the roulette by the weight of the path, wherever a vertex has a guiding distribution and the buffer has an estimate of the pixel. |
| `float guidingrrmin` | 0.05 | The least probability that a path survives. Must be above 0: this is what keeps the estimate unbiased. |
| `float guidingrrmax` | 1 | The greatest. |
| `bool guidingvspcamera` | true | With `guidingvsp`: the rays of the camera take their volume scattering probability from the buffer (the share of the light of the pixel that comes over a first point in a medium). |

The roulette at a vertex compares the weight of the path times the light that the field has leave the vertex towards where the path
came from with the denoised estimate of the pixel; a path that is expected to bring less than a third of the pixel (2 / (1 + s),
s = 5) survives with the ratio as its probability and is weighted by one over it. In `integralvolpath` it is applied where the
roulette of the integrator is (after the scattering); in `integralbdpt` and `vcm` to the camera subpath (light subpaths keep the
roulette by the weight: the field has no importance for them), and as with `russianroulette` the vertices keep their densities.

The buffer takes one sample per camera path (the light of the path as one number, the albedo and normal of its first point, and
whether that point is in a medium) and is denoised between the passes when the number of passes done is a power of two from 4 on,
so the paths of one pass all see the same buffer and the same field. `MAGI_GUIDING_BUFFER=file.exr` stores the buffer at the end of
the render; `MAGI_GUIDING_STATISTICS=1` also prints the number of roulette decisions and of paths ended.

Unbiasedness: the probabilities are a function of the field and the buffer as they were before the pass and are above zero, and a
path that survives is weighted by one over its probability. The cached radiance only ever decides a probability; it is never added
to the image.

Differences from the C++:

- `PathSegmentDataStorage.m_keep_scattered_contribution_of_zero_value_samples` (off in the port, set by Magi). The C++ counts the
  radiance that leaves a segment as zero for the outgoing radiance histogram whenever the radiance that arrives is zero, although
  the segment may have gathered direct light of its own. The histogram then reads several times too low and the roulette ends far
  too many paths (8 times the variance in the fog test). With the member set, a zero-value sample carries what its segment gathered.
- `ImageSpaceGuidingBuffer.update`: a pixel without a sample gives 0 for the share of volume samples, where the C++ divides 0 by 0.
- The buffer was not compared with the C++ buffer (that needs a C++ build of Open Image Denoise); the radiance caches were
  (`OpenPgl.RadianceCachesMatchTheCppLibrary`).

The renderer needs `oidn_lib` and the weights `src/oidn/weights/*.tza` beside the program for these two options.

Scenes: `scenes/guiding/room_guided_rr.pbrt`, `room_guided_polarised_rr.pbrt`, `room_haze_guided_vsp_rr.pbrt`,
`room_smoke_guided_vsp_rr.pbrt`, `room_smoke_guided_vsp_nocamera.pbrt`, `room_bdpt_guided_rr.pbrt`, `room_vcm_smoke_guided_vsp_rr.pbrt`.

## Efficiency-aware Russian roulette and splitting (EARS) and MARS

`src/pbrt/cpu/ears.cs`, in `integralvolpath` (independent of `guiding`; they work together).

| Parameter | Default | Meaning |
| --- | --- | --- |
| `string rrs` | `classic` | `ears`: efficiency-aware Russian roulette and splitting (Rath et al. 2022). `ear`: its roulette alone. `mars`: the samples of the lights and the scattering of a point have each a number of their own (Meyer et al. 2024). |
| `float splittingmin` | 0.05 | The least factor (the least probability to survive). In (0, 1]: above zero keeps a wrong cache from ending every path somewhere. |
| `float splittingmax` | 20 | The greatest factor (the most copies of a path at a point). |
| `integer outlierrejection` | 10 | The pixel samples with the largest errors that are left out of the average of the image, per iteration. |

The factor of a point is sqrt(T^2 M / c) sqrt(C / E): T the weight of the path over the denoised estimate of the pixel (plus 0.01),
M the second moment (to end paths) or the variance (to split them) of one sample of the light that the point reflects and c its
cost, from a cache over the scene (an octree, 4 x 4 bins of the direction of arrival per leaf, a leaf is refined at 20000 samples
and used from 40000); C and E the cost and the squared relative error of a pixel sample over the image. Costs are counted in rays.
An iteration ends when the number of passes done is a power of two from 4 on; the factors of an iteration are those learnt in the
one before, and the first three iterations (16 passes) render with the roulette of the integrator.

Splitting in a loop: a split leaves copies of the state of the path as it left the point before; each copy walks the same ray to the
same point and goes on with its own samples, weighted by one over the factor. The copies have to arrive at the same point, so a path
is split only at a surface that it reached through empty space; after a segment in a medium the factor is at most one. Media keep
the roulette of the integrator (or `guidingrr`) at their own points.

`mars`: two caches, one for the scattering (everything a copy that leaves the point gathers) and one for one sample of the lights
(with its MIS weight), each with its own factor by the same rule. The first copy takes all the samples of the lights of the point.
The MIS weights are the balance heuristic without the numbers of samples (the paper's budget-unaware weights; its budget-aware ones
did about 13% better in its tests and are not in). Where a path may not be split, the two share the factor of the scattering.

Unbiased: every decision is a function of the path up to the point and of caches and estimates of earlier iterations; a path that
survives a roulette or a copy of a split is weighted by one over the factor (the expected number of copies).

Differences from the papers and the authors' code (Mitsuba 0.6, GPL 3; this is written from the papers, with the constants and the
rule of the code):
- The moments are of the wavelength average of the light, not per colour channel.
- All passes weigh the same in the image; the authors weight the iterations by their inverse variance.
- The factor does not look at whether the scattering function has a smooth lobe (it is decided from the path alone, so that every
  copy takes the same decision).
- `integralbdpt` and `vcm` have neither: the methods are for a path tracer. The MARS paper splits the camera subpath of a
  bidirectional path tracer and gives the connections a number of samples; that needs split camera subpaths in the walk that the
  two integrators share, which is not written.
- With `guiding`, the samples of the field come from the first copy of a split path.

Scenes: `scenes/guiding/room_ears.pbrt`, `room_ear.pbrt`, `room_mars.pbrt`, `room_guided_ears.pbrt`,
`room_guided_polarised_mars.pbrt`, `room_haze_ears.pbrt` (controls: `room_control.pbrt`, `room_guided.pbrt`, `room_haze_control.pbrt`).
Test: `Ears.IntegralVolPathAgreesWithItsOwnRoulette`.

## Focal path guiding

`src/pbrt/cpu/focalguiding.cs` (Rath, Yazici and Slusallek, SIGGRAPH 2023), for light that passes through a small region of space:
a pinhole, the focus of a lens or mirror, a virtual image behind a glossy surface.

| Parameter | Default | Meaning |
| --- | --- | --- |
| `bool guidingfocal` | false | With `guiding`: the focal fields beside the field of Open PGL. |
| `float guidingfocalfraction` | 0.5 | The share of the guided samples that the focal fields take where Open PGL's field has a distribution for the point (elsewhere all). 1: the focal fields alone. |
| `float guidingfocalthreshold` | 0.001 | A leaf of the octrees that holds more than this share of the weight is split. Smaller: finer, costlier. |
| `integer guidingfocaldepth` | 14 | The greatest depth of the octrees. |
| `float guidingfocaldecay` | 0.5 | What a leaf keeps of what it gathered, from one iteration to the next. |

Two densities over space, constant on the leaves of an octree each: the converging one (focal points in front of a point) and the
diverging one (virtual images behind it). Every segment of a path that left a point other than by a specular bounce spreads the
light that the pixel got over it evenly along itself (to its end; along the whole ray, and behind the point for the diverging
field, where it ends on a surface smoother than 0.3). A direction is drawn by drawing a point from a density and going towards it
(away from it for the diverging field); its density is the integral of the density along the ray times t^2, which the same octree
traversal gives. An iteration ends when the number of passes done is a power of two; the leaves are split and merged then, with one
threshold for both fields, and the diverging field takes the share of the samples that its weight has.

The fields are a guiding distribution like Open PGL's (the mixture of the two), so they are in `integralvolpath`, `integralbdpt` and
`vcm`, at surfaces and in media, with `guidingtype` `mis` and `ris`, with `guidingrr`, plain and polarised, and train from the
same path segments. Unbiased for the same reason: the densities change only between passes and every leaf keeps a density above
zero; the scattering function keeps its share of the samples.

Written from the paper, with the constants, the traversal order and the sharing rule of the authors' code (Mitsuba 0.6, GPL 3).
Differences: the authors train in 15 iterations of equal time and render after them with fixed fields, weighting the later
iterations by inverse variance; here the fields keep learning and all passes weigh the same. The three numbers that draw a point
come from a generator of the thread, not from the sampler of the pixel.

Scenes (a camera obscura: all the light of a dark room comes through a hole of 6 cm): `scenes/guiding/pinhole_control.pbrt`,
`pinhole_guided.pbrt`, `pinhole_focal.pbrt`, `pinhole_focal_only.pbrt`, `pinhole_focal_polarised.pbrt`, `pinhole_bdpt_control.pbrt`,
`pinhole_bdpt_focal.pbrt`, `pinhole_vcm_focal.pbrt` (geometry: `pinhole_geometry.pbrt`).
Tests: `FocalGuiding.DensityMatchesSampling`, `FocalGuiding.IntegralVolPathAgreesWithoutGuiding`, `...IntegralBdpt...`, `...Vcm...`.

## Guiding the emission of light subpaths (online photon guiding with 3D Gaussians)

`src/pbrt/cpu/photonguiding.cs` ("Online Photon Guiding with 3D Gaussians for Caustics Rendering", arXiv 2403.03641), in `vcm` and
`integralbdpt` (independent of `guiding`; they work together).

| Parameter | Default | Meaning |
| --- | --- | --- |
| `bool lightguiding` | false | The direction that a light subpath leaves a light in is drawn from the light's mixture of 3D Gaussians: area lights, and the lights that emit from one point (point, spot, goniometric, projection). |
| `float lightguidingfraction` | 0.75 | The probability of the guided direction once the ramp is over (at most 0.95: the light's own emission keeps a share). |
| `integer lightguidingramp` | 128 | The passes over which the probability rises linearly from 0 (0: the full probability from the second pass). |

Each guided light has 32 isotropic Gaussians over the points that its subpaths should reach. A subpath leaves the point that the light
sampled towards a point drawn from the mixture; the density of the direction is the paper's directional transform (equations 13, 14),
and the density of the emission, in the path's weight and in the MIS weights of every strategy (`Vertex.PDFLight`), is the mixture of
that and the light's own. The fit, per pass: the first point of each light subpath, weighted by how often the subpath was of use (in
`vcm` the mergings of its vertices and the connections that brought light; in `integralbdpt` the connections) over the density it
was emitted with, gives a gradient of the Kullback-Leibler divergence, and Adam takes a step (rate 0.1 to 0.01). The first pass is
unguided and its points start the Gaussians (k-means). Constants as the paper: positions scaled so that the scene's diameter is 20,
deviations 0.65 times a sigmoid, softmax weights.

Unbiased: the mixtures and the probability change only between passes; the density used is the density the direction was drawn
with; the light's own emission keeps at least 5% of the subpaths, so every direction that the light emits in can be drawn.

Distant lights and the lights at infinity (environment maps, skies, the sun) emit parallel rays from a disc outside the scene; for these, as in the paper, the mixture is projected onto the plane across the direction: the direction stays the light's own, and with the guiding probability the ray is sent through a point drawn from the Gaussians (density: the sum of the projected Gaussians, mixed with the uniform density of the disc, also in `Vertex.PDFLight`). A distant light has its own mixture; all lights at infinity share one, because a camera subpath that leaves the scene ends on all of them at once. The direction of an environment map is not guided, only where its rays enter the scene. Tests: `LightGuiding.DistantAndInfiniteLightsVcm`, `LightGuiding.DistantAndInfiniteLightsIntegralBdpt`.

Not in: the paper's adaptive choice of the light (its tree of photon counts; the light sampler of the integrator chooses),
and its start of the Gaussians from the geometry of the casters.

Scenes: `scenes/guiding/pinhole_vcm_control.pbrt`, `pinhole_vcm_lightguided.pbrt`, `pinhole_vcm_lightguided_polarised.pbrt`,
`pinhole_bdpt_lightguided.pbrt`, `pinhole_bdpt_lightguided_focal.pbrt` (control: `pinhole_bdpt_control.pbrt`),
`scenes/vcm/cornell_water_waves_vcm_plus_footprint_guided_lightguided.pbrt`,
`scenes/luxcore/wallpaper/wallpaper_vcm_plus_footprint_guided_lightguided.pbrt`.
Tests: `LightGuiding.DirectionalTransformMatchesSampling`, `LightGuiding.VcmAgreesWithoutGuiding`, `LightGuiding.IntegralBdptAgreesWithoutGuiding`.

## Illumination-aware spatial subdivision

`src/ext/openpgl/spatial/kdtree/SignatureSTreeBuilder.cs`, `data/Signature.cs`, `data/SignatureTables.cs`: a port of the authors'
implementation of Zheng, Peters, Herholz, Manzi and Eisemann, "Illumination-Aware Spatial Subdivision for Path Guiding" (EGSR 2026;
github.com/JamesZFS/PBRT-v4-spatial-subdiv, a fork of Open PGL 0.7.1, Apache 2.0), on this port of Open PGL 0.8.0.

| Parameter | Default | Meaning |
| --- | --- | --- |
| `bool guidingadaptivetree` | false | The k-d tree of the guiding field is refined where the illumination varies, not where there are many samples. |
| `float guidingtreethreshold` | 0.05 | The relative difference of the mean radiance of a lookahead cell from that of its guiding cell that splits the cell. |
| `float guidingtreealpha` | 0.0001 | The probability of a split that the difference does not warrant (a false positive). |
| `integer guidingtreeangle` | 3 | The difference of the mean directions, in degrees, that splits the cell: 1, 2, 3 or 10 (a table each, for alpha 0.0001); 0: not tested. |
| `integer guidingtreelookahead` | 6 | The levels of lookahead cells below a guiding cell. |
| `integer guidingtreestart` | 0 | The first updates of the field, which subdivide by the number of samples as Open PGL does. |

Each guiding cell has lookahead cells: more levels of k-d cells that hold no guiding distribution, only a signature (the mean
radiance and the mean direction of their samples, with their variances). A candidate split is proposed once a cell has 1000 samples
(at the mean of the positions, across the dimension of the largest variance). When the signature of a lookahead cell with more than
1000 samples differs from that of its guiding cell, the guiding cell is split by its first candidate split, its two halves take the
lookahead cells below and their distributions start from the parent's. It applies to the surface and the volume field, in all three
integrators, and changes nothing but the cells: the estimate is unbiased as before.

Not ported: the signatures without subdivision for the authors' viewer (evaluateRegions), the reprojection of the sample directions
(off in the authors' scenes), the serialization of the lookahead cells, and the fork's other changes to Open PGL (its choices of
the stochastic lookup, a second version of the component splitter). Not compared with a build of the fork: the port was checked by
the means of the renders and by the number of cells (in the fog test scene 58 surface and 186 volume cells after 384 passes, where
the subdivision by the number of samples has 8 and 16).

Scenes: `scenes/guiding/room_guided_tree.pbrt`, `room_guided_polarised_tree.pbrt`, `room_haze_guided_vsp_tree.pbrt`,
`room_bdpt_guided_tree.pbrt`, `scenes/vcm/cornell_water_waves_vcm_plus_footprint_guided_tree.pbrt`,
`scenes/luxcore/wallpaper/wallpaper_vcm_plus_footprint_guided_tree.pbrt`. Test: `PathGuiding.AdaptiveTreeAgreesWithoutGuiding`.

## Guided lens sampling

`src/pbrt/cpu/lensguiding.cs` (Huang, Zheng, Xu, Kitamura and Wang, "Guided Lens Sampling for Efficient Monte Carlo
Circle-of-Confusion Rendering", SIGGRAPH 2025). A parameter of the perspective camera, so it applies to every integrator that
renders by pixel samples (`integralvolpath`, `integralbdpt`, `vcm` and the others), plain and polarised.

| Camera parameter | Default | Meaning |
| --- | --- | --- |
| `bool lensguiding` | false | The lens point of a camera ray is drawn towards the out-of-focus highlights of the scene. Needs `lensradius` above 0. |
| `float lensguidingfraction` | 0.8 | The probability of the guided lens point (at most 0.95: the uniform lens point keeps a share). |
| `float lensguidingcoc` | 8 | The diameter of the circle of confusion, in pixels, from which a pixel counts as out of focus. |
| `float lensguidingbrightness` | 4 | How many times the mean of the image a pixel has to be to count as a highlight. |
| `integer lensguidingpasses` | 64 | The passes that fit the Gaussians (at 1, 2, 4, ... passes); they are fixed after, and the extra ray of the fit stops. |
| `integer lensguidingmax` | 64 | The most Gaussians kept (the brightest patches). |
| `bool lensguidingoptimise` | true | The probability of the guided lens point is fitted per pixel (the paper's section 5.1), starting from `lensguidingfraction`: it falls where the highlight is hidden from the pixel, which is where a fixed probability shows the disc as noise on the surface in front. |
| `bool lensguidinghistogram` | true | Lens histograms (not in the paper): each block of 8×8 pixels learns an 8×8 histogram over the lens of the second moment of the light of its rays, and lens points that are not drawn from the Gaussians are drawn from it. Works without any highlight (edges in focus in front of bright backgrounds, a partly hidden lens). Rebuilt when the passes done are a power of two from 16 on; unbiased because the histogram is fixed during a pass and the uniform lens point keeps a share |
| `float lensguidinghistogramfraction` | 0.5 | Probability of the histogram against the uniform lens point, at most 0.9 |

The highlights are isotropic 3D Gaussians in camera space. Every ray of a film point passes through its point of focus, so a point
drawn from a Gaussian and the point of focus give a line and a lens point (the paper's bipolar-cone projection); the density of the
lens point is the directional transform of the Gaussians at the point of focus, for both directions of the line, times the cosine
over the squared distance. A line that misses the lens is a sample of zero. The ray is weighted by the uniform density over the
mixture of the guided and the uniform one. The Gaussians are fitted from a buffer over the pixels (the first hit of each camera
ray, at the pixel a pinhole would show it in, with the light of the ray): bright pixels with a large circle of confusion (equation
23) are joined into connected patches, one Gaussian per patch (centre of the box of its points, deviation half the radius of the
sphere around it).

Unbiased: the lens point has the density that the weight divides by, the Gaussians change only between passes, and the uniform
lens point keeps at least 5% of the rays. In the bidirectional integrators the strategies that reach the camera from a light vertex
sample the lens uniformly as before; the MIS weights use the camera's own densities.

Not in: the paper's second refinement (its section 5.2), the polynomial offsets of the Gaussians (for view-dependent highlights
such as glossy reflections). The Stokes and light-path layers of the film take the weight of the lens point as the image does. A camera that
moves during the exposure is not handled: the Gaussians are in the camera space of the rays that recorded them.

Scenes: `scenes/lensguiding/bokeh_control.pbrt`, `bokeh_lensguided.pbrt`, `bokeh_lensguided_polarised.pbrt`,
`bokeh_bdpt_control.pbrt`, `bokeh_bdpt_lensguided.pbrt`, `bokeh_vcm_control.pbrt`, `bokeh_vcm_lensguided.pbrt` (geometry:
`bokeh_geometry.pbrt`).
