// (not in pbrt-v4) weatheredmaterial.cs
//
// Weathering over any base material: dust, streaks of run-off and grime. Each layer is a thin scattering and absorbing coat over what is under it, in the
// layer stack of the wet material (layerstack.cs): an interface of index 1 (the coat has no surface of its own) and a layer of medium that scatters with
// the colour of the coat and absorbs. The stack at a point holds the layers that are present there, from the top: dust, streaks, grime, then the base.
// Whether a layer is present is the "coverage" of that layer, a float texture between 0 and 1, as the wetness of the wet material (a hash of the point
// and the direction of the ray chooses, so that the pixel is the average of the covered and the bare surface); a thick coat hides the base, a thin one
// tints it.
//
//   MakeNamedMaterial "plaster" "string type" "diffuse" "rgb reflectance" [0.7 0.68 0.62]
//   MakeNamedMaterial "old" "string type" "weathered" "string base" "plaster"
//       "float dustcoverage" 0.8 "float dustupfacing" 2 "rgb dustalbedo" [0.55 0.45 0.33]
//       "texture streakcoverage" "runoff" "rgb streakalbedo" [0.2 0.15 0.1]
//       "texture grimecoverage" "cavities" "rgb grimealbedo" [0.05 0.05 0.05]
//
// For each of the layers dust, streak and grime (the prefix of every name): "<layer>coverage" (0), "<layer>albedo" (the colour of a thick coat of it, as a reflectance; the albedo of one scattering that gives it follows from the relation of Hapke),
// "<layer>thickness" (a float texture), "<layer>sigmas" (the scattering coefficient per unit of thickness), "<layer>absorption" (per unit of thickness,
// 0). Defaults: dust albedo [0.55 0.45 0.33], thickness 0.002, sigmas 1200 (an optical depth of 2.4: nearly opaque); streak albedo [0.25 0.2 0.15],
// thickness 0.001, sigmas 800; grime albedo [0.06 0.06 0.06], thickness 0.002, sigmas 600, absorption 300. "dustupfacing" is an exponent: the dust
// coverage is multiplied by the cosine of the angle between the surface and "vector3 up" (0 0 1) to that power (settles on what faces up; 0: no
// dependence); "streakdown" does the same for the streaks with the downward cosine. A streak texture is one that is stretched along the run: a noise
// stretched by the transform of the texture, or an image. "polarisedinside", "maxdepth", "nsamples" as for the wet material.
// A bump or normal map of the base is not read: give "displacement" or a normal map to the weathered material.

using System;

namespace pbrt
{
    // WeatheredMaterial Definition
    public sealed unsafe class WeatheredMaterial : LuxMaterial
    {
        private sealed class Coat
        {
            public FloatTexture coverage, thickness;
            public SpectrumTexture albedo, absorption;
            public Float sigmaS;
            public Float orientationPower;
        }

        // WeatheredMaterial Public Methods
        private WeatheredMaterial(Material baseMaterial, Coat[] coats, Vector3f up, bool polarisedInside, int maxDepth, int nSamples, FloatTexture displacement,
                                  Image normalMap)
            : base(displacement, normalMap)
        {
            this.baseMaterial = baseMaterial;
            this.coats = coats;
            this.up = up;
            this.polarisedInside = polarisedInside;
            this.maxDepth = maxDepth;
            this.nSamples = nSamples;
        }

        public static string Name()
        {
            return "WeatheredMaterial";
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
            // the layers that are present at the point, from the top
            int present = 0;
            bool[] chosen = new bool[coats.Length];
            for (int i = 0; i < coats.Length; ++i)
            {
                Float amount = pbrt.Clamp(coats[i].coverage.Evaluate(ctx), 0, 1);
                if (coats[i].orientationPower != 0)
                {
                    Float facing = ctx.n.x * up.x + ctx.n.y * up.y + ctx.n.z * up.z;
                    if (i == 1)
                    {
                        facing = -facing;
                    }
                    amount *= (Float)std.pow(std.max<Float>(0, facing), coats[i].orientationPower);
                }
                if (amount <= 0)
                {
                    continue;
                }
                if (amount < 1)
                {
                    Float u = pbrt.HashFloat(ctx.p, ctx.wo, (ulong)(uint)stableId, 0x7765617468000000UL + (ulong)i);
                    if (!(u < amount))
                    {
                        continue;
                    }
                }
                chosen[i] = true;
                ++present;
            }
            if (present == 0)
            {
                return baseBsdf;
            }
            BxDF baseBxDF = baseBsdf.GetBxDF();
            BxDF[] interfaces = new BxDF[present + 1];
            LayerMedium[] media = new LayerMedium[present];
            int k = 0;
            for (int i = 0; i < coats.Length; ++i)
            {
                if (!chosen[i])
                {
                    continue;
                }
                interfaces[k] = new DielectricBxDF(1f, new TrowbridgeReitzDistribution(0f, 0f));
                media[k].thickness = std.max<Float>(0, coats[i].thickness.Evaluate(ctx));
                media[k].sigmaS = coats[i].sigmaS;
                media[k].g = 0;
                media[k].sigmaA = pbrt.ClampZero(coats[i].absorption.Evaluate(ctx, lambda));
                // (the albedo given is the colour of a thick coat; the albedo of one scattering that gives it, by the relation of Hapke for isotropic scattering
                // R = (1 - gamma) / (1 + gamma), gamma = sqrt (1 - omega))
                SampledSpectrum reflectance = pbrt.Clamp(coats[i].albedo.Evaluate(ctx, lambda), 0, 0.999f);
                SampledSpectrum gamma = (new SampledSpectrum(1f) - reflectance) / (new SampledSpectrum(1f) + reflectance);
                media[k].albedo = new SampledSpectrum(1f) - gamma * gamma;
                ++k;
            }
            interfaces[present] = baseBxDF;
            bool opaque = !pbrt.IsTransmissive(baseBxDF.Flags());
            LayerStackBxDF stack = new LayerStackBxDF(interfaces, media, maxDepth, nSamples, opaque);
            stack.polarisedInside = polarisedInside;
            return new BSDF(ctx.n, ctx.ns, ctx.dpdus, stack);
        }

        public override string ToString()
        {
            return pbrt.StringPrintf("[ WeatheredMaterial base: %s ]", baseMaterial);
        }

        public static WeatheredMaterial Create(System.Collections.Generic.IDictionary<string, Material> namedMaterials, TextureParameterDictionary parameters,
                                               Image normalMap, FileLoc loc)
        {
            string baseName = parameters.GetOneString("base", "");
            Material baseMaterial;
            if (baseName.Length == 0 || !namedMaterials.TryGetValue(baseName, out baseMaterial))
            {
                pbrt.ErrorExit(loc, pbrt.StringPrintf("%s: the \"base\" of the weathered material is not a named material.", baseName));
                return null;
            }
            if (baseMaterial == null)
            {
                pbrt.ErrorExit(loc, pbrt.StringPrintf("%s: an \"interface\" material cannot be the base of the weathered material.", baseName));
            }
            if (baseMaterial.GetNormalMap() != null && !(baseMaterial is MixMaterial) && parameters.GetFloatTextureOrNull("displacement") == null && normalMap == null)
            {
                pbrt.ErrorExit(loc, "The weathered material does not read the normal map of its base: give the normal map or the \"displacement\" to the weathered material.");
            }
            Coat[] coats = new Coat[3];
            coats[0] = ReadCoat(parameters, "dust", 0.55f, 0.45f, 0.33f, 0.002f, 1200f, 0f);
            coats[1] = ReadCoat(parameters, "streak", 0.25f, 0.2f, 0.15f, 0.001f, 800f, 0f);
            coats[2] = ReadCoat(parameters, "grime", 0.06f, 0.06f, 0.06f, 0.002f, 600f, 300f);
            coats[0].orientationPower = parameters.GetOneFloat("dustupfacing", 0f);
            coats[1].orientationPower = parameters.GetOneFloat("streakdown", 0f);
            Vector3f up = parameters.GetOneVector3f("up", new Vector3f(0, 0, 1));
            return new WeatheredMaterial(baseMaterial, coats, up, parameters.GetOneBool("polarisedinside", false), parameters.GetOneInt("maxdepth", 1000000),
                                         parameters.GetOneInt("nsamples", 1), parameters.GetFloatTextureOrNull("displacement"), normalMap);
        }

        private static Coat ReadCoat(TextureParameterDictionary parameters, string layer, Float r, Float g, Float b, Float thickness, Float sigmaS, Float absorption)
        {
            Coat coat = new Coat();
            coat.coverage = parameters.GetFloatTexture(layer + "coverage", 0f);
            coat.thickness = parameters.GetFloatTexture(layer + "thickness", thickness);
            coat.albedo = LuxMaterial.SpectrumParameter(parameters, layer + "albedo", r, g, b);
            coat.absorption = LuxMaterial.SpectrumParameter(parameters, layer + "absorption", absorption);
            coat.sigmaS = parameters.GetOneFloat(layer + "sigmas", sigmaS);
            return coat;
        }

        // WeatheredMaterial Private Data
        private Material baseMaterial;
        private Coat[] coats;
        private Vector3f up;
        private bool polarisedInside;
        private int maxDepth, nSamples;
    }
}
