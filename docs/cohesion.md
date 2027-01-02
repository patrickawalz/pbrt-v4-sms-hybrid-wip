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
* Pointers where pbrt-v4 has them (1 January 2027): a struct that a function fills or changes is passed by pointer (`Float *pdf`,
  `Vector3f *wi`), not by `ref`, `out` or `in`, in pbrt-v4's own code and in the extensions, and in the other ports where their
  originals use pointers. What cannot be pointed to (a class, an array, a struct that holds a reference) stays as it is. Counted
  in `src/pbrt` on that day: 4,309 `out`, 687 `ref`, 310 `in` parameters. First pass done on that day: see "Pointer pass" below.
* No dead code in `src/pbrt` (1 January 2027; the ported libraries are not part of this): see "Dead code pass" below.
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
   * **The SDF family: done** (1 January 2027, 31 `sdf*.cs` files with the compiler of the fields and the tests). Nothing
     in it asks the size of `Float`: the step of a difference is `cbrt(MachineEpsilon) / 4`, the epsilon of a hit
     `64 MachineEpsilon` of the size of the box, the tolerances multiples of `MachineEpsilon`, the bounds of the tests a fixed
     part plus a multiple of `MachineEpsilon`. What it took:
     - the gradient is analytic by default (`SdfShapeOptions.analyticGradient`); the fall back is the central difference over
       the step the two rounded points really are apart. Measured in `docs/measurements/sdf-gradient-float.txt`;
     - the compiled gradient of `min` and `max` takes the operand that is not a constant where the two are equal (the flat
       face of a box had a zero gradient);
     - the mesh (`SdfMeshDistance`, `SdfMeshPart`) has an analytic gradient from the closest point: one search, not six values;
     - the carving (`sdfcarving.cs`) with pbrt's compensated arithmetic: the points of three balls from `InnerProduct` and
       `DifferenceOfProducts`; the convex hull asks the side of a point with `Orientation` (`TwoSum` differences, `TwoProd`
       triple products, the plain value first where it is above its bound) and has no tolerance; a point next to one that is
       there is the same point (cells of 4096 roundings), and the planes and the box are moved out by four cells. The
       decomposition takes two to three times as long as it did in `double` (more facets);
     - `SdfConvexPolyhedron` and `SdfCurveTube` had tolerances and steps below a rounding of float.
     Run with `Float` = float: 86 + 59 tests of the SDF suites and of `DualContouring`, `GaussianProcess`, `Gpis`,
     `Macrofacet` pass. Four scenes of `scenes/sdfshapes` against the build in `double` (12 or 24 spp, mean of the image):
     roundedbox 0.57764 / 0.57763, metaballs 0.6104 / 0.6121, dini_search 0.6304 / 0.6263, klein 0.5048 / 0.5094; the normals
     of the first hit differ at 0.00 to 0.32% of the pixels. The last two differences are above what two seeds of the build
     in `double` differ by (0.0004, 0.0006) and are not explained yet (the Dini search was repaired, see below; klein is not).
     Rays on a sphere 760 ns against 936 ns, on a blend 1800 against 2563 ns.
   * The build with `Float` = double (`PBRT_FLOAT_AS_DOUBLE`) does not compile: 538 errors, nearly all outside the SDF
     family (path guiding, OSL, `util/spectrum.cs`, `cpu/aggregates.cs`, ...; `util/noise.cs` has a `double` overload of
     `Noise` beside the `Float` one, for `shellexpression.cs`). Not begun.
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

* 1 January 2027, `SdfDini` (`Shape "sdf"` `dini(..., "search")`): the search took the (u, v) of the other pass of the sheet,
  0.03 away, for 64 of 30000 points of the surface (in `double`; the table of the profile keeps one foot, and v and pi - v
  are as far from the axis). The descent starts from both now: 0 of 30000.
* 1 January 2027, `SdfDda.TrianglesOfCells`: the tube of the test was wound inside out, so with the winding number its field
  had no sign. Rewound.
* 1 January 2027: the columns blend of hg_sdf (`SdfStepBlend`) jumps where one of the two fields crosses the width of the
  blend, by as much as the radius of a column. Left as hg_sdf has it; its test lets a step across the jump through.

* `HazyGloss.TransmissionHaze` failed, and failed in the repository as it was received (checked with the binaries built before
  any change). `HazyTransmissionBxDF` added to `f` and to `PDF` the light that crosses the interface and the layer without a
  scattering, which `LayeredBxDF` already has a term for: the transmission by `f` was up to 1.7 times that by `Sample_f` (the
  albedo by `f` up to 1.67), so the light found by light sampling through the material was too bright and disagreed with the
  light found by sampling the BxDF. The second term is removed (1 January 2027): the two albedos agree within 2.0 standard
  errors. The scenes with the transmission haze of the hazy gloss material render darker than before where they are lit by
  light sampling.

## Math calls (1 January 2027)

Rule: no call of `System.Math` or `System.MathF` outside the stub. A call that is found becomes a call of `std` (`std.max`, `std.sqrt`, ...), and a function that the stub does not have yet is added to it and called; nothing goes back from `std.x` to `Math.X`. A tool that compiles by itself includes `std.cs` (which needs nothing else of pbrt; the two overloads that take a `pstd::span` are in `std_span.cs`) or references `pbrt_lib`.

Done in `src/pbrt` (sources, tests, tools): 436 calls in 69 files. `Math.Round(x)` is `std.rint(x)` (both round to even), `Math.Round(x, MidpointRounding.AwayFromZero)` is `std.round(x)`, `Math.Round(x, n)` is `std.rint(x * 1e n) / 1e n`, `Math.Log(x, 2)` is `std.log2(x)`, `BitIncrement` and `BitDecrement` are `std.nextafter`. Added to the stub for calls that `<cmath>` has no function for: `std.sign`, `std.sincos`. As in C++, a `float` argument now gives a `float` result where `Math.X` promoted it to `double`.

Ported libraries (rule set on 1 January 2027): the source of a port stays as close to its original as it can, so that an update of the library is easy to bring in. A call is a `std` call only where the original has a `std::` call; what the original writes another way stays that way (`powf`, `sqrtf`, a bare `max`, a constant of its own such as FLIP's `const float PI = 3.14159265358979f`). The constants keep the type that the original has (`float` or `double`), not `Float`. Where C# needs the stub for a name that the original writes bare, the stub is reached through a global using so that the line reads as the original. Each library is checked against a fresh download of its source, one at a time.

The stub is a shared source project, `src/stdlib` (`stdlib.shproj`, `stdlib.projitems`, `std.cs`; in the solution since 1 January 2027). A project that uses it has `<Import Project="…/stdlib/stdlib.projitems" Label="Shared" />`: `pbrt_lib` (whose `std` is public, and is the one that the tests and the tools that reference `pbrt_lib` use: they do not import it again), and the programs that stand alone (`cmd/rgb2spec_opt`, `cmd/cyhair2pbrt`, `cmd/osdtest`). A library that `pbrt_lib` references (`osl_lib`, `materialx_lib`, `oidn_lib`, `opensubdiv_lib`) imports it with `STDLIB_INTERNAL` defined, which makes its copy internal: two public `std` would be ambiguous for every project that references both. None of those four imports it yet. The parts of the stub that need pbrt (`std_span.cs`, the threading types of `util/parallel.cs`) stay in `src/pbrt`.

Layout of `src/stdlib` (1 January 2027), a hybrid of newlib, musl and the GCC library, on the base of the partial library that was written before the port (`stdlib_partial.zip`; it is not golden: much is missing):
- `libm/math` and `libm/common` with newlib's file names: `w_sqrt.cs` (double) and `wf_sqrt.cs` (float, with the C form `sqrtf` beside `sqrt(float)`), `s_sin.cs` / `sf_sin.cs`, `e_exp.cs`, `fdlibm.cs`, ...; one function per file.
- the headers at the top: `math.cs` (`M_PI`, `M_E`, the classification constants), `cmath.cs` (the integer overloads of `<cmath>`, and `sign`, which C++ does not have), `algorithm.cs`, `utility.cs` (`min`, `max`, `pair`), `limits.cs`, `stdint.cs`, `stddef.cs`, `_default_types.cs`, `stdlib.cs`, `string.cs`, `abs.cs`, `labs.cs`, `float.cs`, `endian.cs`.
- Where the partial library and the stub of the port both had a function, the port's is the one kept (it is what the code was tested with: `std::min` and `std::max` with the C++ rule for equal and unordered arguments, not `Math.Min`). What only the partial library had is in as it was (the fdlibm ports of `exp`, `fmod`, `erff`, `scalbn`, `frexp`, ...). `memcpy` and `memmove` are `NativeMemory.Copy` (the partial library imported them from `msvcrt.dll`, which is Windows only).
- Differences from the partial library: the class is in the global namespace, as every call of the code base has it (the partial library had `namespace magi` and a global `using static magi.std`; stdlib itself has `global using static std;`, so a port in a project that imports it calls the C names bare, as `ext/flip/flip.cs` does); `size_t` and `ptrdiff_t` are 64-bit integers, as in the port, not `UIntPtr` and `IntPtr`. The integer aliases (`int8_t` .. `uint64_t`, `size_t`, `ptrdiff_t`, `uintptr_t`) are stdlib's now and no longer in `pbrt.cs`.
- Placement checked on 1 January 2027 by the header that C++ includes for each function (`docs/porting-rules.md`, 11a): `min` and `max` were in `utility.cs` and are in `libstdcxx/algorithm.cs`; `swap` was in `algorithm.cs` and is in `libstdcxx/utility.cs`; `numeric_limits` is in `libstdcxx/limits.cs` apart from the constants of `<limits.h>`; `abs(int)` and `labs` are under `libc/stdlib`, `memcpy` and `memmove` under `libc/string` (a file each); `exp2` is `libm/math/w_exp2.cs`, where newlib has it; the headers were put under `libc/include` and taken out again the same day: stdlib has no include directory (a rule of stdlib only, for now); in every port a header and its source that are in the same folder are one file, .h first, so `math.cs` is in `libm`, `stdlib.cs` in `libc/stdlib`, and `stdint.cs`, `stddef.cs`, `limits.cs`, `float.cs` and `machine/` are in `libc`. Every file of `libm` defines the function that its name says (one helper, `erfc_cf`, is with `erf`). `sign` (in `libstdcxx/cmath.cs`) and `sincos` (in `libm/common`, a GNU extension) are in no standard header.
- A C form of a function that a port calls (`powf`, `sqrtf`, `expf`, `fabsf` so far) is another function of the stub, in the float file of its function.

State of the libraries:
- `src/ext` as compiled into `pbrt_lib` (flip, lodepng, nanoflann, openexr, openpgl, openvdb, ptex, skymodel, stb_image): commit `7be8bec` changed every `Math` call to the `std` call of the same function and every `Math.PI` to `std.M_PI` without looking at the originals. That was too broad and is to be redone library by library against the originals.
  - FLIP: done. The original of the port is the copy that pbrt-v4 ships (`src/ext/flip/flip.cpp`), not today's NVlabs/flip (whose `FLIP.h` has a `PI` of its own: the change to that, commit `2c7128e`, was wrong and is taken back). As the original: `float(M_PI)`, `powf` (7), `sqrtf` (9), `expf` (3), `fabsf` (4) and the `std::` calls where it has `std::`. The originals of the other libraries of `src/ext` are pbrt-v4's copies too, where it ships one (lodepng, openexr, openvdb, ptex, skymodel, stb, utf8proc).
  - skymodel: done, against `src/ext/skymodel/ArHosekSkyModel.c` of pbrt-v4. The original is C and calls `pow`, `cos`, `sin`, `exp`, `sqrt` bare: so does the port (`using static std;`; the `pow` wrapper that the port had is gone). `MATH_PI` and the other macros were already as the original.
  - lodepng, stb_image, openexr: `lodepng.cs` (about 300 lines), `stb_image.cs` and `openexr.cs` (about 600 lines) are not line for line ports of their libraries: they are short readers and writers written for the port. A check of their calls against the originals has nothing to hold on to; they are replaced when the libraries are ported in full (OpenEXR is part of the OpenImageIO port that is asked for).
  - ptex: done, against the commit that pbrt-v4 pins (wdas/ptex `054047d`; today's master spells things another way and is not the original of the port). As the original: bare `exp` (PtexFilters, PtexTriangleKernel), `fabs` (PtexHalf, tests/halftest), `sqrtf` (PtexTriangleFilter, 5), `PtexUtils::max` (PtexReader, with the `long` overload that the template gives), `std::max` where it has `std::max`. The `PtexUtils.min`, `max`, `floor`, `ceil`, `abs` of the port are the original's. The lines that exist only in the port (buffer sizes of the C# streams) keep `std`.
  - The rule for every library from here: the original is the commit that pbrt-v4 pins (`git ls-tree` of pbrt-v4: lodepng `8c6a9e3`, openexr `f723c39`, openvdb `414bed8`, ptex `054047d`, stb `af1a5bc`, utf8proc `d7bf128`, zlib `5a82f71`, libdeflate `1fd0bea`), or the release that the port names for the libraries that pbrt-v4 does not have (openpgl, nanoflann, OpenSubdiv, OSL, OIDN, MaterialX).
  - nanoflann: done (the two calls are `std::min` and `std::max` in `nanoflann.hpp`).
  - openpgl (0.8.0, commit `c0adbba`, as `Version.cs` names it): the calls that 7be8bec changed, matched line by line against the original. 87 of 133 lines have a line of the original that they are the port of; 20 of those were spelled another way and are now as the original: `std::fabs`, `powf`, `embree::sqrt`, `embree::exp`, `embree::log`, `embree::cos` (the class `Embree` of the port is `embree`, as the namespace, and has the scalar `sqrt`, `exp`, `log`, `cos` of `emath.h`). The other 46 lines have no line of the original behind them (the vector types and the SIMD replacements of `openpgl_common.cs` and `embree/simd.cs`, the blocks of the parallel loops, `data/Signature.cs`): they keep `std`. Not done: the rest of the line by line pass of openpgl (everything that is not a math call; `fastapprox::`, `embree::rcp`, `embree::clamp`, bare `max`).
  - NanoVDB: done, against the commit that pbrt-v4 pins (openvdb `414bed8`, `nanovdb/nanovdb/NanoVDB.h` and `util/SampleFromVoxels.h`). The original calls the C names bare and by type: `fmaf` in the float overloads of the matrix products and `fma` in the double ones (30 lines), `floorf` / `floor` and `ceilf` / `ceil` in `Floor` and `Ceil`, `rintf` in `Round`, `floorf` / `floor` in the samplers; so does the port. `rintf` is new in the stub. The three `std` calls left are lines of the port alone (the chunks of the C# stream in `util/IO.cs`, the generic `length`).
  - Asked for on 1 January 2027: full ports (as fully as C# allows) of OpenEXR, OpenImageIO, IlmBase/Imath (a shared source library), Embree, OpenColorIO (Blender's looks use it), and every library of pbrt-v4's `ext` and every one added here buildable either as shared source inside `pbrt_lib` or as a DLL of its own, by a build option (the ones that are DLLs only today, `opensubdiv_lib`, `osl_lib`, `materialx_lib`, `oidn_lib`, included). Also: a full port of OpenVDB, to take the place of the NanoVDB uses where it is faster.
- `opensubdiv_lib` (`src/ext/opensubdiv/far`, `sdc`, `vtr`): done on 1 January 2027 against OpenSubdiv 3.8.0 (tag `v3_8_0`, commit `1d90921`). The project imports `stdlib` with `STDLIB_INTERNAL`. All 84 calls and constants are as the original writes them: `std::max`, `std::min`, `std::cos`, `std::sin`, `std::sqrt` are `std.max` ... (54 lines matched to their lines of the original; the other 19 are lines of the port alone, buffer sizes and `StdVector`), `M_PI` is `M_PI` (18), `REAL(M_PI_2)` is `R(M_PI_2)` (it was `Math.PI / 2.0`). `M_PI_2` is new in the stub.
- `oidn_lib` (`src/oidn`): calls done on 1 January 2027 against Open Image Denoise 2.5.1 (tag `v2.5.1`, commit `6602ee2`). The project imports `stdlib` with `STDLIB_INTERNAL`. The class `MathFunctions` is `math`, the name of the namespace of `core/math.h`, and has `min`, `max`, `pow`, `log`, `log2`, `exp`, `exp2` (the `using ::pow;` lines of `math.h`) and `reduce_max`. `math::pow`, `math::log`, `math::exp`, `math::log2` are `math.pow` ...; `math::exp2(sum.first / float(sum.second))` of `cpu_autoexposure.cpp` was `MathF.Pow(2.0f, ...)` and is `math.exp2` again; `math::reduce_max(forward(vec3f(yMax)))` is one line again; the bare `min` and `max` of `platform.h` are bare (24 calls); `std::min` of `progress.cpp` is `std.min`. `ProgressiveDenoiser.cs` and `OidnDenoiser.cs` are not files of Open Image Denoise: `std.*` and `M_PI`. The line-by-line pass of the rest of the port is still to do.
- `osl_lib` (sources: submodule `src/osl`, https://github.com/patrickawalz/OpenShadingLanguage, since 2 January 2027, with the directories and files of the original under `src/osl/src` (one C# file for each original file; the .NET IL code generator is `src/osl/src/extensions/il`); project `src/osl_lib`, which also compiles `src/osl_lib/materialx.cs`, the MaterialX document translator that is not part of OSL; `-p:OSLAsDll=false` compiles the sources into `pbrt_lib` instead).
- `materialx_lib` (sources: submodule `src/materialx`, https://github.com/patrickawalz/MaterialX, since 2 January 2027; project `src/materialx_lib`; `-p:MaterialXAsDll=false` compiles the sources into `osl_lib` instead): done on 1 January 2027 against MaterialX 1.39.6 (tag `v1.39.6`, commit `670d092`). Every call of the original is a `std::` call, so the 51 calls are `std.sqrt`, `std.pow`, `std.abs`, `std.sin`, `std.cos`, `std.min`, `std.max`, `std.acos`. `materialx_lib`, `materialx_test` and `mtlxgold` import `stdlib` (the library with `STDLIB_INTERNAL`).
- `osl_lib` (`src/osl`): first pass on 1 January 2027, against OpenShadingLanguage `4483c00` (the commit of the port, now checked out at `/home/claude/OpenShadingLanguage`, which is where the tests look for `stdosl.h`) and, for `src/osl/oiio`, OpenImageIO 3.1 (tag `v3.1.21.0`, commit `5c314e8`). No `Math.` or `MathF.` call is left (582 calls). Of these, 283 lines were matched to their line of the original and are spelled as it has them (`sqrtf`, `fabsf`, `copysignf`, `floorf`, `powf`, `tanf`, `std::max`, `std::min`, ...); the others are `std.*` and are for the line-by-line pass (most are in `oiio/texturesys.cs`, `oiio/fmath.cs`, `gabornoise.cs`, `bsdl.cs`). Constants: `M_PI`, `M_PI_2`, `M_PI_4`, `M_1_PI` as the original has them (`float(M_1_PI)` was `(float)(1.0 / Math.PI)`, `float(M_PI_4)` was `(float)(Math.PI / 4)`); `gabornoise.cs` writes `(float)M_PI` and `(float)M_TWO_PI` where it had constants of its own; `M_TWO_PI` is in `fmath` as in `fmath.h`, and the `M_PI` copies of `fmath` are gone (they are `math.h`'s). Deviations put right: `tanf(0.5f * m_fov * M_PI / 180.0)` takes the tangent of the float again (it was the double tangent, then a cast), `osl_round_ff` is `roundf`, `fast_rint` is `std.rint`, the constant folders of `floor` and `ceil` are given `floorf` and `ceilf`. `fmath_jit.cs` is generated from `fmath.cs` again (`oiio/tools/gen_fmath_jit.py`, which writes `std.fma`). `osl_lib` (with `STDLIB_INTERNAL`), `osl_test`, `oslc`, `oslinfo`, `testshade`, `testrender` import `stdlib`. `pbrt_test.cs` has `global using static std;`, since `pbrt_test` compiles the OSL tests and a project gets the bare names only from a global using of its own.
- `src/pbrt/util/pstd.cs`: the math of `pstd.h` is as pbrt-v4 has it (`::sqrtf`, `::fabsf`, `::copysignf`, `::floorf`, `::ceilf`, `::roundf` are bare; the double ones, whose names `pstd` itself has, are `std.sqrt`, `std.floor` ...). The one `Math.` call left in `src/pbrt` is in `rgbspec/external/rgbspectrumresources.cs`, which is compiled into the assembly `pbrt_rgbspec`; that project has no stub and its project file is left alone.
- Type names (rule 9), 1 January 2027: where a line of a port matches a line of its original and the original writes a fixed-width name there, the port writes it too (`uint32_t`, `uint64_t`, `int64_t`, `uint8_t`, `int8_t`, `uint16_t`, `int16_t`); the names are the global usings of `stdlib` and are the same types, so nothing but the spelling changes. 358 lines: `src/pbrt` 75 (it had most of them already), ptex 88, NanoVDB 75, Open PGL 87, MaterialX 22, OSL 9, FLIP 1, OIDN 1. The three ptex test programs (`halftest.cs`, `rtest.cs`, `wtest.cs`) are compiled into projects without the stub and have the aliases they use at the top of the file. Not done: `size_t` (the ports hold counts in `int`), and the names with a space (`unsigned int`, `unsigned char`, `long long`), which are for the separate pass.
- Intrinsics, 1 January 2027: `src/stdlib/libc/machine/intrinsics.cs` has the vector types of `<immintrin.h>` (`__m128`, `__m256`, `__m256i`, each a struct around the .NET vector with conversions both ways) and the intrinsics under their C names (`_mm256_add_ps`, `_mm256_cmp_ps` with `_CMP_LT_OS` ..., `_mm256_blendv_ps`, `_mm256_fmadd_ps`, `_mm_rcp_ss` ...), after the approach of Wibic.RawIntrinsics and SimpleIntrinsics; it was written for this repository and holds only what is called. The first user is `src/ext/openpgl/embree/simd.cs`, which now reads as `vfloat8_avx.h`, `vboolf8_avx.h` and `emath.h` do. Three things changed with that, each towards the original: `>` and `>=` of `vfloat` are `_CMP_NLE_US` and `_CMP_NLT_US` (true when an operand is a NaN; they were the ordered comparisons), the scalar `rsqrt` adds and multiplies separately (`_mm_add_ss(_mm_mul_ss(...))`; it had a fused multiply-add, which neither the source nor GCC's code for it has), and `dot` is `madd(a.x, b.x, madd(a.y, b.y, a.z * b.z))`.
- Found on the way: `OSLShading.EvalOutput` wrote three floats for an `int` output whatever the count asked for, so an OSL float texture with an integer output wrote 8 bytes past a local of its caller. It showed as a `NullReferenceException` in `TextureDerivatives.OSL` (only with the default tiered compilation). It writes `count` values now.
- `size_t`, `ptrdiff_t`, `uintptr_t`, `intptr_t` (1 January 2027): they are `System.UIntPtr` and `System.IntPtr`, the integers of the width of a pointer, as in the partial stdlib the project started from. They had been `System.UInt64` and `System.Int64`, which is right only on a 64-bit target. The fixed-width names (`int8_t` ... `uint64_t`) are exact and unchanged. With that, `pstd.vector` takes and gives `size_t` (`size()`, `capacity()`, `resize`, `reserve`, the index), and 118 lines that cast to `ulong` for it, or held such a count in a `ulong`, say `size_t`. `gtest.cs` compares `nuint` and `nint` with the other integers.
- `std::` (rule 2, checked again on 1 January 2027 over every port, with the call either bare or prefixed on the port's side): a call is `std.x` where its line of the original has `std::x` and bare where the original has it bare. `pstd.cs` is as `pstd.h` (the CPU branch: `::sqrtf`, `::sqrt`, `::fabsf`, `::fabs`, then `std::copysign`, `std::floor`, `std::ceil`, `std::round`, `std::fmod`); it had `floorf`, `ceilf`, `roundf`, `copysignf`, which are the names of the GPU branch, and `%` for `fmod`. One place cannot follow the rule: `vecmath.h` writes `using std::abs;` and then `abs(t.x)`; in `vecmath.cs` a bare `abs`, `min`, `max` would bind to the overloads that the class `pbrt` has for `Interval` and `RGB`, so those 70 calls stay `std.abs`, `std.min`, `std.max`. `::sqrt(f)` in `pstd.sqrt(double)` is `std.sqrt(f)` for the same reason.
- stdlib is a repository of its own since 1 January 2027, https://github.com/patrickawalz/stdlib (shared source only, never a DLL), and is here as a git submodule at the same path, `src/stdlib`: the build fetches it when it is missing (`Directory.Build.targets` at the root: before the restore that `dotnet build` and Visual Studio run, `git submodule update --init --recursive`, or a shallow clone in a tree that is not a git clone), so nothing is run by hand; the project files import `stdlib.projitems` on the condition that it exists, and a build without restore stops with a message if it does not. The repositories created the same day for the ports (each to get a cover sheet after its upstream's, shared source and, but for stdlib and Imath, an optional DLL, tests, build and release workflows, `net11.0`): `googletest` (a full port, in place of `src/ext/gtest`), `Imath`, `openexr`, `OpenImageIO`, `OpenColorIO`, `OpenShadingLanguage`, `MaterialX`, `oidn`, `OpenSubdiv`, `openpgl`, `embree`, `openvdb`, `ptex`. The libraries of pbrt-v4's own `ext` that stay as they are need no such treatment.
- The .NET 11 SDK (11.0.101) is on the build machine since 1 January 2027; the project files are built as they are in the repository (no local `net10.0` copies any more).
- A project that references `pbrt_lib` and has no stub of its own reaches `std` (it is public in `pbrt_lib`) but not the bare names: it needs `global using static std;` in one of its files, as `pbrt_test.cs` has.
- Asked for on 1 January 2027, for later (after the others): a full port of Embree to C#.
- Asked for on 1 January 2027, not begun: OpenEXR, Open Shading Language, OIDN, OpenSubdiv and Open PGL checked out again and gone through line by line against their sources; a full port of OpenImageIO, which includes a full port of OpenEXR; a full port of IlmBase (Imath) as a shared source library for every library that uses it. The sources stay true to their C++ counterparts. Also asked for, for the same later stage: a full port of Embree (today `ext/openpgl/embree/simd.cs` has only what Open PGL uses of it).
- `src/pbrt`: the calls are done (above). The constants are pbrt-v4's own (`Pi`, `InvPi`, `Inv2Pi`, `Inv4Pi`, `PiOver2`, `PiOver4`; rule of 1 January 2027). Done where the value is a `Float` already (`(Float)Math.PI`, `MathF.PI`: 30 places in 12 files of our own). Not done in the code that is still `double` (about 1,260 `Math.PI`): pbrt's constants are `Float`, and with a 32-bit `Float` a `double` formula that takes `Pi` is right to 7 digits only. Tried on all of it on that day: `DiskSampling.SolidAngleMatchesQuadratures` (the closed form of the solid angle went from 1e-9 to a relative error of 122) and two `LightUnits` tests (1.5e-6 against a bound of 1e-9) failed, so it was taken back. Those constants change with the move of each file to `Float`. The `double` helpers of `util/math.cs` (erf, lgamma) and the reference ports of `src/pbrt` keep theirs.
- The viewers: not done (not built here).

The rules in short form: `docs/porting-rules.md`.

## Dead code pass (1 January 2027)

What counts as dead: a method, a property or a field of `src/pbrt` that nothing refers to, in the library, in the tests, in the tools of `src/pbrt/cmd`, in the viewers or in a string (a name that is looked up by reflection). Found with the compiler's own binding of the library (every name of every file bound to its symbol), not by text.

What stays whatever it is used by:
- what pbrt-v4 has (any name of its sources): the port keeps pbrt-v4's interface, used or not (`BalanceHeuristic`, `LogisticPDF`, the `Bounds` helpers, ...; 96 such members are used by nothing);
- the unrolled helpers that were asked for (`Pow1` .. `Pow32`, the per-type overloads);
- the ported libraries and the ports of reference code (`src/ext`, `src/osl`, `src/materialx`, `src/oidn`, and in `src/pbrt`: `ugp*`, `directtransmittance`, `gaussianprocess`, `gpisshape`, `gpisraymarch`, `facetforge`, `lux*`, the Blender, Bercon, Cycles, simplex, psrd and cellular noises, `optimal_orders*`, `hosek*`, `prague*`, `macrofacet*`, `osl_*`, `materialx*`);
- overrides, virtual and abstract members, the members of an interface, anything with an attribute, the fields of a struct, and a field whose initializer does something (the registrations of the statistics).

(`ZeroMemory`, `TrackedMemoryResource.Allocated` and `Deallocated` of `util/memory.cs` were put back the same day: they will be needed.) Removed: 82 members in 57 files (447 lines), and a second pass found nothing that the first had orphaned. With the warnings that the projects silence turned on (unreachable code, locals and fields that are never used) the library had 14 in `src/pbrt`: the ones in our own code are gone (a local of `MISSum`, two of `openpbr.cs`, the `sizeof(Float)` branches of `cpu/ubvh.cs`, which now use `gamma(3)`, `MachineEpsilon`, `NextFloatUp` and `NextFloatDown`); the rest are in the ports above or are pbrt-v4's (`hasErrored`, `currentLightIndex`).

Found on the way: `cmd/cyhair2pbrt.cs` did not build since the pass that moved `Math` to the `std` stub (the tool compiles its one file and has no stub); it builds again.

## Pointer pass (1 January 2027)

A `ref` or `out` parameter of a struct that can be pointed to becomes a pointer, as pbrt-v4 passes what a function fills (`Float *pdf`): `T* x` in the signature, `*x` and `x->f` in the body, `&local` at the call, and a declaration in the argument (`out Float t`) becomes a declaration before the statement. Done by a tool that binds every call of the library and of the tests (Roslyn), so a method and all of its callers change together.

- Converted: 1,116 parameters, in 292 files (the library, the tests).
- Kept as `ref`, as pbrt-v4 has a reference there: `SampledWavelengths &lambda` everywhere, and the 119 function and parameter pairs that pbrt-v4 declares `Type &name`.
- Not touched by the pass: `in` parameters (pbrt-v4's `const Type &`); parameters of a class, an array, a type parameter or a struct that holds a reference (no pointer to those); virtual, abstract and overriding methods and the members of interfaces (a hierarchy has to change as one); methods that a tool of `cmd` or a viewer names; the reference ports listed under the dead code pass.
- Left for the next pass, 467 parameters of methods that qualify (`/home/claude/work/ptr/left.txt` of the session lists each with its reason): 345 because a caller passes something whose address needs a `fixed` block (an element of an array, a field of a class, a local that a lambda captures) or declares the variable in a loop condition or an `else if`; 67 because another parameter of the same method stays (a method is converted whole or not at all); 49 because they are passed on from a parameter that stays; 6 because the method is used as a delegate.

## One-line bodies (1 January 2027)

The bodies of methods, constructors, operators and local functions that were on one line have their braces on their own lines: 1,845 bodies in 188 files of `src/pbrt` (one with a comment inside is left). Property accessors (`get { return x; }`) are as they were. The reference ports and the files of tables are not touched.

## Direct transmittance of the shadow rays of "scgpis" (Seyb 2026)

`src/pbrt/scdirecttransmittance.cs`, `"string transmittance" "direct"` on an `scgpis` shape with a renewal `"memory"` (the default is `"march"`). Scene: `scenes/scgpis/ens_renewalplus_direct.pbrt` (its control is `ens_renewalplus_all.pbrt`).

- Only the volume path tracer has the ensemble of the renewal models, so only its shadow rays use it. While a piece of a shadow ray is traced the shape lets the ray through and leaves a record; `ShadowTransmittanceAlong` multiplies the transmittance by the estimate. The shape `gpis` and the global memory are untouched.
- The estimate can be below 0 and above 1 for one ray; its mean is the probability.
- `ScDirectTransmittance.AgainstTheProcess`: against the Gaussian process of the shape drawn jointly at 160 sites of the ray, ten rays (free, inside, from a vertex), both kernels: |z| <= 1.4.
- `ScDirectTransmittance.AgainstTheMarch`: the march is of the sparse convolution noise, which is not Gaussian with few impulses. Squared exponential: within 0.015 at 8 impulses. Matern 5/2: 0.053 at 8 impulses, 0.025 at 64. With "direct" the shadow rays have the statistics of the Gaussian process and the other rays those of the noise.
- Measured on the scene at 12 spp: 147.5 s against 182.0 s of the march, image means 0.09% apart.

### Left for later (direct transmittance and the renewal models)

- The renewal memory models are defined along the direction of travel (a ray is conditioned on the vertex it left; the ensemble of a hit depends on the direction the ray came from), so they are not reciprocal. Only `"memory" "global"` is exact and the same in every integrator.
- bdpt and the other integrators render a renewal `scgpis` with the global realization. A version for them needs a transmittance estimator with a vertex at both ends of a connection, which Seyb 2026 does not have, and a rule for which end a light subpath is conditioned on.
- With `"direct"` the shadow rays have the statistics of the Gaussian process and the other rays those of the sparse convolution noise. For `matern25` the two are 0.053 apart at 8 impulses and 0.025 at 64: the shape warns when `"direct"` is asked for with `matern25` and fewer than 64 impulses.
- The estimate of a ray can be negative. The noise-aware pixel importance takes the variance of groups of passes and every pixel keeps the mean of its own samples, so a negative sample is one more sample: the scene renders with `"pixelimportance" "noise"` and has the mean of the march to 0.09%. The statistical denoisers take the moments of the samples (signed); a pixel can be negative only while it is far from converged.
- `"direct"` is for the shadow rays of the volume path tracer (traced with `Intersect`). The connections of the manifold next event estimation (`cpu/volumepathsupport_manifold.cs`) use the march, which is the same probability answered with 0 or 1. With the plain `"renewal"` memory the ray from a vertex is not conditioned, in the march and in the estimator alike (the free-space estimate).
- Polarised: `scenes/scgpis/ens_renewalplus_direct_pol.pbrt` (control `ens_renewalplus_all_pol.pbrt`); at 6 spp the image means are 0.04338 and 0.04344, 61 s against 77 s.
- `DirectTransmittance.ForcedCrossing` (zero mean) is reached only by a ray whose mean is null; the shape always has a mean, so its rays go through `Pivot`.
- klein and metaballs render 0.3 to 0.9% apart between the float and the double build of the SDF family: unexplained.
- `Float` = double does not compile (538 errors outside the SDF family).

## GPIS as participating media (Cui, Xu, d'Eon, Jarosz 2026)

- `src/pbrt/fullspherendf.cs`: the full-sphere Beckmann and GGX distributions of normals, their projected areas and exact samplers.
- `src/pbrt/gpismedium.cs`: `MakeNamedMedium ... "string type" "gpis"`, the process of the shape `scgpis` (its kernel is `"string gpkernel"` here: `"kernel"` is the transport kernel of a medium) rendered with no realization. Stationary kernels; a per-cell bound of the extinction and null-collision tracking. Scenes in `scenes/gpismedium` (the control is the shape with `"memory" "global"`).
- It is the local-conditioning approximation of the transport of the process: the rate of the first crossing of a ray from empty space is exact (`GpisMedium.InitialCrossingRate`, within 0.6%), what follows a crossing is not. It is a medium class of its own and shares nothing with the realizations of `gpis` and `scgpis`.
- Measured at 160x120: 16 spp in 10.5 s against 167.8 s of the realizations; at equal time (256 spp, 166.5 s) the noise measure is 0.036 against 0.98. The control has a realization per camera sample, so its image is the mean over the realizations; its highlight is a few bright pixels at any one seed. Over 28 seeds of 4 spp its image mean is 0.05439 with a standard error of 0.00090; the medium (64 spp) has 0.05544: 1.019 of it, within the error.
- `src/pbrt/gpissurface.cs`: `Material "gpissurface"`, the surface BRDF of section 5 with its single scattering in closed form (equation 42) and the other orders by the walk of Algorithm 4, polarised as the multiple-scattering conductor is. `GpisSurface.*`: with no depth it is the Beckmann and the GGX conductor to 2e-6; a surface of mirrors returns 1.0000 at every depth; at 64 spp the height field scene has the mean of the walk of `multiscatterconductor` to 0.03% (124 s against 76 s). Scenes in `scenes/gpissurface`.
- `src/pbrt/gpisinverse.cs`: the inverse conversion of sections 8.2 and 8.3, `"string mean" "density"` with a grid of extinctions (one value: a homogeneous medium), for the medium `gpis` and for the shape `scgpis`. `GpisMedium.InverseOfADensity`: the extinction of a uniform grid comes back to 1e-7. Scenes in `scenes/gpisinverse`: a puff of smoke as `uniformgrid` and as the process at the correlation lengths 0.2, 0.05, 0.01; MSE against the target 3.0e-3, 3.1e-4, 2.6e-4 at 64 spp (the last two at the noise of the renders), 46 to 58 s against 41 s.
- The bound of a cell of the medium is from `GpMean.LowestIn` and `SteepestIn` (the Lipschitz constant by default, the cells of the grid for the mean `density`): with the Lipschitz constant alone the smoke took more than four times as long.
- Resolved on 1 January 2027 (`GpisMedium.GivenStatistics`, `MajorantOfVaryingFields`, `NanoVdbDensity`, `GpisSurface.FacetForgeStrata`):
  - a NanoVDB file as the grid of the mean `density` (`"string filename"`, `"string gridname"`; `plytool densityvdb` writes one from a text file of values). `scenes/gpisinverse/gpis_inverse_vdb.pbrt` has the mean of the grid in the scene file to 1e-4;
  - the statistics themselves in the place of a process: `"string statistics" "sggx"` (section 8.2: the extinction is the density times the projected area of the flakes, to 6e-8) and `"explicit"` (section 8.3: the normals of a given mean and covariance, to 1e-7). `scenes/gpismedium/gpis_medium_sggx.pbrt`, `gpis_medium_explicit.pbrt`;
  - an amplitude and a length scale that vary (`"amplitudefield"`, `"lengthscalefield"` of the shape). The amplitude is exact: the medium of the mean mu and the amplitude a has the extinction and the normals of the medium of the mean mu / a to 4e-6. A length scale that varies is that of the noise of the shape, two independent noises at the powers of the base on either side of the length scale of the point, blended with weights of unit sum of squares: the covariance of the gradient is (low^2 / s0^2 + high^2 / s1^2) times the unit one plus (low'^2 + high'^2) grad f grad f^T (`GpisMedium.LevelTerms`; the second term is 12 to 15% of the variance along the ramp in the test), and the value stays of unit variance and uncorrelated with the gradient. `GpisMedium.VaryingLengthScaleStatistics`: against 40,000 realizations of the noise at three points, the variances of the gradient within 1.8%, that of the value within 1.4%, the correlations under 0.006. `scenes/gpismedium/gpis_medium_amplitude_ramp.pbrt`, `gpis_medium_lengthscale_ramp.pbrt` (control `control_scgpis_lengthscale_ramp.pbrt`; both have an area light, as the mirror of the control has no path to a distant light; image means 0.349 against 0.368 of the control at 4 spp). The bounds of the cells take the fields over the cell (`ScField.LowestIn`, `HighestIn`);
  - the full-sphere kinds of facet forge with `"layering" "asymmetric"`: strata of no depth have the albedo of the strata of the height fields of the same alphas to 1e-4. `scenes/facetforge/facetforge_fullsphere_strata.pbrt` (control `control_heightfield_strata.pbrt`): 87.4 s against 240.7 s of the height fields at 64 spp.
- The bidirectional integrators. `bdpt` was 6 to 7% below `volpath` with an area light on every medium whose extinction is one-sided (this one and `spheremacrofacet`; 12% at depth 1). Cause: a walk reaches a point of such a medium with the extinction of the way its photon travels. A camera subpath reaches the lit side of the surface with the large extinction of the light that leaves it, a light subpath with the small one of the light that goes into it (and a weight that is the ratio of the two, so its estimate is right in the mean but has very rare, very large samples). pbrt-v4 leaves the extinction out of the densities of the vertices because it is the same for both walks and cancels; here it is not, so the weights took the light subpath for as good a strategy as the camera subpath and the image lost what the rare samples carry. Fix: `PhaseFunction.DirectionalExtinction(photonDirection)` (one for every other phase function, the projected area for `SpecularPhaseFunction`), and `Vertex.ConvertDensity`, `Vertex.PDF` and `Vertex.PDFLight` multiply the density of a medium vertex by it for the walk that they are asked about (`lightWalk`). `bdpt`, `integralbdpt`, `mlt`, `vcm` and proxy tracing all take their densities from these. Measured after: `spheremacrofacet` with the area light at depth 2, three seeds, bdpt 0.07248, 0.07246, 0.07252 against volpath 0.07247, 0.07260, 0.07263; at depth 20, four seeds, bdpt 0.12146, 0.12158, 0.12193, 0.12068 against volpath 0.12157, 0.12159, and vcm 0.12086; this medium 0.05152 (bdpt) and 0.05145 (vcm) against 0.05177. Test `BdptVolume.OneSidedMediumMatchesVolpath` (both media, bdpt and vcm, depths 1 and 3, within 0.7%). Scenes `scenes/gpismedium/gpis_medium_beckmann_bdpt.pbrt` and `gpis_medium_beckmann_vcm.pbrt`. The light subpaths remain a poor strategy for the lit side of these media (bdpt is noisier than volpath there at equal samples and takes 2.6 times as long); the weights now know it. `SpecularPhaseFunction.AdjointScale` gave zero where the extinction of the arriving light was under 1e-7, which cut those samples out of the light subpaths; the bound is now 1e-20 (the ratio has to stay a finite `Float`), a share of the paths far below anything measurable.
- Facet forge has the two families as NDF kinds (`"string ndf" "fullspherebeckmann"`, `"fullsphereggx"`, with `"depth"`, `"tiltx"`, `"tilty"`; `util/facetforge.cs`, `facetforge.cs`): the projected area and the visible normals come from `fullspherendf.cs`, with no table and no rejection, and the roughness is textured and anisotropic. `GpisSurface.FacetForgeKinds`: the albedo of copper by the walks of facet forge and of `gpissurface` agree to 1e-4 in 8 cases. Scenes `scenes/facetforge/facetforge_fullsphere_*.pbrt`. No gain of speed was measured (113.6 s against 95.5 s of the `gp` kind at 64 spp, on surfaces that are not the same).

## GoogleTest and stdlib as repositories of their own (1 Jan 2027, late)

- `src/ext/gtest/gtest.cs` (the look-alike) is gone. `src/ext/googletest` is a git submodule of
  https://github.com/patrickawalz/googletest, the C# port of GoogleTest 1.18.0; `pbrt_test`, `osl_test` and
  `materialx_test` import its shared project `googletest/gtest.projitems`. The order of the suites in a run is now the
  order in which they are declared, as in GoogleTest, not the order of their names.
- `src/stdlib` (submodule) has its project and sources under `src/`: the import is `src/stdlib/src/stdlib.projitems`.
- `Directory.Build.targets` fetches both when either is missing (`git submodule update --init`, not recursive: googletest
  has stdlib as a submodule of its own, which this repository does not use).
- What came with the newer stdlib: `if (n)` and `!n` for arithmetic values (extension operators), `lgamma` from newlib in
  place of a Lanczos approximation, `fmaxf`/`fminf` that ignore a NaN as C's do (they were `Math.Max`/`Math.Min`),
  `hypot` from the runtime, `NAN`, `INFINITY`, `HUGE_VAL`.
- In the test files, `Environment.X` is written `System.Environment.X`: GoogleTest has a class `testing::Environment`.

## Open Image Denoise in a repository of its own (2 Jan 2027)

- The port is https://github.com/patrickawalz/oidn and is here as the submodule `src/ext/oidn` (common, core,
  devices/cpu, weights, and the entry point `apps/OidnDenoiser.cs`). `src/oidn` keeps what is ours: the Progressive
  Denoising extension (`ProgressiveDenoiser.cs`), its weights file, and `oidn_lib.csproj`.
- The build option: by default `oidn_lib.csproj` builds the library with the extension as `oidn_lib.dll`, which pbrt_lib
  and the viewer reference. With `-p:OidnAsDll=false` the same sources are compiled into pbrt_lib (the shared project
  `oidn.projitems`) and there is no `oidn_lib.dll`.
- `pbrt_exe`, `pbrt_test` and `magiview3` copy the weights from both folders.
- `src/osl/include` and `src/ext/ptex/src` are gone (rule 3a): the OSL headers are at `src/osl/`, Ptex is
  `src/ext/ptex/{ptex,tests,utils}`.

## OpenSubdiv in a repository of its own (2 Jan 2027)

- The port (Sdc, Vtr, Far) is https://github.com/patrickawalz/OpenSubdiv, here as the submodule `src/ext/opensubdiv`
  (its sources are in `opensubdiv/{sdc,vtr,far}`, its test in `regression/`). `src/opensubdiv_lib/opensubdiv_lib.csproj`
  imports its shared project and stays the default: `opensubdiv_lib.dll`. With `-p:OpenSubdivAsDll=false` pbrt_lib
  compiles the sources itself. `osdtest.csproj` compiles `regression/osdtest.cs`.
