# Drops and ice crystals: rainbows, fogbows, glories and halos

Two homogeneous-medium phase options, both polarised and both through the existing `AtmospherePhase` (every integrator that handles the clouds and aerosols: volpath, integralvolpath, bdpt, integralbdpt).

## Water drops: `"string phase" "mie"`

```
MakeNamedMedium "rain" "string type" "homogeneous" "string phase" "mie" "float reff" 100 "float veff" 0.02 "float extinction" 0.02
```

Lorenz-Mie scattering of the size distribution (gamma of Hansen and Travis, or `"string distribution" "lognormal"` with `rmode`, `sigma`) with the refractive index of water of `WaterData`, tabulated for 360 to 830 nm. The spectrum of the extinction (1 per scene unit at 550 nm times `extinction`) and of the albedo come from the same solution. Parameters: `reff` (micrometres), `veff`, `radii` (the drops of the integral, 300), `wavelengthstep` (nm; 10 for drops above 50 micrometres, 20 below), `angles` (`fine`: 0.05 degrees across 125 to 150 and 0.1 across 164 to 180 for the bows and the glory; `default` otherwise). The tables are written to the temporary directory the first time (seconds for fogs, about a minute for a shower) and read afterwards.

| reff | what it shows |
| --- | --- |
| 8 to 10 micrometres | the glory (backscatter rings) |
| 15 to 50 | the fogbow: wide, nearly white, strongly polarised |
| 100 to 1000 | the rainbow: primary near 138 degrees of scattering (42 from the antisolar point), secondary near 129, the dark band between them, the supernumerary arcs |

Left out: drops that are not spheres (the bow of drops over a millimetre moves and its supernumerary arcs fade) and a mixture of two distributions.

## Ice crystals: `"string phase" "ice"`

```
MakeNamedMedium "cirrus" "string type" "homogeneous" "string phase" "ice" "float extinction" 0.02 "float aspect" 1
```

Hexagonal prisms of random orientation by geometric optics: every ray is split at every face into reflection and refraction (nine faces deep), with Fresnel Mueller matrices (total internal reflection with its phase), the dispersion of the index of ice, and the Stokes frame turned between faces. The 22 degree halo (red inside, blue outside) and the 46 degree halo come out of the rays; the diffraction at the crystal is a Gaussian blur of the angle (`diffraction`, 0.3 degrees). Parameters: `aspect` (length over the diameter of the circle about the hexagon; 0.2 plates, 3 columns), `orientations` (1000000), `wavelengthstep` (20).

Left out: the Airy rings of the diffraction (a Gaussian instead), absorption in the ice, and the P22 and P44 elements that differ from P11 and P33 for crystals (the sphere form of the matrix takes the mean).

### Oriented crystals: `"string orientation" "plate"` (also `"column"`, `"parry"`)

```
MakeNamedMedium "cirrus" "string type" "homogeneous" "string phase" "ice" "string orientation" "plate" "vector3 sun" [0 0.866 0.5] "float aspect" 0.3 "float extinction" 0.02
```

Plates with the axis vertical (sun dogs, the parhelic circle and the 46 degree parhelia), columns with the axis horizontal (the tangent arcs) and Parry columns (a pair of side faces horizontal: the Parry arcs), each with a Gaussian tilt of the axis (`tilt`, degrees) and a random azimuth. The sunlight that they scatter depends on two directions together, and a table over both is not within what the start of a render can pay. The table here is for the sunlight alone: `vector3 sun` is the direction toward the sun (the `from` of the `distant` light minus its `to`), and the table is the scattering of that light by the crystals into every direction (180 by 180 cells of one degree, folded about the plane of the sun and the zenith, 13 wavelengths, `orientedorientations` 2000000 crystals each). A phase function with the sun as one of its two directions (the next event estimate of the sun, the light subpath of the sun in bdpt) takes the value and the Mueller matrix of the table; for all other pairs of directions (the scattered light that scatters again, the sky) it is the phase function of the same crystals in random orientation, which also gives the direction that the camera path samples.

Left out: a second light in another direction than `sun` (it makes the halos of random orientation only), and mixtures of orientations in one medium (use two media); the sun straight overhead has no azimuth and is refused.

## Scenes

`scenes/mie`: `rainbow`, `fogbow`, `glory`, `halo`, each with a `_control`, and `sundogs_plate`, `sundogs_column`, `sundogs_parry` with `sundogs_random` as their control (the same sun and the crystals of random orientation) of the same extinction and a Henyey-Greenstein phase function.

## Tests

`MieMedium.Bows` (the bows near 139 and 127 degrees of scattering at 100 micrometres, red nearer to the antisolar point than blue, backscatter peak of small drops), `MieMedium.CacheRoundTrip`, `MieMedium.Halo` (22 degree halo at 21.9, red edge inside the blue, 46 degree halo), `MieMedium.SunDogs` (the sunlight through plates is far brighter along the circle at the height of the sun than off it, and the table is normalised), `MieMedium.IntegratorsAgree` (four integrators, polarised too, drops, ice of random orientation and oriented plates).
