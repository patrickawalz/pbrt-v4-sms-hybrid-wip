# The "vcm" integrator: progressive volumetric vertex connection and merging

Source: `src/pbrt/cpu/vcm.cs` (the integrator, the hash grid, the merging), with the terms of the weights in `src/pbrt/cpu/integrators.cs`
(`BDPT.ComputeMisSums`, `BDPT.MISSum`). Tests: `src/pbrt/cpu/vcm_test.cs`. Scenes: `scenes/vcm`.

## What it is

"integralbdpt" (the connections of a bidirectional path tracer, weighed with the sums that the subpaths carry, over the production volumes, spectral,
polarised with `"bool polarised"`) with one more family of strategies: vertex merging.

A pass has two stages.

1. The light subpaths of the pass are traced, one for each pixel (or `"integer lightpaths"`). Of each vertex that a strategy can merge at (a point of
   a surface whose BSDF is not all specular, a point of a medium) the numbers that the merging reads are kept (`VcmPhoton`, about 230 bytes), in two
   hash grids.
2. The samples of the pixels: a camera subpath and a light subpath of its own with all the connections of "integralbdpt", and at each vertex of the
   camera subpath the merging with every kept vertex of the pass within the radius.

It is biased at any finite number of passes and consistent: the radius shrinks with the passes, and the bias of the merging with it. The connections
have no bias. `"bool merging" false` leaves the connections alone.

## Where the parts come from

| Part | Source |
|---|---|
| The strategies and their weights on surfaces (eta = pi r^2 n, the sums carried by the subpaths) | SmallUPBP / PolarisedUPBP `Renderers/VertexCM.hxx` |
| The merging of the points of media (the ball kernel, eta = 4/3 pi r^3 n, the radius with the power (alpha - 1) / 3) | SmallUPBP `Renderers/UPBP.hxx`, the estimator PP3D |
| One engine for surfaces and volumes, the light subpaths of a pass kept for the eye subpaths, the hash grid | SuperLuxCore `src/slg/engines/bidirvmcpu` |
| The Stokes vector of the light subpath, the Mueller matrix of the camera subpath | PolarisedUPBP's light system, as "integralbdpt" has it |

SuperLuxCore divides the estimate of a volume vertex by the disc pi r^2, as on a surface. That estimate goes to zero with the radius in a medium, so the
points of the media have UPBP's ball here. The photon beams of UPBP (PB2D, BB1D) are not implemented.

## Parameters

| Parameter | Default | Meaning |
|---|---|---|
| `"float radiuspixels"` | 4 | Radius of the first pass on surfaces, in widths of a pixel at the surfaces the camera sees (the median over the film) |
| `"float radius"` | | The same in scene units; takes precedence |
| `"float radiusfactor"` | | The same as a fraction of the radius of the sphere around the scene (SmallVCM and SuperLuxCore use 0.003) |
| `"float mediumradiuspixels"`, `"float mediumradius"`, `"float mediumradiusfactor"` | the surface radius | The radius of the first pass in media |
| `"float radiusalpha"` | 0.75 | The radius of pass i is r i^((alpha-1)/2) on surfaces and r i^((alpha-1)/3) in media; 1 keeps it (and the bias) |
| `"integer lightpaths"` | 0 | Light subpaths per pass whose vertices are kept; 0 is one for each pixel |
| `"integer wavelengthsets"` | 8 | Sets of wavelengths of a pass; a camera subpath merges with the kept vertices of its set |
| `"bool merging"` | true | false: connections alone |
| `"bool footprint"` | false | The footprint heuristic (below) |
| `"float footprintscale"` | 2 | Its scale S_r |
| `"bool polarised"`, `"integer maxdepth"`, `"integer minpathlength"`, `"bool russianroulette"`, `"bool regularize"`, the sensor options, `"string passorder"`, `"string pixelimportance"` | | As "integralbdpt" |

## Spectral rendering

Two subpaths can only be joined if they are of the same wavelengths. A pass has `"integer wavelengthsets"` sets of wavelengths, spread evenly over
the spectrum and moved along it from pass to pass. Each sample of a pixel takes one at random, each kept light subpath has one, and a camera subpath
merges with the kept vertices of its own set.

With one set (as the iterations of pbrt-v4's SPPM have) the merging has all the light subpaths of the pass, but a pass has one hero wavelength for the
whole image: a prism and its caustic are one colour in each pass, and the colour of the whole image wanders (the blue of a sky was 8% low at 8 passes).
More sets trade vertices to merge with for colours in a pass. A light subpath that lost its other wavelengths at a dispersive surface gives the hero
wavelength alone to the camera subpaths that merge with it. The time of the samples of a pass is shared for the same reason.

## The weights

The balance heuristic over the connections and the mergings of a path. A strategy that merges at a vertex has the density of the connection that ends
before the vertex times `BDPT.MergeTerm` of the vertex: its density as its subpath sampled it, times eta; in a medium also times the scattering
coefficient at the point and times what the medium lets through along the segment that arrived at the point (the optical depth by a march of
`MergeMarchSteps` steps), because the weights of "bdpt" leave the density of the distance of a point of a medium out. A vertex that its subpath reached
through a specular surface has pbrt's density 0, counted as 1 as in the ratios of the weights; this is what gives the mergings at caustics their weight.
The environment variable `MAGI_CHECK_ONLINE_MIS` compares every sum that the subpaths carried with the pass over the vertices.

## What it does not have

- "sms", "mnee", "specularnee", "omvnee", "nnee", "snee", "proxytracing", "bernstein": each is an error.
- Fluorescent and phosphorescent materials: an error.
- Surfaces of Gaussian processes: each sample has its own realisation, and merging joins the subpaths of different samples.
- With a shadow catcher in the scene the merging is off (the strategies of one light vertex or none).
- The volumes that gather light by themselves: no merging at their points, as no connection is made there.

## Checks made (96 x 96 pixels, 32 samples, mean of the image against "integralbdpt")

| Scene | Ratio | Share of the light carried by the merging |
|---|---|---|
| Cornell box, surfaces, default radius | 1.002 | |
| Cornell box, surfaces, radius factor 0.05 | 1.014 | 35% |
| Cornell box with fog, medium radius factor 0.03 | 0.995 to 0.999 | 5% |
| Cornell box with a glass sphere | 1.002 | |
| The same two with `"bool polarised"` | 1.000, 1.003 | |
| Water waves (160 x 160, 16 samples), against `"bool merging" false` | 1.008 | |

In a cloud (scenes/horizoncloud/10_control) the image falls with the radius of the media: 1.000 at factor 0.0006, 0.985 at 0.003, 0.867 at 0.012. That
is the bias of the kernel where the ball is not small against the cloud (the ball counts the empty space around it). The default radius was then 1.5 pixel
widths, with which the cloud is 0.992 of "volpath" at 8 samples.

Memory and time on the wallpaper scene at 960 x 540, 2 passes, 2 threads: 1.3 GB and 27 s ("integralbdpt" with "sms": 1.1 GB and 76 s). A first
version that kept the vertices themselves took 3.8 GB.

## Choosing the radius

On the wallpaper scene at 480 x 270 and 12 samples: at 1.5 pixel widths the caustic of the prism is still grain; at 4 it has its shape with some
grain; at 8 it is smooth, but wider than it should be, and the edges of the shadows on the wall are soft too (with a large radius the mergings take
weight from the connections everywhere, not at the caustics alone). The radius shrinks slowly: with alpha 0.75 it is 0.59 of the first at 64 passes.
The default is 4; a larger first radius resolves caustics sooner and stays blurred longer.

## The footprint heuristic (`"bool footprint"`)

Yazici, Grittmann and Slusallek, "Less can be more: a footprint-driven heuristic to skip wasted connections and merges in bidirectional rendering"
(EGSR 2025), with their `FootprintVCM.cs` as the reference. Along a camera subpath, from the first vertex on that was sampled with an area density
below 1000 / (S_r^2 d^2) (d the distance from the camera to its first hit), the connections of two or more light vertices and the mergings are
skipped. The first hit is always on; a specular vertex and a point of a medium never turn it off (the paper has surfaces only). Path tracing, next
event estimation and the connection to the camera are never skipped. The weights of the remaining strategies leave the skipped ones out (a pass over
the vertices, `BDPT.MISSum` for a connection and `BDPT.MergeVertices` for a merging), so the connections stay unbiased.

Not from the paper: its optional per-pixel adaptation by variance estimates (section 3.4), its correlation-aware weights, and its choice of light
tracing in place of merging at the first hit.

Measured, same samples (96 x 96, 32 samples; the mean against "integralbdpt" stays within 1%):

| Scene | Time without | Time with |
|---|---|---|
| Cornell box, surfaces | 14 s | 13 s |
| Cornell box with fog | 25 s | 20 s |
| Cornell box with a glass sphere | 14 s | 11 s |
| Wallpaper (240 x 135, 32 samples) | 18 s | 18 s |

On the wallpaper scene the relative mean squared error against a 288-sample "vcm" render went from 0.333 to 0.309 at the same time.

## VCM+: a radius per pixel by a hypothesis test (`"bool vcmplus"`)

Source: Lin, Hu, Jia and Li, "Hypothesis testing for progressive kernel estimation and VCM framework", IEEE TVCG 30(8), 2024
(arXiv 2504.04411; project page https://hineven.github.io/FVCM; code https://github.com/bacTlink/mitsuba-PPM, GPL-3).
`src/pbrt/cpu/vcmplus.cs` is the port of the parts of that code that are the method (the statistics, the F-test, the radius update, the
sector of a light vertex) and carries its licence notice.

What it does. Every pixel has its own radius. The disc around a camera vertex of the pixel is cut into 10 sectors; each light vertex
merged with adds its weighed contribution to its sector. If the contributions do not depend on the position in the disc (the case in
which the kernel estimate has no bias) the sectors have the same mean. An F-test (level 0.99, critical value 2.407) compares the
variance between the sectors with the variance within them. While it does not reject, the pixel keeps its radius and its statistics,
so smooth regions keep a large radius and low variance; when it rejects (a caustic edge, a shadow edge inside the disc), the radius
is multiplied by `vcmplusk` and the statistics start again. The radius never goes below a thousandth of the first radius on the plain
schedule `i^((alpha-1)/2)`.

| parameter | default | |
|---|---|---|
| `bool vcmplus` | false | the tested radius per pixel instead of the schedule of the pass |
| `float vcmplusk` | 0.7 | what a radius is multiplied by when the test rejects |
| `float initialbandwidthratio` | 0.003 | first radius = this times the radius of the box around what the camera sees; used when none of `radius`, `radiusfactor`, `radiuspixels` is given |

How it sits in `vcm`:

- The weights of every path of a pixel (connections and mergings) have the radius of that pixel. A connection to the camera lands in
  another pixel and is weighed with that pixel's radius (a pass over the vertices). A pixel's new radius takes effect at the next
  pass, so all the weights of a pass agree.
- The kept light vertices hold their merging terms without the radius; the pixel that merges multiplies its own in.
- Spectral: the wavelength sets are unchanged; the samples of a sector count the light subpaths of the set of each sample.
- Polarised: the tested quantity is the measured (intensity) contribution; the Stokes and Mueller transport is unchanged.
- Media (not in the paper or its code): a pixel has a second radius and second statistics for the points of the media, with the ball
  kernel; the sectors are those of the angle around the direction of the camera subpath, the floor follows `i^((alpha-1)/3)`.
- Footprint, light layers and the AOV paths work as before; `footprint` and `vcmplus` can be on together.
- As in the authors' code, with `vcmplus` a light vertex on a surface is merged only if its geometric normal is on the side of the
  shading normal of the camera vertex.

Bias: merging is consistent, not unbiased, with or without this. The test keeps the radius where it finds no evidence of bias, so the
radius of a smooth region does not shrink and its kernel bias, if any is below what the test can see, stays instead of vanishing with
the passes; the floor only guarantees that the radius can still shrink. Set `"bool merging" false` for the unbiased estimator.

Scenes: `scenes/vcm/cornell_water_waves_vcm_plus.pbrt`, `scenes/luxcore/wallpaper/wallpaper_vcm_plus.pbrt`.

Checks of `vcmplus`: unit test `Vcm.PlusTestRejectsASlope` (the F-test on even and on sloped contributions); `Vcm.AgreesWithIntegralBdpt`
has the variants `vcmplus` with `polarised` and `vcmplus` with `footprint`. `MAGI_VCM_RADII=1` prints, at the passes that are powers of
two, how many pixels have shrunk their radius and the distribution of the radii.
