# Statistical denoisers (StatMC 2024, StatER 2025) and OIDN + StatER

Source: `src/pbrt/denoise/`. Ported from the authors' CUDA code (Sakai et al.).

## Input
- Every EXR render writes the per-pixel moments of the samples (`stat_moments`, layers `statmoments.*`), float32, identity and Box-Cox 0.25 by default ("float statlambdas" to change, "bool statmoments" false to turn off). With the albedo and normal layers (also default) nothing else is needed.
- Use a box pixel filter of radius 0.5 so the samples of a pixel stay in the pixel. Splats (bdpt light tracing) add to the film mean but not to the moments.
- A 1080p frame costs about 360 MB of moments.

## Use
- Magiview 3, Denoise window, Method: Open Image Denoise / StatER / StatMC / Open Image Denoise + StatER.
- `imgtool denoise-stat --method stater|statmc [--guides both|albedo|normal|none] [--albedosigma s] [--normalsigma s] [--guidefile denoised.exr] --outfile out.exr in.exr`

## Guides
The papers' sigmas (albedo 0.02, normal 0.1) assume noise-free G-buffers. Magi's albedo is noisy at low spp, so the defaults are 0.1 and 0.3 ("Strict" restores the papers' values).

## Progress and the progressive stage
The Denoise window shows a progress bar for StatER and StatMC (per row), and OIDN + StatER runs as stages on one bar. "Progressive" under OIDN + StatER denoises the StatER result again and mixes it in per pixel by the error estimate, with the variance of the mean from the StatER weights (StatERResult.VarianceOfMean).

## OIDN + StatER
Open Image Denoise runs first; its image is an extra guide (log(1+x), sigma 0.1) for the StatER weights. The output is still a weighted average of real noisy pixels chosen by the statistical tests, so it converges to the render (no learned bias in the limit).

## Scenes
`scenes/denoise/denoise_cornell_{fog,surface,glass}.pbrt` (160x160, 16 spp; set 256 spp for a reference).

## Not reproduced
Pixar's RenderMan denoisers (kernel-predicting U-Net, graph-attention deep-pixel) need trained weights and data that are not public.
