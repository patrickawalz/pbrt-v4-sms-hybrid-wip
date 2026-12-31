# Simplex noise textures

A port of Simplex.h (Simon Geilfus, Cinder, BSD licence) as textures of Magi, with the gradient of each texture in closed form.

Source: `simplexnoise.cs` (the noises and their tables), `simplexfield.cs` (the sums, over any texture), `texture_simplex.cs` (the textures), tests in `texture_simplex_test.cs`, scenes in `scenes/simplex`.

## Textures

| Name | Library function |
| --- | --- |
| `simplex_noise` | `noise`, `ridgedNoise`, `dnoise`, `flowNoise`, `worleyNoise` (hard and smooth), 1D to 4D |
| `simplex_fbm` | `fBm`, `dfBm` (with `"string output" "dx"` ...), `worleyfBm` (with `"string noise" "worley"`) |
| `simplex_ridgedmf` | `ridgedMF` |
| `simplex_iqfbm` | `iqfBm` |
| `simplex_iqmatfbm` | `iqMatfBm` |
| `simplex_curl` | `curlNoise` 2D and 3D, plain, flow and fbm forms; float (`component` x, y, z, length) and spectrum (a signed colour of the three components: the `offset` of `distort`) |

## Operators over any texture

Every sum takes `"texture tex"`: any float texture is the function the sum is of (Blender, Bercon, another simplex texture, an image, ...). It is looked up at the point q of the sum and at the points of its octaves (frequency times q). `"string space" "uv"` makes q the uv. `"texture x"`, `"texture y"`, `"texture z"`, `"texture w"` give a coordinate from a texture (domain warp, 4D w).

The derivatives are exact through all of it: the sums apply the chain rule to the gradient of the field; the iq sums, dfBm and the curl need the Hessian of the field, which the noises have in closed form (value, gradient and Hessian of the corner sum) and any other texture has by differences of its own gradient.

## Where the port follows the library to the letter

- `iqfBm` of the library adds `d.y` to both `dx` and `dy` (2D), and in 3D uses the derivative of the octave alone for its third term. Kept by default; `"bool corrected" true` takes each sum from its own derivative.
- `dnoise` of 4D has value scale 27 and derivative scale 28.
- `dfBm` sums the raw derivatives, without the frequency factor that the derivative of the sum has; the texture's own gradient is that of what it returns.
- The Worley feature points of the library are on the diagonal (the same noise value in every coordinate); the smooth Worley has a jump of about 0.02 where its window of cells changes at integers.
- 4D is the library's noise only; a texture child has 3 dimensions (2 in uv).

## Bounds

`MinValue`/`MaxValue` are rigorous (corner sums of the noise, interval sums of the octaves). The curl of a texture child has unknown bounds from the child, so they come from its gradient: infinite when the child's gradient bound is not known.

## Verification

The C++ library compiled on its own gives values at eight points for every function (1D to 4D noise, derivatives, flow, both Worleys, fBm, ridged, iq, curl in its three forms and a seeded permutation); the port matches all of them (`SimplexTexture.TheNoisesAndSumsAreTheLibrarys`, `ASeedMakesTheLibrarysPermutation`). Gradients and Hessians are checked against differences for every noise and dimension, and the texture derivatives of every sum, over noise and over other textures in a transformed space.
