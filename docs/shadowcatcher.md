# Shadow catcher and holdout (branch pbr-shadow)

Port of the shadow catcher and holdout material flags of SuperLuxCore (`pathtracer.cpp`, `bsdf.cpp`), for `volpath`, `integralvolpath`, `bdpt` and `integralbdpt`, polarised or not.

## Material parameters (any material)

| parameter | meaning |
|---|---|
| `"bool shadowcatcher" true` | where the light that is sampled at the first hit is seen, the surface is transparent (alpha 0, no colour); where it is blocked, the surface is opaque and has the colour of the light that reaches it indirectly (the shadow) |
| `"bool shadowcatcheronlyinfinitelights" true` | the light is chosen among the infinite lights only; the shadows of the other lights are not caught |
| `"bool holdout" true` | the surface is transparent (alpha 0, no colour) at the first hit, whatever the light does |

Put `"string aovs" ["alpha"]` on the film: the file then also has the standard channel `A`. The colour is premultiplied by alpha, so the composite over a background is `RGB + (1 - A) * background`: with a catcher or holdout in the scene (or `"bool premultiplyalpha" true` on the film) the sky that the camera sees, which has alpha 0, is not in the colour of the file (it is a transparent background). The viewer puts the Photoshop check (8 pixel squares, white and light grey) behind it; `src/controls/TransparencyCheckerboard.cs` is that control.

## Definition (path tracers, as SuperLuxCore)

At a catcher vertex one light is chosen and one shadow ray is traced, but the light is never added. If the ray is blocked the surface scatters as usual. If it is not blocked the path goes straight through the surface (the specular transmission, weight 1), and at the first vertex the sample has alpha 0. A light that gives nothing to the surface counts as seen. A light that the path then finds by scattering at a catcher has the weight 1 (the catcher never takes it by next event estimation). The catcher acts at the first surface hit of the camera path only; at any later vertex it is an ordinary material (an object reflects the floor as it does without the catcher), so all four integrators give the same picture.

Property of this definition: the alpha of a shadow is the probability of choosing the light that is blocked, not the ratio of the blocked light to the total. A sun shadow lit by sky gets the alpha of the sun's pick probability. The catcher chooses its light by power in all four integrators (whichever light sampler the path has), so they agree; the colour of the shadow is right either way.

## bdpt and integralbdpt

The bidirectional integrators have no single light sample per vertex, so they use a defined equivalent:

* at the first camera vertex, if it is a catcher, one light is chosen by the integrator's light sampler and one shadow ray is traced; if the light is seen the sample is transparent and no strategy is run;
* if it is blocked, the strategies run, restricted to the unidirectional set (s <= 1, t >= 2; no light tracing), and the connection of one light vertex to the catcher (s = 1, t = 2) is off, so the weight of the hit of a light is 1 as in the path tracers;
* a holdout makes any camera path transparent at the first vertex, and the scene is unidirectional too;
* the catcher at a vertex that is not the first is an ordinary material, as in the path tracers: same alpha and colour everywhere, the sphere included, with the same light sampler (the test `ShadowCatcher.TheIntegratorsAgree`).

All estimators are unbiased for their definition. `mlt` and `jrlt` have no catcher support.

## Tests

`ShadowCatcher.*` (`shadowcatcher_test.cs`): opaque without catcher; transparent and colourless where the light is seen, in the four integrators; the four integrators agree (polarised too); the infinite lights only; holdout.

## Scenes

`scenes/shadowcatcher`: `control_opaque` (no catcher), `catcher_floor` (volpath), `catcher_floor_iv` (integralvolpath), `catcher_floor_bdpt`, `catcher_onlyinfinite`, `catcher_holdout`.
