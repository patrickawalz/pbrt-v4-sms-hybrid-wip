// (not in pbrt-v4) wetmaterial.cs
//
// A wet surface: a thin film of water over any other material, the "base". Where the surface is wet, the point has a layer stack
// of two interfaces, the water (a dielectric of index 1.33, smooth or rough) and the base BxDF itself, with a clear or absorbing
// layer of water between them (layerstack.cs). A diffuse base then darkens and gets the sheen of the water on its own: the light
// that the base scatters towards the surface is mostly turned back to it by total internal reflection at the film (the model of
// Lekner and Dorf, which the walk of the stack finds without a formula), and the film reflects the sky with its Fresnel term. A
// glossy or a metal base keeps its lobes, under the film.
//
// Where the surface is damp or dry is the "wetness", a float texture between 0 (dry) and 1 (wet), as the amount of a mix material:
// at a point it chooses between the base alone and the film over it with the probability that the wetness gives, from a hash of
// the point and the direction of the ray, so that the pixel is the average of the two (a noise texture makes puddles; a gradient,
// a rising damp).
//
//   MakeNamedMaterial "pavement" "string type" "diffuse" "rgb reflectance" [0.3 0.3 0.3]
//   MakeNamedMaterial "wetpavement" "string type" "wet" "string base" "pavement" "float wetness" 0.8 "float roughness" 0.02
//
// "wetness" (1), "roughness" of the film (0: a still puddle), "remaproughness" (true), "eta" (1.33, or "spectrum eta" for the
// dispersion of water), "thickness" (0.001, the water between the film and the base, in the unit of "absorption"), "absorption"
// (0, per unit of thickness, for muddy water), "polarisedinside" (as for the layered material), "maxdepth" and "nsamples" of the walk.
// A bump or normal map of the base is not read: give "displacement" or a normal map to the wet material, which has the frame.
// The base conductor sees the air above it, not the water (a wet metal is the film over the metal's Fresnel term).

using System;
using Attenuation = pbrt.PolarisedLightSystem.Attenuation;

namespace pbrt
{
    // WetMaterial Definition
    public sealed unsafe class WetMaterial : LuxMaterial
    {
        // WetMaterial Public Methods
        public WetMaterial(Material baseMaterial, FloatTexture wetness, FloatTexture roughness, bool remapRoughness, Spectrum eta, FloatTexture thickness,
                           SpectrumTexture absorption, bool polarisedInside, int maxDepth, int nSamples, FloatTexture displacement, Image normalMap,
                           Float scatterCoefficient, Float scatterAsymmetry, SpectrumTexture scatterAlbedo)
            : base(displacement, normalMap)
        {
            this.scatterCoefficient = scatterCoefficient;
            this.scatterAsymmetry = scatterAsymmetry;
            this.scatterAlbedo = scatterAlbedo;
            this.baseMaterial = baseMaterial;
            this.wetness = wetness;
            this.roughness = roughness;
            this.remapRoughness = remapRoughness;
            this.eta = eta;
            this.thickness = thickness;
            this.absorption = absorption;
            this.polarisedInside = polarisedInside;
            this.maxDepth = maxDepth;
            this.nSamples = nSamples;
        }

        public static string Name()
        {
            return "WetMaterial";
        }

        protected override Material VolumeSource()
        {
            return baseMaterial;
        }

        public override BSDF GetBSDF(MaterialEvalContext ctx, ref SampledWavelengths lambda)
        {
            Material material = LuxBaseMaterial.Resolve(baseMaterial, ctx);
            if (material == null)
            {
                return default;
            }
            BSDF baseBsdf = material.GetBSDF(ctx, ref lambda);
            if (!baseBsdf)
            {
                return default;
            }
            Float amount = pbrt.Clamp(wetness.Evaluate(ctx), 0, 1);
            if (amount <= 0)
            {
                return baseBsdf;
            }
            if (amount < 1)
            {
                Float u = pbrt.HashFloat(ctx.p, ctx.wo, (ulong)(uint)stableId, 0x77657455UL);
                if (!(u < amount))
                {
                    return baseBsdf;
                }
            }
            Float alpha = roughness.Evaluate(ctx);
            if (remapRoughness)
            {
                alpha = TrowbridgeReitzDistribution.RoughnessToAlpha(alpha);
            }
            Float index = eta.Evaluate(lambda[0]);
            if (!(eta is ConstantSpectrum))
            {
                lambda.TerminateSecondary();
            }
            BxDF baseBxDF = baseBsdf.GetBxDF();
            BxDF[] interfaces = new BxDF[2];
            interfaces[0] = new DielectricBxDF(index, new TrowbridgeReitzDistribution(alpha, alpha));
            interfaces[1] = baseBxDF;
            LayerMedium[] media = new LayerMedium[1];
            media[0].thickness = std.max<Float>(0, thickness.Evaluate(ctx));
            media[0].sigmaS = scatterCoefficient;
            media[0].g = scatterAsymmetry;
            media[0].sigmaA = ClampZero(absorption.Evaluate(ctx, lambda));
            media[0].albedo = scatterCoefficient > 0 ? pbrt.Clamp(scatterAlbedo.Evaluate(ctx, lambda), 0, 1) : new SampledSpectrum(1f);
            bool opaque = !pbrt.IsTransmissive(baseBxDF.Flags());
            LayerStackBxDF stack = new LayerStackBxDF(interfaces, media, maxDepth, nSamples, opaque);
            stack.polarisedInside = polarisedInside;
            return new BSDF(ctx.n, ctx.ns, ctx.dpdus, stack);
        }

        private static SampledSpectrum ClampZero(SampledSpectrum s)
        {
            return pbrt.ClampZero(s);
        }

        public override string ToString()
        {
            return pbrt.StringPrintf("[ WetMaterial base: %s ]", baseMaterial);
        }

        public static WetMaterial Create(System.Collections.Generic.IDictionary<string, Material> namedMaterials, TextureParameterDictionary parameters,
                                         Image normalMap, FileLoc loc)
        {
            return Create(namedMaterials, parameters, normalMap, loc, false);
        }

        // "smudged": the same stack with a film of grease, which scatters (a haze, not a clear film): "float coverage" is the amount (a texture of fingerprints and
        // smears), "eta" 1.47, "roughness" 0.35, "thickness" 0.002 with "sigma_s" 300 per unit of thickness (an optical depth of 0.6), "g" 0.3, "spectrum albedo" 1
        public static WetMaterial CreateSmudged(System.Collections.Generic.IDictionary<string, Material> namedMaterials, TextureParameterDictionary parameters,
                                                Image normalMap, FileLoc loc)
        {
            return Create(namedMaterials, parameters, normalMap, loc, true);
        }

        // (glazematerial.cs) The film of a glaze: the glass of index 1.5 over the base, 0.01 thick
        public static WetMaterial CreateGlaze(System.Collections.Generic.IDictionary<string, Material> namedMaterials, TextureParameterDictionary parameters,
                                              Image normalMap, FileLoc loc)
        {
            return Create(namedMaterials, parameters, normalMap, loc, false, true);
        }

        private static WetMaterial Create(System.Collections.Generic.IDictionary<string, Material> namedMaterials, TextureParameterDictionary parameters,
                                          Image normalMap, FileLoc loc, bool smudged, bool glaze = false)
        {
            string baseName = parameters.GetOneString("base", "");
            Material baseMaterial;
            if (baseName.Length == 0 || !namedMaterials.TryGetValue(baseName, out baseMaterial))
            {
                pbrt.ErrorExit(loc, pbrt.StringPrintf("%s: the \"base\" of the wet material is not a named material.", baseName));
                return null;
            }
            if (baseMaterial == null)
            {
                pbrt.ErrorExit(loc, pbrt.StringPrintf("%s: an \"interface\" material cannot be the base of the wet material.", baseName));
            }
            if (baseMaterial.GetNormalMap() != null && !(baseMaterial is MixMaterial) && parameters.GetFloatTextureOrNull("displacement") == null && normalMap == null)
            {
                pbrt.ErrorExit(loc, "The wet material does not read the normal map of its base: give the normal map or the \"displacement\" to the wet material.");
            }
            Spectrum eta = parameters.GetOneSpectrum("eta", new ConstantSpectrum(parameters.GetOneFloat("eta", glaze ? 1.5f : smudged ? 1.47f : 1.33f)), SpectrumType.Unbounded);
            return new WetMaterial(baseMaterial, parameters.GetFloatTexture(smudged ? "coverage" : "wetness", 1f), parameters.GetFloatTexture("roughness", glaze ? 0.02f : smudged ? 0.35f : 0f),
                                   parameters.GetOneBool("remaproughness", true), eta, parameters.GetFloatTexture("thickness", glaze ? 1f : smudged ? 0.002f : 0.001f),
                                   LuxMaterial.SpectrumParameter(parameters, "absorption", 0f), parameters.GetOneBool("polarisedinside", false),
                                   parameters.GetOneInt("maxdepth", 1000000), parameters.GetOneInt("nsamples", 1),
                                   parameters.GetFloatTextureOrNull("displacement"), normalMap,
                                   smudged ? parameters.GetOneFloat("sigma_s", 300f) : 0f, smudged ? parameters.GetOneFloat("g", 0.3f) : 0f,
                                   LuxMaterial.SpectrumParameter(parameters, "albedo", 1f));
        }

        // WetMaterial Private Data
        private Material baseMaterial;
        private FloatTexture wetness, roughness, thickness;
        private SpectrumTexture absorption;
        private bool remapRoughness, polarisedInside;
        private Spectrum eta;
        private int maxDepth, nSamples;
        private Float scatterCoefficient, scatterAsymmetry;
        private SpectrumTexture scatterAlbedo;
    }
}
