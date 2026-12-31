# Alligator noise (`simplex_alligator`, `"noise" "alligator"`)

Port of `alligatornoise.osl` (Houdini's alligator noise from the HDK, Side Effects Software Inc., CC BY-SA 4.0; OSL translation by Ivan Mavrov, Chaos Group 2016): `alligatorNoise3D`
and `fractalAlligatorNoise3D`, with the shader's `cellnoise` (the lookup3 hash of `oslnoise.cs`, the cell point from the vector cellnoise with the seed 0 and its weight from the
float cellnoise with the seed 1). Files: `alligatornoise.cs`, `texture_simplex.cs`. Checked against a literal C++ copy of the shader on 600 points (the noise and a fractal sum).

* The noise: the difference of the two largest weighted reverse smooth distances (weight * smoothstep(0, 1, 1 - distance), distance below 1) of the cell points of the 27 cells
  around the point; in [0, 1]. The gradient and the Hessian are in closed form (they have kinks where the two largest change places, as a Voronoi has).
* `simplex_alligator` is the shader's fractal: 0.5 * sum(amplitude * (n - 0.5)) + 0.5, then the power `attenuation`. Parameters: `start_frequency` (1), `start_offset` (a vector, 0),
  `octaves` (8), `lacunarity` (2), `gain` (0.5), `attenuation` (1), `scale` and `bias` after it. The point is the texture-space point (the mapping, as for the other simplex textures).
  `"texture tex"` gives the same fractal over any other texture instead of the alligator noise.
* `"string noise" "alligator"` on any simplex texture (swiss, jordan, fbm, curl, ...) uses the alligator noise (3 dimensions) as its field, with gradient and Hessian.

Scenes: `scenes/alligator` (renders in `renders`). Tests: `AlligatorNoise.*`.
