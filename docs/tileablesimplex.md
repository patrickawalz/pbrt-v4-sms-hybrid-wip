# Tiling simplex noise (`tileablesimplex`, `tileablesimplexb`)

`"string noise" "tileablesimplex"` or `"tileablesimplexb"` on any `simplex_*` texture (`simplex_noise`, `simplex_fbm`, `simplex_swiss`, the curl, ...), 2 or 3 dimensions.
Every operator texture works over them, with analytic first and second derivatives.

## tileablesimplex: psrdnoise as published
Port of psrdnoise by Stefan Gustavson and Ian McEwan (MIT; "Tiling simplex noise and flow noise in two and three dimensions", JCGT 2022): `psrddnoise2.glsl`,
`psrddnoise3.glsl`, `mpsrdnoise2.glsl`. File: `psrdnoise.cs`. Checked against a literal C++ copy of the GLSL on 1800 points (every option, with periods and rotation).

* Parameters: `periodx`, `periody`, `periodz` (0 or less: no wrap on that axis), `angle` (the rotation of the gradients, radians, the swirl of flow noise).
  2D: any integer period in x, any even integer period in y. 3D: any integer periods up to 289.
* `"bool half"` (2D): the hash of mpsrdnoise2. `"bool fastrotation"` (3D): the faster gradient rotation. `"bool perlingrid"` (3D): Perlin's rotated grid, periods in multiples
  of 3 (a corner on the edge of a period is rarely wrapped to the wrong side, as in the original: float corners of that grid are not exact).
* The value, gradient and Hessian are the GLSL's. One slip of the published `psrddnoise3.glsl`: its diagonal second derivatives have the factor 35.0 where everything else
  has 39.5 (differences of the gradient show 39.5). The Hessian here has the 39.5; the 35.0 is kept only behind a flag for the test against the GLSL.
* Octaves of `simplex_fbm` and the other sums tile with the same period when the lacunarity is an integer.

## tileablesimplexb: the library's classic noise on the same grid
The classic simplex noise of the library (its permutation table, the gradient families and the radial decay (r - |x|^2)^4) on the axis-aligned grid of psrdnoise, which makes it
tile in the same way. `"string gradients"`: `perlin` (default), `table` (the table of dnoise) or `rotated` (with `angle`). `seed` makes the library's permutation of that seed.
The hash is of the wrapped corner, so the pattern repeats after 256 cells. The decay radius is 0.8 in 2D and 0.5 in 3D, where the kernel of a corner ends inside its
simplex and the noise is continuous (the 0.6 of the classic 3D noise leaves small jumps at the faces; the gradient test showed them). The value is scaled to [-1, 1].

Scenes: `scenes/tileablesimplex` (renders in `renders`). Tests: `PsrdNoise.*`.
