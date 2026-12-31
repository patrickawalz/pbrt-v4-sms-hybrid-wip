# cycles_voronoi

The Voronoi texture of Blender's Cycles (`intern/cycles/kernel/svm/voronoi.h` with the hashes of `intern/cycles/util/hash.h`, Apache-2.0, Blender Foundation), ported as written: 1D to 4D, F1, F2, smooth F1 (5-wide window, smoothstep blend with the `h(1-h)` correction), distance to edge, n-sphere radius, the four metrics, and the fractal wrapper (detail, roughness, lacunarity, fractional detail, normalize). The integer hashes are the originals (PCG for 2D to 4D, Jenkins lookup3 on the float bits for 1D).

Every output has its gradient by the coordinate in closed form (`cyclesvoronoi.cs`): the gradient of the distance to the chosen point (per metric), the step-by-step derivative of the smooth blend for distance, colour and position, the unit vector across the edge, and the chain rule through the octaves, the fractional octave and the normalisation. The gradient goes through the mapping and through any texture that supplies a coordinate.

    Texture "v" "float" "cycles_voronoi" "string feature" "smooth_f1" "float scale" 5
    Texture "c" "spectrum" "cycles_voronoi" "string output" "color"

Parameters: `dimensions` (3), `feature` (f1, f2, smooth_f1, distance_to_edge, n_sphere_radius), `metric` (euclidean, manhattan, chebychev, minkowski), `scale` (5), `detail` (0), `roughness` (0.5), `lacunarity` (2), `smoothness` (1; the node halves and clamps it to 0..0.5), `exponent` (0.5), `randomness` (1), `normalize` (false), `output` (float: distance, radius, w, positionx/y/z, red/green/blue; colour: color, position), `space` (point or uv), and `texture x`, `y`, `z`, `w` for coordinates from any float texture. The result is itself a float texture, so any operator texture (simplex_fbm, distort, scale, Blender or Bercon textures) takes it as its input.

Tests (`texture_cycles_voronoi_test.cs`): 1792 values from Blender's own `voronoi.h` and `hash.h` compiled unchanged (1D to 4D, every feature and metric, fractal, fractional detail, normalize), finite-difference checks of every gradient, and the gradient through a coordinate texture. Scenes and labelled renders are in `scenes/cyclesvoronoi`.
