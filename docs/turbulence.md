# Swiss and Jordan turbulence (`simplex_swiss`, `simplex_jordan`)

Ported from Scape, "Procedural extensions" (Giliam de Carpentier): `swissTurbulence` and `jordanTurbulence`.
The original calls a Perlin noise that returns the value and its two partial derivatives. Here the noise is any
`SimplexField` (a value with a gradient): the Simplex library noises, or any float texture (Blender, Bercon,
Cycles Voronoi, another fbm) through its texture gradient. A texture without an analytic gradient falls back to
finite differences.

* n.x is the field value, n.yz is its gradient; the running derivative sum has one component per coordinate (2 to 4).
* The per-octave "seed + i" noise plane of the original is a fixed translation of the coordinates per octave.
  `"float octaveseed"` (default 0) shifts it.
* `simplex_swiss`: `octaves`, `lacunarity` (2), `gain` (0.5), `warp` (0.15), `scale`, `bias`.
* `simplex_jordan`: the above plus `gain1` (0.8), `warp0` (0.4), `warp` (0.35), `damp0` (1), `damp` (0.8), `damp_scale` (1).
  The octave weights keep the original's quirk (1, gain1*gain, gain1*gain, gain1*gain^2, ...).
* Texture gradients are analytic by the chain rule through the field Hessian (closed form for the library noises,
  a finite difference of the gradient otherwise), so both work as bump or displacement sources.
* Scenes: `scenes/turbulence` (renders in `renders`). Tests: `Turbulence.*`.
