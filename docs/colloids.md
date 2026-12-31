# Colloid and scattering-medium presets

`"string phase" "mie"` with `"string preset"` builds the Mie tables (polarised phase matrix, albedo, spectral extinction) of particles that are not water drops in air.

Presets: `milk` (casein micelles plus fat globules in water, number ratio 4e-4), `smoke` (soot primary particles, n 1.75 + 0.45i, in air), `dust` (mineral dust, n 1.53 + 0.008i), `steam` (small water droplets in air), `tyndall` (silica spheres in water: blue scattering, as in opal-style media).

Custom: `particle_n`, `particle_k`, `host`, `rmode`, `sigma` (log-normal radius in micrometres), optional second mode `rmode2`, `sigma2`, `fraction2` (by number), plus `radii`, `wavelengthstep`. `extinction` is the extinction at 550 nm; the spectral shape and albedo come from the Mie solution.

Notes: indices are constant over the visible range (no dispersion); the host medium enters as the relative index and the size parameter in the host; soot is not an aggregate (no Rayleigh-Debye-Gans). Works in all four integrators, polarised too (the medium is the existing Mie medium).

Tests: `Colloid.Colours`, `Colloid.IntegratorsAgree`. Scenes: `scenes/colloid` (one per preset plus `control_grey`, a grey Henyey-Greenstein sphere).
