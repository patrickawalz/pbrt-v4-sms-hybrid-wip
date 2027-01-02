# Rules for every port and every addition

The short form of what has been decided so far (the reasons and the history are in `docs/cohesion.md`). A rule that a
piece of code does not meet yet is still the rule; `cohesion.md` lists what is not there yet.

## 1. A port has a named original, and stays as close to it as C# allows

1. The original of a port is one exact source: the repository and the commit or release. For a library that pbrt-v4
   ships, it is the commit that pbrt-v4 pins (not today's master). It is written at the top of the port.
2. The same files, the same names of functions, variables and constants, the same order, the same control flow. No
   redesign, no easier approximation, no switch in the place of the real algorithm, no partial port. What cannot be
   ported is said before the work starts.
3. The goal is that an update of the library can be brought in by reading its diff.
3a. A port has no `include` and no `src` directory. A header and its source are one file, the header's text first
    and the source's after it (`foo.h` then `foo.cpp` in `foo.cs`), whichever folders the original keeps them in
    (`include/gtest/gtest.h` and `src/gtest.cc` are `gtest.cs`). A header without a source and a source without a
    header are a file each, beside the others.

## 2. Calls, constants and types are spelled as the original spells them

4. `std::sqrt(x)` is `std.sqrt(x)`. A call is a `std` call only where the original has `std::`.
5. A C name that the original calls bare (`sqrtf`, `powf`, `fabs`, `pow`) is called bare: the function is in the stub
   under that name, and stdlib has `global using static std;` for every project that imports it (a project that gets
   `std` through `pbrt_lib` and calls a bare name has `using static std;` in that file).
6. A helper of the library itself (`PtexUtils::min`, `embree::sqrt`, `fastapprox::exp`) is a member of the port's class
   of that name, not a `std` call.
7. No `System.Math` or `System.MathF` outside `src/stdlib`. A function that the stub lacks is added to it. Nothing goes
   back from the stub to `Math`.
8. A constant has the name and the type that the original gives it (`M_PI`, `MATH_PI`, a `PI` of its own; `float` or
   `double`, never `Float` in a ported library). pbrt code uses pbrt's constants (`Pi`, `InvPi`, `Inv2Pi`, `Inv4Pi`,
   `PiOver2`, `PiOver4`, `Sqrt2`).
9. The C and C++ type names are kept through global using aliases (`int32_t`, `uint8_t`, `size_t`, `ptrdiff_t`, ...),
9a. SIMD code that the original writes with intrinsics is written with the same intrinsics and types (`__m256`, `_mm256_add_ps`):
    they are in `src/stdlib/libc/machine/intrinsics.cs`, which gets a stub when a port first calls one.
   the same ones in every project; they come from `src/stdlib`. A type name with a space in it (`unsigned int`,
   `long long`) cannot be an alias: those are listed and dealt with in a pass of their own.

## 3. The standard library is one shared source project

10. `src/stdlib` (`stdlib.shproj`) is imported by every project that uses it. Its layout is that of newlib, musl and
    the GCC library: `libm/math`, `libm/common`, one function per file under newlib's file names, the headers at the
    top. The C form of a function is another function beside the C++ one.
11a. Libraries to be ported in full, each as a project of its own that the others share where they use it: OpenImageIO
    (with OpenEXR), IlmBase/Imath (shared source), Embree (after the others).

11a. Where a function of the stub lives is decided by the header that C or C++ code includes to get it, and inside
    that by where the C library keeps its source:

        src/stdlib/
          std.cs                         the class, its accessibility, `global using static std;`
          libc/                          stdint.cs, stddef.cs, limits.cs (INT_MAX ...), float.cs (FLT_EPSILON ...)
          libc/machine/                  endian.cs, _default_types.cs
          libc/stdlib/                   <stdlib.h>: stdlib.cs (_byteswap_*), abs.cs, labs.cs
          libc/string/                   <string.h>: memcpy.cs, memmove.cs
          libm/                          math.cs (M_PI, FP_*, fpclassify: what <math.h> declares and no source file has)
          libm/math/, libm/common/       <math.h> and <cmath>: one function per file, newlib's names (w_sqrt.cs for
                                         double, wf_sqrt.cs for float with sqrtf; s_sin.cs, sf_sin.cs; e_exp.cs)
          libstdcxx/                     the C++ headers: algorithm.cs (min, max, clamp, partition, nth_element),
                                         utility.cs (swap, pair, make_pair), limits.cs (numeric_limits), cmath.cs (the
                                         integer overloads of <cmath>)

    There is no include directory in stdlib, as in no port (rule 3a). A header with no source of its own is a file
    beside the sources that it declares.

    The structure is loose (the library is a hybrid of newlib, musl and the GCC library): close to the originals so
    that a file is found where one looks for it, not a copy of any one of them.

## 4. pbrt code and our own extensions

11. `Float`, not `double`, wherever pbrt-v4 has `Float` and in our own extensions. No branch on what `Float` is, no
    fallback to `double`: pbrt's compensated arithmetic (`DifferenceOfProducts`, `InnerProduct`, `TwoProd`, `TwoSum`)
    where precision is short. A port keeps the precision of its original.
12. What a function fills or changes is passed by pointer (`Float *pdf`), as pbrt-v4 does; `ref` only where the C++ has
    a reference (`SampledWavelengths &lambda`); a `const &` is `in`.
13. pbrt-v4's own files are where pbrt-v4 has them and keep pbrt-v4's interface, used or not. Every extension (a
    shape, a material, a medium, an integrator) is in a file of its own; tests are beside their sources.
14. Utility code is shared, as in pbrt (`util/root.cs`, `util/quad.cs`, `NextFloatUp`): no second function that does
    what one already does. Before something is written, the code base is searched for it.
15. Our own code has nothing that nothing calls. The unrolled helpers that were asked for (`Pow1` .. `Pow32`, the
    per-type overloads) and the interfaces of pbrt-v4 and of the ports stay.
16. Per-type overloads and unrolled helpers rather than generics and loops, with a generic catch-all where it helps;
    the compound assignment operators of the C++ as in-place operators; the standard dispose pattern.
17. Style: explicit types (no `var`), braces on their own lines, full names (no short aliases). No expression-bodied members (`=>`) anywhere: a method, operator, constructor, property, indexer, accessor or local function has a block body. A member short enough for one line is written `public static int max_exponent() { return 0; }`. Lambdas are not members and keep `=>`.
18. Nothing is seeded from the clock.

## 5. Rendering

19. Unbiased algorithms only. Anything that can bias a result is said, or replaced by something that does not.
    Nothing non-reciprocal.
20. Polarisation is supported by every integrator, feature and scene. A sampling technique goes into both
    `integralvolpath` and `integralbdpt`.
21. Scenes use `"string passorder" "scatter"` and the independent sampler. Every feature comes with test scenes, a
    control and its variants as separate images with labels (mode, spp, seed, time). Techniques are compared at equal
    time.

## 6. Project files, commits, checks

22. A project file changes by the lines that are needed and nothing else; its `TargetFramework` is never touched.
    Every such change is named in the commit message and in the report.
23. Every commit builds every project that builds here, goes to `master` on its own, and says exactly what was tested
    and what was not.
24. A change is checked against what was measured before it (the same scene, the same seed) and by the tests of what
    it touches. Long runs are done in the foreground in pieces.
