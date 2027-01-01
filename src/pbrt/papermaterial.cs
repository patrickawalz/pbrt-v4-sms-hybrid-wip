// (not in pbrt-v4) papermaterial.cs
//
// Paper: a thin sheet of fibres that is translucent, with the white of its optical brighteners.
//
//   Material "paper" "rgb reflectance" [0.82 0.82 0.80] "rgb transmittance" [0.12 0.12 0.11] "float brightener" 1 "string finish" "matte"
//
//   reflectance, transmittance   what the sheet reflects and lets through, as a diffuse sheet (a spectrum or texture)
//   brightener                   the concentration of the optical brightener (0: none; 1: a bright office paper; the fluorophore "brightener" takes in the near
//                                ultraviolet, 340 to 400 nm, and gives out blue, around 435 nm, so the sheet is whiter than its reflectance in the blue)
//   fluorophore, quantumyield    another fluorophore (fluorescent.cs presets) or its yield, for a tinted or a highlighter paper
//   finish                       "matte" (the default), an uncoated sheet; or "gloss", a coated sheet (a layer stack)
//
// The matte sheet is a Lambertian fibre body that reflects (reflectance, with the re-radiation of the brightener as the matrix over the wavelengths of
// fluorescent.cs) or lets the light through (transmittance, a diffuse transmission without fluorescence): the lobe of a hit is chosen by the hash of the
// point and the direction with the chance of its share of the energy, and divided out, so the average is the sheet (the way of the wet and the weathered
// materials). It is in all four integrators, polarised too (the body depolarises).
// The gloss sheet is a layer stack (layerstack.cs): a coat (a rough dielectric, "roughness" 0.15, anisotropic along the fibres with "anisotropy" over 1, the
// fibre direction being dpdu) over the fibre body, a Lambertian reflecting and transmitting sheet whose reflectance is set so that the coated sheet has the
// "reflectance" (the coat turns part of the body's light back inside) and "transmittance", so it stays translucent. The layer stack hides the fluorescent BxDF from the integrators (its matrix over the
// wavelengths cannot be carried by the walk), so the gloss sheet has no brightener: it is the paper of a glossy magazine in the shade of its colour.

using System;

namespace pbrt
{
    // PaperMaterial Definition
    public sealed unsafe class PaperMaterial : LuxMaterial
    {
        private PaperMaterial(SpectrumTexture reflectance, SpectrumTexture transmittance, Fluorophore fluorophore, bool gloss, FloatTexture roughness, Float anisotropy, Float eta,
                              int maxDepth, int nSamples, FloatTexture displacement, Image normalMap)
            : base(displacement, normalMap)
        {
            this.reflectance = reflectance;
            this.transmittance = transmittance;
            this.fluorophore = fluorophore;
            this.gloss = gloss;
            this.roughness = roughness;
            this.anisotropy = anisotropy;
            this.eta = eta;
            this.maxDepth = maxDepth;
            this.nSamples = nSamples;
        }

        public static string Name()
        {
            return "PaperMaterial";
        }

        public override BSDF GetBSDF(MaterialEvalContext ctx, ref SampledWavelengths lambda)
        {
            SampledSpectrum r = pbrt.Clamp(reflectance.Evaluate(ctx, lambda), 0, 1);
            SampledSpectrum t = pbrt.Clamp(transmittance.Evaluate(ctx, lambda), 0, 1);
            if (gloss)
            {
                return GlossBSDF(ctx, r, t);
            }
            if (fluorophore == null)
            {
                return new BSDF(ctx.n, ctx.ns, ctx.dpdus, new DiffuseTransmissionBxDF(r, t));
            }
            // The lobe of this hit, with the chance of its share of the energy
            Float meanR = r.Average(), meanT = t.Average();
            Float total = meanR + meanT;
            if (total <= 0)
            {
                return new BSDF(ctx.n, ctx.ns, ctx.dpdus, new DiffuseTransmissionBxDF(new SampledSpectrum(0f), new SampledSpectrum(0f)));
            }
            Float chanceReflect = meanR / total;
            Float u = pbrt.HashFloat(ctx.p, ctx.wo, (ulong)(uint)stableId, 0x7061706572000000UL);
            if (u < chanceReflect)
            {
                SpectralMatrix matrix = fluorophore.Matrix(r, lambda) * (1 / chanceReflect);
                return new BSDF(ctx.n, ctx.ns, ctx.dpdus, new FluorescentBxDF(matrix));
            }
            return new BSDF(ctx.n, ctx.ns, ctx.dpdus, new DiffuseTransmissionBxDF(new SampledSpectrum(0f), t / (1 - chanceReflect)));
        }

        // What the coat does to a diffuse light, measured once per coat with the coat's own sampling: external, the share it reflects of a light from
        // outside; down, the share it lets in; up, the share of a light from inside that gets out; inside, the share it turns back in. The rough coat
        // loses some energy, so these are not what the Fresnel formulas give.
        private struct CoatBalance
        {
            public Float external, down, up, inside;
        }

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<long, CoatBalance> coatBalances =
            new System.Collections.Concurrent.ConcurrentDictionary<long, CoatBalance>();

        private static CoatBalance MeasureCoat(Float eta, Float alphaX, Float alphaY)
        {
            long key = ((long)Math.Round(eta * 1000) << 40) ^ ((long)Math.Round(alphaX * 10000) << 20) ^ (long)Math.Round(alphaY * 10000);
            return coatBalances.GetOrAdd(key, delegate (long unused)
            {
                DielectricBxDF coat = new DielectricBxDF(eta, new TrowbridgeReitzDistribution(alphaX, alphaY));
                const int count = 40000;
                Float[] sums = new Float[4];
                RNG random = new RNG(7);
                for (int side = 0; side < 2; ++side)
                {
                    for (int i = 0; i < count; ++i)
                    {
                        Vector3f wo = SampleCosineHemisphere(new Point2f(random.Uniform<Float>(), random.Uniform<Float>()));
                        if (side == 1)
                        {
                            wo = new Vector3f(wo.x, wo.y, -wo.z);
                        }
                        pstd.optional<BSDFSample> sample = coat.Sample_f(wo, random.Uniform<Float>(), new Point2f(random.Uniform<Float>(),
                                                                         random.Uniform<Float>()), TransportMode.Radiance, BxDFReflTransFlags.All);
                        if (!(bool)sample || sample.value().pdf == 0)
                        {
                            continue;
                        }
                        Float weight = sample.value().f[0] * std.abs(sample.value().wi.z) / sample.value().pdf / std.abs(wo.z) * std.abs(wo.z);
                        bool reflected = sample.value().wi.z * wo.z > 0;
                        // the weights of a light with the cosine density are averaged over the samples
                        int slot = side == 0 ? (reflected ? 0 : 1) : (reflected ? 3 : 2);
                        sums[slot] += weight;
                    }
                }
                CoatBalance balance = new CoatBalance();
                balance.external = sums[0] / count;
                balance.down = sums[1] / count;
                balance.up = sums[2] / count;
                balance.inside = sums[3] / count;
                return balance;
            });
        }

        // The reflectance of the fibre body that gives the coated sheet the reflectance r: the coat's reflection plus the body's light, which comes
        // out through the coat or is turned back in. The rough coat loses energy at every pass (the single scattering microfacet model), and the body
        // makes up for it, so its reflectance can be above 1
        private static SampledSpectrum BodyReflectance(SampledSpectrum r, CoatBalance coat)
        {
            SampledSpectrum body = new SampledSpectrum(0f);
            Float through = coat.down * coat.up;
            for (int i = 0; i < pbrt.NSpectrumSamples; ++i)
            {
                Float x = std.max<Float>(0, r[i] - coat.external);
                Float denominator = through + x * coat.inside;
                body[i] = denominator > 0 ? std.min(x / denominator, 0.97f / std.max<Float>(coat.inside, 0.01f)) : 0;
            }
            return body;
        }

        private BSDF GlossBSDF(MaterialEvalContext ctx, SampledSpectrum r, SampledSpectrum t)
        {
            Float alpha = TrowbridgeReitzDistribution.RoughnessToAlpha(roughness.Evaluate(ctx));
            Float root = (Float)std.sqrt(anisotropy);
            BxDF[] interfaces = new BxDF[2];
            interfaces[0] = new DielectricBxDF(eta, new TrowbridgeReitzDistribution(alpha * root, alpha / root));
            CoatBalance balance = MeasureCoat(eta, alpha * root, alpha / root);
            SampledSpectrum body = BodyReflectance(r, balance);
            SampledSpectrum bodyTransmittance = new SampledSpectrum(0f);
            for (int i = 0; i < pbrt.NSpectrumSamples; ++i)
            {
                bodyTransmittance[i] = std.max<Float>(0, t[i] * (1 - balance.inside * body[i]) / std.max<Float>(balance.down * balance.up, 0.01f));
            }
            interfaces[1] = new DiffuseTransmissionBxDF(body, bodyTransmittance);
            LayerMedium[] media = new LayerMedium[1];
            media[0].thickness = 0.001f;
            media[0].sigmaS = 0;
            media[0].g = 0;
            media[0].sigmaA = new SampledSpectrum(0f);
            media[0].albedo = new SampledSpectrum(1f);
            LayerStackBxDF stack = new LayerStackBxDF(interfaces, media, maxDepth, nSamples, false);
            return new BSDF(ctx.n, ctx.ns, ctx.dpdus, stack);
        }

        public override string ToString()
        {
            return "[ PaperMaterial ]";
        }

        public static PaperMaterial Create(TextureParameterDictionary parameters, Image normalMap, FileLoc loc)
        {
            SpectrumTexture reflectance = SpectrumParameter(parameters, "reflectance", 0.82f, 0.82f, 0.80f);
            SpectrumTexture transmittance = SpectrumParameter(parameters, "transmittance", 0.12f, 0.12f, 0.11f);
            string finish = parameters.GetOneString("finish", "matte");
            if (finish != "matte" && finish != "gloss")
            {
                ErrorExit(loc, "\"paper\": \"finish\" is \"matte\" or \"gloss\".");
            }
            Float brightener = parameters.GetOneFloat("brightener", 0f);
            string name = parameters.GetOneString("fluorophore", "brightener");
            Float yield = parameters.GetOneFloat("quantumyield", -1f);
            if (brightener < 0 || (yield > 1))
            {
                ErrorExit(loc, "\"paper\": \"brightener\" is not negative and \"quantumyield\" is at most 1.");
            }
            Fluorophore fluorophore = null;
            if (brightener > 0 && finish == "matte")
            {
                Float presetYield;
                if (!Fluorophore.Preset(name, out Spectrum absorption, out Spectrum emission, &presetYield))
                {
                    ErrorExit(loc, StringPrintf("\"paper\": the fluorophore \"%s\" is unknown.", name));
                }
                fluorophore = new Fluorophore(absorption, emission, yield >= 0 ? yield : presetYield, brightener);
                Fluorescence.nonPhosphor++;
                Fluorescence.Enable();
            }
            else if (brightener > 0)
            {
                Warning(loc, "\"paper\": the gloss finish is a layer stack, which carries no brightener (use \"matte\" for it).");
            }
            return new PaperMaterial(reflectance, transmittance, fluorophore, finish == "gloss", parameters.GetFloatTexture("roughness", 0.15f),
                                     parameters.GetOneFloat("anisotropy", 1f), parameters.GetOneFloat("eta", 1.5f),
                                     parameters.GetOneInt("maxdepth", 1000000), parameters.GetOneInt("nsamples", 1),
                                     parameters.GetFloatTextureOrNull("displacement"), normalMap);
        }

        private SpectrumTexture reflectance, transmittance;
        private Fluorophore fluorophore;
        private bool gloss;
        private FloatTexture roughness;
        private Float anisotropy, eta;
        private int maxDepth, nSamples;
    }
}
