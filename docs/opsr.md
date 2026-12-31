# Optimised path space regularisation (OPSR)

Port of Weier, Droske, Hanika, Weidlich, Vorba, "Optimised Path Space Regularisation", EGSR 2021, from the Mitsuba 2 reference (`get_roughening_opsr` and the learnt tables `*_learnt`).

## Bias

OPSR is biased by design. It trades a small, smooth bias for a large drop in the variance of caustics and other paths that are hard to sample (light, then specular or glossy, then diffuse). The bias is the loss of the sharpest part of those paths; it is small for the learnt settings and `low` is the safest.
The consistent variant (`opsrconsistent`) shrinks the bandwidth as `h_n = h_0 n^-lambda` with the sample number n, which makes the estimator consistent (the bias goes to zero), at the price of less variance reduction as n grows. The paper requires lambda in (0, 1/d); the option accepts [0, 0.5).

## Options (integrator parameters)

| Parameter | Meaning |
|---|---|
| `"string opsr"` | `none` (default), `low`, `moderate`, `strong`, `aggressive`: the learnt table set (beta 0.001, 0.05, 0.5, 4) |
| `"bool opsrall"` | Regularise the whole vertex with the BSDF, not only the next event estimate (the `regularise_all` of the reference) |
| `"float opsrconsistent"` | lambda of the shrinking bandwidth; 0 (default) is the fixed bandwidth |

Works in `volpath` and `integralvolpath`, polarised or not. It is rejected (error at start) in combination with `regularize`, `nnee`, `snee`, `omvnee`, `sms`, `specularnee`, `proxytracing`, `mnee`, a `version` other than `mis`, and in any other integrator.

## How it works

At each non delta surface vertex the roughness of the path so far is accumulated (Equation 11): `g = 1 - (1 - alpha_last) * prod(1 - gamma alpha_i)`. gamma comes from a learnt table indexed by the path type, the roughness of each vertex quantised to four levels, `min(floor((2^sqrt(alpha) - 1) 5), 3)`. Tables exist for 2 to 5 vertices. Longer paths use the recursion of Equation 14 with a virtual roughness for the first vertex of every further chunk (the learnt version of the reference, which uses the raw roughness of that vertex).

The vertex is regularised only for the light connection: the next event estimate uses the BSDF with the accumulated roughness, and one sample of that BSDF finds emitters by hitting them, MIS weighted against the next event estimate. The path itself continues with the original BSDF sample, and emission found by that continuation is not counted at a regularised vertex (the probe has already counted it). Where the accumulated roughness equals the roughness of the vertex (direct light, diffuse) nothing changes and the usual flow is used.

Delta vertices are not roughened. Medium vertices are skipped. Layered BxDFs keep two roughnesses, one per layer, accumulated independently; the coat is roughened, a diffuse base is not.

## Materials covered

Conductor, dielectric, multiscatter conductor and dielectric, coated diffuse, coated conductor, multiscatter coated diffuse; distributions Trowbridge-Reitz, Beckmann, Student-T. Diffuse BxDFs count as roughness 1. Other BxDFs count as smooth and are left alone. Subsurface materials and fluorescent vertices use the normal flow.

## Differences from `regularize`

`regularize` clamps the roughness of every vertex after a non specular bounce to a fixed value (`alpha < 0.3` becomes `clamp(2 alpha, 0.1, 0.3)`), changing the path itself. OPSR changes only the last vertex of the light connection, with a roughness learnt per path type to minimise the error of the image, and keeps the camera side of the path as sampled.

## Not covered: bidirectional integrators

The paper defines OPSR for forward path tracing only. `bdpt` and `integralbdpt` report an error when `opsr` is set. A bidirectional version needs a regularised connection weight consistent with the MIS over all strategies; the paper gives no such derivation, so none is guessed here.

## Scenes

`scenes/opsr`: a polished silver sphere and a small sphere light over a diffuse floor (the caustic case). `opsr_control`, `opsr_low`, `opsr_moderate`, `opsr_strong`, `opsr_aggressive` at 64 spp, `opsr_reference` at 4096 spp.
