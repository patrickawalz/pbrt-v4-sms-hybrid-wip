// stdlib/std.cs
// pbrt:   std::sqrt(x)      Magi: std.sqrt(x)
//
// The layout is that of a C library: libm/ has <cmath> with a file per function (sqrt.cs has std::sqrt and its C form
// sqrtf, for the ports whose originals call that), algorithm/ has <algorithm>, limits/ has <limits>. Every function has
// float and double overloads (plus int and long where C++ has them), so call sites are line for line those of the C++
// whatever the Float alias is.
//
// A shared source project (stdlib.shproj): every project that uses the stub compiles these files. The class is public in
// the assembly that the others get it from (pbrt_lib) and in a program that stands alone; a library that pbrt_lib itself
// references defines STDLIB_INTERNAL, so that there is one public `std` for the projects that reference both. The other
// files declare the class with no accessibility of their own and take this one.

// The functions of the library can be called bare, as C calls them (sqrtf(x), pow(x, y)), in every project that
// imports stdlib: std::sqrt(x) of C++ is still std.sqrt(x).
global using static std;

#if STDLIB_INTERNAL
internal static partial class std
#else
public static partial class std
#endif
{
}
