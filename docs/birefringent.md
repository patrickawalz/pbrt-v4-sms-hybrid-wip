# Birefringence: `birefringentplate` and `birefringentcrystal`

Files: `src/pbrt/birefringent.cs` (the interface solver and the indices), `birefringent_plate.cs`, `birefringent_crystal.cs`, tests in `birefringent_test.cs` (suite `Birefringent`), scenes in `scenes/birefringent`.

## What is solved

A uniaxial crystal (indices `no`, `ne`, optic axis `a`) has two waves for every tangential wave vector:

* ordinary: index `no`, the field `E` along `K x a`, the ray along `K`;
* extraordinary: `1/n^2 = cos^2(t)/no^2 + sin^2(t)/ne^2` with `t` the angle of `K` to the axis, `D` in the plane of `K` and `a`, `E = eps^-1 D`, and the ray along the Poynting vector `S = E x H` (the walk-off: `tan(t_S) = (no^2/ne^2) tan(t_K)`).

`UniaxialInterface` solves the boundary conditions at a plane face (tangential `E` and `H` continuous, tangential `K` conserved) as a 4 x 4 complex system, for the light from the isotropic side (the reflected s and p, the two transmitted modes) and from the crystal side on either mode (the reflections into both modes, the transmitted s and p). The waves are normalised to unit normal flux, so `|amplitude|^2` is a power share. Evanescent waves get a complex `kz`. The tests check the Sellmeier indices against the literature, Snell for the ordinary wave, the walk-off ratio, the ray to wave vector inverse, energy conservation on 200 random crystals and axes from both sides, the isotropic limit (equal to Fresnel), `4n/(1+n)^2` at normal incidence, and the mode conversion of a total reflection.

## `birefringentplate` (a thin plate, coherent)

The light goes straight through, like pbrt's thin dielectric. The plate acts on the Stokes vector with one exact Mueller matrix per wavelength, from the Jones matrix `T_out . diag(e^{i phi_o} a_o, e^{i phi_e} a_e) . T_in`: the refraction into the two modes at the angle of the light and the direction of the axis, the phase `phi = 2 pi Re(kz) d / lambda` of each mode, the absorption along its ray, and the refraction out through the other face. So the retardance, its change with the angle and with the axis, the fast axis, the Fresnel losses of each mode and the conversion of s into p by a tilted axis are all in it. The light that goes back and forth between the faces is added as an intensity (incoherent), per arriving polarisation, with the exact mode-to-mode power matrices of both faces, so the plate with no absorption keeps all the light (test `PlateLossless`, to 0.4% up to grazing angles).

Tests: the retardance `2 pi (ne - no) d / lambda` at four wavelengths, the isotropic plate equal to a plain slab (`2n/(n^2+1)`), energy for random plates, axes and angles from both sides and both transports.

## `birefringentcrystal` (a solid)

The mesh that carries the material is the crystal (closed, normals out). At every hit the path chooses, with probability proportional to its power, one of: the reflection, or the transmission into the ordinary or the extraordinary mode (from outside); the reflections into the two modes or the transmission out (from inside). The path continues along the Poynting vector of the chosen wave, so the extraordinary ray walks off and an object seen through a calcite block is doubled. The polarisation is the exact Mueller matrix of the Jones matrix of the choice. A dielectric block of both faces parallel gives back the direction of the ray (test `CrystalBlockRestoresTheDirection`, for both modes).

Radiance carries the factor `det(dSxy/dkt on A) / det(dSxy/dkt on B)` for the light that goes from A to B (`1/n^2` for an isotropic medium, numeric for the extraordinary wave); importance carries none.

The crystal is dispersive (the primary wavelength decides the directions, the others are terminated as for a dielectric).

### Limits (honest ones)

* A ray inside the crystal has the direction of its Poynting vector, and one direction is that of an ordinary and of an extraordinary ray. pbrt's `Ray` has no mode field, so the BxDF keeps, per thread, the last 32 directions it gave to rays sent into the crystal with their modes, and finds the mode of a ray that arrives from inside by its direction. The camera paths, light paths, bdpt connections and mlt mutations all go through the surfaces in order, so this holds. A ray that starts inside the crystal gets the ordinary mode.
* No absorption in the solid (a ray inside has no length): a dichroic crystal is the plate.
* The surface is a plane face at each hit (the tangent frame of the hit): the axis of a mesh is in its tangent frame, use `"vector3 axis"` (a direction in the scene) for a block.
* The first-order reflections and the walk-off are exact; there is no interference inside the solid (a solid is thick).

## Parameters

| name | meaning |
|---|---|
| `"string preset"` | `calcite`, `quartz`, `sapphire`, `mgf2`, `rutile` (Sellmeier laws) |
| `"float ordinaryeta"`, `"float extraordinaryeta"` (any index spectrum, `ordinarycauchy`, ...) | replace the preset |
| `"float delta"` | extraordinary = ordinary + delta (a film) |
| `"float axisazimuth"`, `"float axisinclination"` | axis in the surface frame (degrees, from `dpdu`, from the tangent plane) |
| `"vector3 axis"` | axis in the scene |
| `"float outside"` | index of the medium around (1) |
| `"float thickness"` (plate, mm) | the plate |
| `"float absorptionordinary"`, `"float absorptionextraordinary"` (plate, 1/mm) | dichroic absorption |

## Scenes (`scenes/birefringent`)

* `birefringent_quartz_sweep`: quartz plates of 0.02 to 0.30 mm at 45 degrees between crossed polarisers, the interference colours of the Michel-Levy chart.
* `birefringent_axis_angle`: a 0.06 mm plate with its axis at 0 to 135 degrees, the brightness goes as `sin^2(2 angle)`.
* `birefringent_calcite_double`: a calcite block over a checkerboard, every edge doubled.
* `birefringent_calcite_extraordinary`, `birefringent_calcite_ordinary`: the same through a polariser, one image each.
