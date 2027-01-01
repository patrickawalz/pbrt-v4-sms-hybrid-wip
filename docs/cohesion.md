# Making the port one project

The goal: the whole tree reads like pbrt-v4 (main) as its authors would have written it in C#, the third-party ports read like their
own originals, and features share one set of utilities. This file records the rules, the stages and where each stage stands.

## Where this is going

Once the code reads as one project, a solid foundation framework is identified and everything else moves out of it into
extensions, loaded through a plugin system still to be designed (from the earlier plugin system discussions). That is why every
extension is in a file of its own and why what extensions share is named and kept apart: a file that stands alone, depending only on
the foundation and on named shared files, can be moved to a library of its own without being taken apart first. When a change here
has a choice, the one that leaves fewer ties between an extension and anything but the foundation is the one to take.

## Rules

* `Float` everywhere pbrt-v4 uses `Float`. Code that pbrt-v4 had and that was moved to `double` here (the triangle mesh among others)
  goes back to what pbrt-v4 has. Code that pbrt-v4 never had (SDF, displacement, guiding and so on) is examined feature by feature and
  moved to `Float` unless the method fails at 32 bits; every `double` that stays is listed below with its reason, as pbrt-v4's own are
  (`DifferenceOfProducts`, the error-free transformations, the spectral tables).
* `std::` functions are called through `std.cs` (`std.sqrt`, `std.max`), `pstd::` through `util/pstd.cs`. No `System.Math` in ported code.
* One vector family, in `util/vecmath.cs`: `Vector3f`, `Point3f`, `Normal3f` and their 2D and integer forms are the types of the
  renderer and stay as they are. Beside them are the generic `Vector3<T>` (and `Vector2<T>`, `Point2<T>`, `Point3<T>` as they are
  needed) for floating-point `T`, used only where a precision other than that of `Float` is asked for by name, such as
  `Vector3<double>` in a build where `Float` is `float`. Its functions are pbrt's free functions (`Dot`, `Cross`, `Length`,
  `LengthSquared`), not members.
* Nothing is seeded from the clock or ordered by which thread ends first: the same scene gives the same numbers in every run.
* One of each utility: quadratic and cubic solvers, bisection and Newton's method, random numbers (`RNG`), in `util/`.
* Subfolders by area for what pbrt-v4 does not have (`shapes/`, `materials/`, `media/`, `lights/`, `integrators/`, `textures/`,
  `sdf/` and so on), tests beside their sources; pbrt-v4's own files stay where pbrt-v4 has them.
* Every extension (a shape, a material, a medium, a light, a texture, an integrator or anything else pbrt-v4 does not have) is in a
  file of its own, named after it, with its test file beside it. What several extensions share goes in a file named after what is
  shared (`patchfit.cs`, `util/root.cs`), not into one of them.
* A type that is extended in several files has its interface in `base/`, as pbrt-v4's base types do: the abstract members and
  the virtual ones there, what the extensions share and `Create` in the file of the plural name (`filters.cs`,
  `microfacetdistributions.cs`), and each extension in a file of its own. Beside pbrt-v4's own base types:
  `base/microfacetdistribution.cs` (with `beckmanndistribution.cs`, `studenttdistribution.cs`, `charliedistribution.cs`;
  `TrowbridgeReitzDistribution` stays in `util/scattering.cs`, where pbrt-v4 has it) and `base/spectrum.cs` (pbrt-v4 has the
  `Spectrum` interface in `util/spectrum.h`; its own spectra stay in `util/spectrum.cs`).
* Each stage keeps the build and the tests passing and is committed to `master` on its own.

## What the survey found (31 December 2026)

| | |
| --- | --- |
| `src/pbrt` | 776 files, 663,371 lines; 578 files in its root (pbrt-v4: about 40), 214 of them tests |
| `double` against `Float` | 34,545 uses against 25,864; 537 of 776 files use `double` |
| 3D vector structs beside `Vector3f` | `SdfVector` (101 files, 6,371 uses), `UgpVector`, `BoundVector`, `LineVector`, `RetroVector`, `DualVector`, `Vec3d`, `Point3d`, `Vector` |
| Math calls | 16,632 `System.Math`, 1,509 `System.MathF`, 2,705 through `std` |
| Root solvers | 6 `Quadratic`, 3 `SolveQuadratic`, 2 `SolveCubic`, 2 `NewtonBisection`, and `QuadraticRoots`, `CubicRoots`, `FindRoot`, `Bisect`, `Cubic` |
| Random numbers | 249 `System.Random` against 766 `RNG` |
| One-line method bodies | 1,620 |
| Other projects | `ext` (146,661 lines), `osl` (84,017), `materialx` (34,719), `oidn` (10,982), `controls`, `magiview`, `magiview2`, `magiview3` |

## Stages

1. **Shared math foundations**
   * a. Math calls through `std.cs` in `src/pbrt`: **done** (16,161 call sites, 567 files).
   * a2. A correction to 1a (31 December 2026): `Math.Sqrt(x)` of a `float` computed in `double`, and `std.sqrt(x)` of a
     `float` is the `float` function, as `std::sqrt` is. Where the result went on into `double` arithmetic the digits past the
     seventh were lost, and `HazyGloss.MappingAgainstTheShaders` failed by it (4.7e-4 against a bound of 1e-4). The 71 places
     where the `float` overload of a transcendental function or of `sqrt` or `pow` fed a `double` were found by the compiler
     (the overloads were given, for one build, a return type whose conversion to `double` is an error) and the argument is
     cast to `double` there, which is what the code did before 1a.
   * b. What 1a left: `Math.PI` (1,437) and `MathF.PI` (77) to `Pi` together with the pass on `Float`; `Math.Round` (123) and
     `Math.Sign` (55) case by case (`std::round` rounds halves away from zero, `Math.Round` to even); the same pass over `ext`, `osl`,
     `materialx`, `oidn`.
   * c. One vector family: **done for the 3D double vectors**. `SdfVector` (101 files), `UgpVector`, `BoundVector`, `Vec3d`
     (micrograin), `LineVector`, `RetroVector` and `Point3d` are `Vector3<double>`; `ManifoldVec2` (two `Float`) is `Vector2f`.
     Their members are pbrt's free functions now: `Dot`, `Cross`, `Length`, `LengthSquared`, `Normalize`. Where a type had a
     rule of its own for the vector of no length, the rule is kept under a name: `SafeNormalize` (the z axis, from `SdfVector`),
     `LineVectors.UnitOrZero` (the vector itself, from `LineVector`). `UgpMath.IsZero`/`AllFinite` and
     `CubeCornerGeometry.Reflected` are where their only users are. About 1,300 calls were rewritten at the places the compiler
     listed. Same numbers: the printed output of the tests of every feature touched is the same line for line apart from
     timings (see the commits for the filters). `SpecularManifoldSampler.Cross` (a segment against a plane) is `CrossesPlane`,
     as it hid the cross product. Left as it is: `DualVector` (three `Dual` numbers of the automatic differentiation, not a
     floating-point type). The continuation lines of the statements that got longer are no longer aligned (style stage).
   * d. One set of root solvers in `util/root.cs`: **begun**. It holds `SolveQuadratic` and `SolveCubic` (from `cubicsolver.cs`),
     `PolynomialRoots`, `EvaluatePolynomial` and `FindClosedRoot` (from `polynomialroots.cs`); both files are gone. Now sharing them:
     the quadratic of `rocap.cs` (pbrt's `Quadratic`) and of `util/micrograin.cs`, and the bracketed Newton searches of
     `shellprism.cs` (`Bisect`) and `shapes_quadrics.cs` (`FindRoot`), which were copies of `FindClosedRoot`. Still their own:
     `shellprism.cs` (`QuadraticRoots`, `CubicRoots` over an interval: calling `PolynomialRoots` instead was measured on
     31 December 2026 and is kept out, the displacement traversal benchmark of `Displaced.*` went from 37-48 ms to 48-65 ms
     a configuration with the same leaves and no mismatches, because the unrolled cubic is on the hot path of every prism), `ugp_scene.cs` (`NewtonBisection`, in
     `double` where pbrt's is `Float`), `shapes_blobby.cs` (`Refine`, the Illinois method on a function).
   * e. One random number generator: `System.Random` to `RNG`. **Done outside the tests** (16 generators in 14 files, 31 December
     2026); `(Float)NextDouble()`, which can round up to 1, is `Uniform<Float>()` now. The tables and scatterings they seed
     (fur, fabric, paper, ice halo, aurora, light cache, proxy tracing centroids) have other numbers than before. The Gaussian
     process shapes no longer seed a generator from `Environment.TickCount` for the rays traced outside of a sample: the
     realization of such a ray is a sequence of the hash of the ray (`gpisshape.cs`, `scgpis.cs`). Left: the tests (233 uses)
     and `UgpRandom` (`ugp_math.cs`), a second PCG32 with 24-bit doubles.
   * f. Determinism: **begun**. Fixed: the area sampler of the SDF shapes (`sdfsampling.cs`) gathered its triangles in the
     order in which the threads ended, so `Sdf.Importance*` printed other numbers in every run, and the dense initialization
     of the Gaussian primitives (`ugp_denseinit.cs`) gathered the primitives of the views the same way; both keep the order of
     the work now. The `lock` blocks outside the tests were read for lists filled and sums added in the order of the threads.
     Then fixed (1 January 2027): the ply table of the fabric (`fabricplysim.cs`, the instances in at most 64 groups added in
     order), the contributions of the proxy tracing subspaces (`cpu/proxytracing.cs`, added in the order of the eye points),
     and the seeds of the MLT bootstrap (`cpu/integrators.cs`, `mlt2`, `emlt`, `emlt2`: the bag sorted by index).
     Still dependent on the threads:
     - built before rendering: the areas of the OSL objects (`osl_scene.cs`, last digits only) and the order of the emission
       lights of the media (`media.cs`: the media are made in parallel and have no key to sort by there);
     - the optimizer of the Gaussian primitives (`ugp_reconstruct.cs`): the loss and the gradient are added by thread, so two
       runs part after a few iterations; it needs a fixed partition of the rows with one accumulator each, added in order;
     - drawn lazily while rendering, by whichever thread asks first: the realization of `fieldmesh.cs`;
     - learned while rendering, as in Open PGL: EARS (`cpu/ears.cs`), lens guiding, photon guiding.
2. **`Float`**: **begun** (1 January 2027).
   * pbrt-v4's own files were compared with pbrt-v4 function by function (`tools/cohesion/doubleinventory.py`). After the
     triangle, what is in `double` in them is either in `double` in pbrt-v4 too (the film sums, `SummedAreaTable`, `AliasTable`,
     `PiecewiseLinear2D`, the MLT statistics, `DifferenceOfProducts` and the other error-free transformations) or belongs to
     something added to a pbrt class (the diced quadrics, the line and texture sampling of the area lights, the droplets of the
     cloud). One function of pbrt-v4 is replaced by another method: `Transform.Decompose` (the closest rotation in closed
     form, in `double`, where pbrt-v4 iterates the polar decomposition in `Float` and exits on a singular matrix). It stays as
     it is for now (decided 31 December 2026).
   * The added features, one at a time: `tools/cohesion/tofloat.py` on the files of the feature and its tests, the build, the
     tests before and after. Where a result moves by more than the rounding of `Float`, the formula that loses the digits is
     looked for and replaced by pbrt's robust form (`AngleBetween` for the angle of two nearly equal directions,
     `DifferenceOfProducts`, `SafeSqrt`), and only what still fails stays in `double`, listed below.
   * `GaussLobattoIntegrator` (what `Spectrum.Integral` uses) is Mitsuba's class again, in `util/quad.cs` as in Mitsuba's
     `quad.h` and `quad.cpp`: in `Float`, with its constructor and its convergence estimate, the members in the order of the
     header under names in the style of pbrt-v4. `Spectrum.Integral` returns `Float`. The integrator had been cut down to a static function in `double` inside `util/spectrum.cs`.
   * Done: the retroreflectors (`retroreflector.cs`; 16 tests pass as before; the values agree to 5 or 6 digits). The table of
     the glass beads took the angle of the returned ray as `acos` of a cosine next to 1, which put the rays of its first bins
     in the wrong bins at 32 bits (the value toward the source 2.5 times too large); it and the three places of the BxDF
     that did the same are `AngleBetween` now (17234 against 17424 in `double`).
   * `Triangle.IntersectTriangle` (`shapes.cs`): **done**, the edge functions are pbrt-v4's again (`DifferenceOfProducts` in `Float`,
     the fall back to `double` only where one is zero).
   * Still to compare with pbrt-v4, by their count of `double`: `util/spectrum.cs` (121), `util/math.cs` (106), `bxdfs.cs` (67),
     `cameras.cs` (62), `cpu/integrators.cs` (51), `film.cs` (39), `util/transform.cs` (39), `shapes.cs` (the diced quadrics),
     `util/sampling.cs` (26), `lights.cs` (15), `media.cs` (13), `samplers.cs` (8). Some of these are pbrt-v4's own.
3. **Layout**: subfolders by area, tests beside sources, project and solution files updated.
4. **Style**: one-line bodies expanded, names and comments in pbrt-v4's manner.
5. **The other ports**: OIDN, OpenSubdiv, Open Shading Language, MaterialX, Open PGL, OpenVDB, Ptex and the rest against their originals.

## `double` that stays, and why

* `linesampling.cs` (the line sampling of the area lights, Salesin and Jarosz 2019, with its occluders). Tried in `Float` on
  1 January 2027. Without occluders it is as good as in `double`. With occluders the density that `Density` gives for a
  sampled point is no longer the density of the sample: it differs by more than 1% for up to 4% of the samples (none in
  `double`), the density integrates to 0.985..1.029 where it integrates to 1, and one visible solid angle came out 8% high
  (`LineSampling.RotatedRectangle`). The ends of the visible intervals of a line behind the shadow triangles are where the
  digits go. It stays in `double` until the intervals have a form that holds at 32 bits.
Tried and not yet carried through:

* The SDF family (`sdf*.cs`, 30 files, with its compiler), on the branch `float-sdf`, 31 December 2026. The SDF compiler calls
  the `std` stub there in place of `System.Math`. Found so far, and changed on the branch: the hit distance of the tracer is 64
  roundings of `Float` (1e-8 cannot be reached at 32 bits: the march ran to its last step); the step of the differences is
  `SdfNode.DifferenceStep`, and the gradient is the central difference where `Float` is `float` (the tetrahedral difference
  is of the first order in the step, which shows once the step is some thousandths); guards against underflow and paddings
  of bounds. `Sdf.*` passes (33 tests). Of the other SDF suites 62 tests pass and 21 fail, most on counts against bounds
  written for `double`; two are not yet explained (`ngonprism` against `hexprism` differ by more than 1e-4 at a quarter of
  the points; surface points outside their box). `SdfCarving.Mesh` does not end in reasonable time: the half space of a cut
  is a ball of 64 radii, and where it meets the other balls the digits are lost. Not merged until all of it passes.
* To do in `Float` as well, by decision of 31 December 2026: the Gaussian process implicit surfaces (`gpis*.cs`,
  `gaussianprocess.cs`) and the micrograin and PolyGrain files (`util/micrograin.cs`: our own C++, not a port to keep in
  `double`), with pbrt's compensated arithmetic (`DifferenceOfProducts`, `SumOfProducts`, `TwoProd`, `CompensatedFloat`)
  where a difference cancels.

* The Gaussian primitives (`ugp_*.cs`, `ugpmedium.cs`), 1 January 2027: with `tofloat.py` and twelve casts they build. 12 of
  36 tests pass as they are. Most of the others fail on bounds written for `double` (1e-12, 1e-9 against differences of
  1e-7, the rounding of `Float`), which is each test to look at. One failure is real: `UgpMath.SymmetricEigen` returns NaN
  at 32 bits (its sweep stops on a threshold chosen for `double`), so every material that is prepared throws. The family
  needs its eigenvalue solver and its optimizer looked at before it can move; the trial was put back.


## Removed

* 31 December 2026: PN triangles, Phong tessellation triangles and Phong quads (`phongtriangle.cs`, the `"pn"` and `"phong"` types of
  `Shape "curvedpatches"`). The Gregory patches are `Shape "gregorypatches"` in `gregorypatch.cs`; the helpers the other patch
  shapes use are in `patchfit.cs`. No scene in `scenes/` used `curvedpatches`.

## Found on the way

* `HazyGloss.TransmissionHaze` failed, and failed in the repository as it was received (checked with the binaries built before
  any change). `HazyTransmissionBxDF` added to `f` and to `PDF` the light that crosses the interface and the layer without a
  scattering, which `LayeredBxDF` already has a term for: the transmission by `f` was up to 1.7 times that by `Sample_f` (the
  albedo by `f` up to 1.67), so the light found by light sampling through the material was too bright and disagreed with the
  light found by sampling the BxDF. The second term is removed (1 January 2027): the two albedos agree within 2.0 standard
  errors. The scenes with the transmission haze of the hazy gloss material render darker than before where they are lit by
  light sampling.
