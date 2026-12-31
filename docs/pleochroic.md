# Pleochroic crystals

`MakeNamedMedium` with `"string type" "homogeneous" "string pleochroic" "true"` gives a medium whose absorption depends on the polarisation of the light and so on the direction it travels through the crystal (alexandrite, tourmaline, cordierite).

Parameters: `sigma_a_x`, `sigma_a_y`, `sigma_a_z` (absorption spectra along the three principal axes), `axis_x` and `axis_z` (the crystal axes; orthonormalised), plus the usual `sigma_s`, `scale`.

## Model
- Absorption of polarisation e is a(e) = sum over i of sigma_a,i (e . axis_i)^2.
- For light travelling along d the two modes are the eigenvalues (larger and smaller) of that form restricted to the plane across d (`PleochroicData.Modes`).
- The unpolarised transmittance is the mean of the two exponentials. Each straight segment is given one mode, chosen by a hash of the direction and of the line's offset (`UpperMode`), an even split, so the walk is an ordinary absorbing medium and every integrator (volpath, integralvolpath, bdpt, integralbdpt, polarised or not) handles it unbiased in the mean.
- The majorant is the larger mode; the medium is not treated as uniform, so a line whose mode flips at a rounding step still has a valid null coefficient.

## Limits
- Modes of different segments are independent (a mode-averaging approximation).
- The polarisation left in the light by the dichroic absorption is not tracked; polarised paths carry the Stokes vector as through a grey medium.
- Double refraction is not included; put the stone inside a `birefringentcrystal` boundary for that.
- The alexandrite spectra in `scenes/pleochroic` are invented curves, not measured data.

## Scenes and tests
`scenes/pleochroic`: alexandrite in daylight turned about z, y and x, 2700 K incandescent, with an isotropic-absorption control for each light.
Tests: `Pleochroic.Modes`, `Pleochroic.ModeSplit`, `Pleochroic.IntegratorsAgree`.
