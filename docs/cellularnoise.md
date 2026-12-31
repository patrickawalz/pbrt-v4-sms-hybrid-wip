# Optimal-order cellular noise (Jonchier, Derouet-Jourdan, Salvati, JCGT 8(1), 2019), 2D, 3D and 4D

The code of the paper (`cellular_noise.cpp`, `optimal_order_by_sort.py`, Apache 2.0, OLM Digital Inc.) in C#, as close to the C++ as the language allows. The paper's C++ is 2D only;
3D and 4D are the generalization the paper describes (a 2^D-tree in place of the quadtree, the tables of the script for the dimension).

| file | what |
|---|---|
| `cellular_noise_common.cs` | program parameters (SPLIT_PROBABILITY 0.5, MAX_DEPTH 3), Vec structs, random functions, arg_min and traversal_id_2/3/4 |
| `optimal_orders_2d.cs`, `_3d.cs`, `_4d.cs` | the tables, written by the script (below): neighbors 20 / 116 / 608, orders 8 / 48 / 384, depth orders, lower bounds |
| `cellular_noise_2d.cs`, `_3d.cs`, `_4d.cs` | `cellular_noise_opti` and `cellular_noise_multi_opti` (evaluate_distance, get_square_from_sample, get_upper_level_square, depth_traversal) |
| `cellular_noise_2d_derivative.cs`, `_3d_`, `_4d_` | the same functions with the closest feature point kept; gradient (unit vector to the query) and Hessian ((I - u u^T) / d) |
| `cellular_noise_field.cs` | the field of the simplex operators: `"noise" "jonchier"`, `"integer dimensions" 2|3|4`, `"bool multilevel"` |

The tables: `optimal_order_by_sort.py` with only its output changed from C++ to C# (struct, arrays, `float*`, `1.0f`) and `np.product` to `np.prod`, the dimension from its argument.
Its unchanged C++ output for 2D is identical to the shipped `optimal_orders_2d.h`.

What differs from the C++, all forced by the generalization or the language:
* 4D and the levels of 3D take more seeds than the paper's three primes: PRIME_4 = 19349663 and PRIME_5 = 83492791 are added (the others are the paper's).
* The break in depth_traversal (`else if (i>1)` in 2D) is `i >= 2^(D-1)`, which is `i>1` for 2D: the first face of children is the half of them.
* `generateVecNf` takes the numbers in the order x, y, z, w (the C++ leaves the order of evaluation of the arguments open).
* The unsigned arithmetic of generateFloat wraps at 2^32 as in the C++.

Tests `CellularNoise.*`: the optimal traversal equals the distance to the closest of all points of the grid (brute force, uniform and multi-level, 2D 2000, 3D 800 and 4D 40 queries), the tables, and the derivatives
against differences (worst gradient 1e-4, Hessian 1e-4). Scenes: `scenes/cellular`.

## Distance metrics (Blender and Bercon)

`cellular_noise_metric.cs` (and `cellular_noise_metric_derivative.cs` for the derivatives) is the code of `cellular_noise_Nd.cs` with the metric as a parameter, `CellularMetric`:
euclidean, squared (Bercon `square`), manhattan, chebychev, minkowski with an exponent (Blender's; Bercon's `minkowskihalf` is the exponent 1/2 and `minkowskifour` the exponent 4).
Use: `"noise" "jonchier" "string metric" "manhattan"` (and `"float exponent"` for `minkowski`). Functions: `cellular_noise_opti_metric`, `cellular_noise_multi_opti_metric` and
`..._metric_derivative` (2D, 3D, 4D overloads).

* The break thresholds and the skipped square roots are Chebyshev distances, which no metric here is below (for `squared` they are squared), so the traversal stays exact.
* The Euclidean tables hold the neighbors that can be closest for the Euclidean, squared, Chebychev and Minkowski of exponent 2 or more. Manhattan and Minkowski of an exponent below 2 can
  have the closest point farther away, so they use a larger neighborhood (the cells whose gaps to the own cell add up to less than the dimension): `optimal_orders_3d_l1.cs`
  (170 neighbors) and `optimal_orders_4d_l1.cs` (1472), from `optimal_order_by_sort_l1.py` (the paper's script with that neighborhood, the lower bounds for any distance along an axis, and `_l1` names).
  The 2D neighborhood is the same for every metric (the script gives identical tables).
* An exponent below 1 can in theory need cells beyond even that neighborhood (as Blender's and Bercon's 3-cell windows also miss); in the tests 0 of 500 points differed from the closest of a larger window.
* Gradient and Hessian: Euclidean `u`, `(I - u u^T)/d`; squared `2e`, `2I`; Manhattan the signs, 0; Chebychev the sign of the largest component, 0;
  Minkowski `S^(1/p-1) a` with `a = sign(e)|e|^(p-1)` and `(1-p) S^(1/p-2) a a^T + (p-1) S^(1/p-1) diag(|e|^(p-2))`. (Exponents below 2 have a Hessian that is not bounded at an offset of 0.)

Tests: `TheMetricsFindTheClosestPointOfAll` (every metric, 2D to 4D, uniform and multi-level, against all points of a window) and `TheMetricDerivativesAreTheDerivativesOfTheDistance` (7864 comparisons).

## Smooth F1 (Blender's smoothness, parameter h)

Files: `cellular_noise_smooth_common.cs` (`smooth_step`, `smooth_blend`, `smooth_blend_derivative`), `cellular_noise_smooth_2d.cs`, `_3d.cs`, `_4d.cs` (values) and `cellular_noise_smooth_2d_derivative.cs`, `_3d_`, `_4d_` (gradient and Hessian).
Functions: `cellular_noise_opti_smooth(q, metric, smoothness)`, `cellular_noise_multi_opti_smooth(...)` and `..._smooth_derivative(q, metric, smoothness, out gradient, float* hessian)`.
They are the metric versions with the minimum replaced by the blend of Blender's `voronoi_smooth_f1`, point after point, nearest point first:

    t = 0.5 + 0.5 (d_smooth - d) / h,   w = smoothstep(t),   d_smooth += w (d - d_smooth) - h w (1 - w)

The first point is taken as it is (`h` = -1 before it in `smooth_blend`). `smoothness` is the h of Blender's code (node value / 2, clamped to 0..0.5); in the scene file `"float smoothness"` takes the node value 0..1 and halves it. With 0 the plain metric noise is evaluated. All metrics are available.

* The closest distance F1 comes from the optimal traversal of the paper. The blend is then taken over every point closer than F1 + h (a point with d >= d_smooth + h has w = 0, and d_smooth never exceeds F1). Those points are collected from the cells of the unit grid, or from the leaves of the quad-tree of the multi-level grid (the same hashes and positions as the paper's code), whose box is closer than F1 + h; at most 1024 nearest are kept. The paper's neighbour tables only reach the closest point, so they are not used for the blend (they cut points off and gave blocky edges on the multi-level grid).
* The blend nearest first is the same for every query, so the value does not depend on a visiting order and is continuous (largest change per unit step 1.0 on both 2D grids). A blend in the order of the loops, as Blender has it (and as a one-pass version over the grid gives), steps at the borders of the cells (largest change 33 in the same scan, up to 0.056 away from the nearest-first value at h = 0.5), which is why that version was dropped.
* The test compares with the recurrence over a large window, nearest first: identical.
* The multi-level grid has many points close together in its small cells, so the smooth distance there goes far below F1 (scene 28 at smoothness 0.7; scene 24 at 0.2). That is the blend itself, as in Blender where a dense point set does the same.
* Derivatives: the blend is differentiated point by point (forward mode, state of value, gradient, Hessian), with the gradient and Hessian of each distance from `metric_gradient_hessian`. The test compares with finite differences: 4072 points, worst gradient 1.6e-4, Hessian 3.3e-2 relative (all metrics but the Minkowski exponents below 1, whose gradient is unbounded near a point; 2D to 4D, both grids).
* Scenes 20 to 28 in `scenes/cellular` (19 is the control, smoothness 0).
