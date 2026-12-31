# Paper, ceramic glaze, wood

## Material "paper" (`papermaterial.cs`)
`Material "paper" "rgb reflectance" [..] "rgb transmittance" [..] "float brightener" 1 "string finish" "matte"`
* matte: a Lambertian fibre body that reflects (the re-radiation of the optical brightener is the fluorescence matrix of `fluorescent.cs`) or transmits (diffuse transmission without fluorescence). The lobe is chosen by a hash of point and direction with the chance of its energy share and divided out (the way of the wet and weathered materials), so the average is the sheet. All four integrators, polarised too.
* gloss: the layer stack of the leaf (anisotropic rough coat along dpdu via `anisotropy`, a scattering fibre layer with the single scattering albedo of the reflectance, a rough lower surface). The layer stack hides the fluorescent BxDF from the integrators, so gloss paper has no brightener (a warning says so).
* Tests `Paper.*`: brightener blue under UV and in white light, translucency (3x transmittance gives 2.97x light), integrators agree, gloss.

## Material "glaze" (`glazematerial.cs`)
A glass film (index 1.5) over any named `base` (clay, copper conductor, thin film...), the film of the wet material: `thickness` is a float texture (pooling in hollows when it is a noise), `absorption` a spectrum between 0 and 1 per unit of thickness (the tint deepens where it pools). Crackle: edges of a Voronoi pattern of the uv (`cracklescale`, `crackwidth`, `crackfraction`), stained with `crackcolor`, bare body in the crack.
Tests `Glaze.*`: crack share, tint, polarised equals unpolarised. Limit: the crackle is a pattern in uv, so on a sphere it is stretched near the poles; the iridescent lustre is a `thinfilm` base, not a separate model.

## Material "wood" (`woodmaterial.cs`)
The chatoyant (tiger's eye) material with the colours of wood: fibres and body mixed between early and late wood by a `ring` float texture (the `bercon_wood` float texture gives rings), fibres along dpdu or `fibre`, `curl` (degrees) for figured grain, `finish` raw / oiled / varnish. Tests `Wood.*`: late wood darker, grain direction changes the image, integrators agree. No fluorescence and no tinted varnish layer.

Scenes: `scenes/paper`, `scenes/glaze`, `scenes/wood`.


## Gloss paper brightness

The gloss sheet is a rough dielectric coat over a Lambertian body that reflects and transmits. The coat is measured once (its reflection, the share it lets in, the share of inside light that gets out, the share it turns back in), and the body reflectance is set so the coated sheet has the `reflectance` and `transmittance` you give. The rough coat loses energy at every pass (single scattering microfacets), and the body makes up for it, so a rough or strongly anisotropic coat is as bright as matte paper. The `sigmas` and `thickness` parameters are gone.
