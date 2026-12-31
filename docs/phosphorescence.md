# Phosphorescence (glow in the dark)

Material `"phosphorescent"`: the fluorescent material (docs/fluorescence.md, same 3 by 3 matrices, same vector transport) with a decay in time.

Parameters: `"string phosphor"` (`zincsulfide`, `strontiumaluminate`, `calciumsulfide`, `calciumsulfideeu`; or `"string fluorophore"`, `"spectrum absorption"`, `"spectrum emission"`, `"float quantumyield"`, `"float concentration"` as for the fluorescent material), `"rgb reflectance"`, `"string decay"` (`exponential`: two lifetimes `tau`, `tau2` with `weight2`; `powerlaw`: `1 / (1 + t / tau)^alpha`), `"float charge"` (0 to 1, default 1).

Integrator option `"float afterglow"` t (seconds since the lights went off). Absent: the scene is lit and the phosphors are lit like fluorescent materials. Given: the render is of the afterglow.

* The lights give no light of their own. They are the charge: the phosphors take in what they give, as in the lit image, and give it out at charge * decay(t).
* The elastic part of a phosphor is gone. A path carries light only after a conversion at a phosphor, so the lamp, the floor and everything else lit are dark, and the afterglow is reflected by the other surfaces and lights the room.
* volpath, integralvolpath, bdpt and integralbdpt (polarised too). The four agree to 0.5% (tests `Phosphorescent.*`).
* It is refused with any fluorescent material or medium that is not a phosphor in the scene (it would glow with nothing to charge it).

Left out: the elastic reflection of the afterglow by the phosphor itself, and phosphorescent media.

Scenes: `scenes/phosphorescent`.
