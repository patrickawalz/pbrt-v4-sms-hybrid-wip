# Tools of the cohesion work (docs/cohesion.md)

* `stdstub.py`: `System.Math`/`MathF` calls to the `std` stub.
* `memberstofree.py errors.txt root '{"Norm":"Length",...}'`: rewrites member calls (`v.Norm()`, `a.Dot(b)`) to pbrt's free
  functions at the places a build lists as CS1061 after the type was renamed to `Vector3<double>`.
* `tofloat.py file.cs ...`: a file from `double` to `Float` (types, literals, `Math.PI`, `Vector3<double>` to `Vector3f`).
  Build and run the tests of the feature before and after; see "The pass on Float" in docs/cohesion.md for what to look at.
* `doubleinventory.py file ...`: the functions of a ported pbrt-v4 file that use `double`, and whether pbrt-v4 has them.
  Expects pbrt-v4 at `/home/claude/pbrt-v4-ref` and this repository at `/home/claude/pbrt-v4-sms-hybrid-wip` (edit the two paths).
