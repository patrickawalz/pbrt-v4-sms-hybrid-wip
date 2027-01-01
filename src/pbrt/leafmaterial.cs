// (not in pbrt-v4) leafmaterial.cs
//
// A leaf: a thin translucent sheet whose colour comes from its pigments. From the top: the waxy cuticle and epidermis (a dielectric of index 1.45, with
// the glare of the wax: the polarised Fresnel reflection of the light, a little rough), the mesophyll (a layer that scatters strongly and absorbs with the
// pigments: chlorophyll a and b, carotenoids, anthocyanin), and the lower epidermis (a dielectric, rougher). It is the layer stack of the wet material
// (layerstack.cs) with two interfaces and no opaque base, so the leaf reflects and transmits: lit from behind it is the bright yellow-green of a leaf
// against the sky, lit from the front a darker green with the sheen of the wax.
//
//   Material "leaf" "float chlorophyll" 40 "float carotenoid" 8 "float anthocyanin" 0
//
// "chlorophyll" (40: a green leaf; 10: a yellowing one), "carotenoid" (8), "anthocyanin" (0: a red leaf has 20 and more) are float textures (a vein texture
// makes the veins lighter), the pigment content that scales the absorption spectra. The spectra are models of the shape of those of the pigments (bands
// of chlorophyll a at 430 and 662 nm, of b at 453 and 642 nm, of the carotenoids at 425 to 480 nm, of anthocyanin at 535 nm), not measured data, and
// nothing absorbs beyond 720 nm, so that the leaf is bright in the near infrared. "thickness" (0.2) and "sigmas" (10 per unit of thickness) are the
// mesophyll, "g" (0.3) its asymmetry; "waxroughness" (0.12) and "lowerroughness" (0.35) the roughness of the two surfaces, "eta" (1.45), "remaproughness"
// (true), "polarisedinside" (false: as the wet material), "maxdepth", "nsamples", "displacement", "normalmap".
// Chlorophyll fluorescence is not in the leaf (the fluorescence transport needs a Lambertian vertex, which a layer stack hides): use the "fluorescent"
// material with "chlorophyll" for it.

using System;

namespace pbrt
{
    // LeafMaterial Definition
    public sealed unsafe class LeafMaterial : LuxMaterial
    {
        // LeafMaterial Public Methods
        private LeafMaterial(FloatTexture chlorophyll, FloatTexture carotenoid, FloatTexture anthocyanin, FloatTexture thickness, Float sigmaS, Float g, FloatTexture waxRoughness,
                             FloatTexture lowerRoughness, bool remapRoughness, Float eta, bool polarisedInside, int maxDepth, int nSamples, FloatTexture displacement, Image normalMap)
            : base(displacement, normalMap)
        {
            this.chlorophyll = chlorophyll;
            this.carotenoid = carotenoid;
            this.anthocyanin = anthocyanin;
            this.thickness = thickness;
            this.sigmaS = sigmaS;
            this.g = g;
            this.waxRoughness = waxRoughness;
            this.lowerRoughness = lowerRoughness;
            this.remapRoughness = remapRoughness;
            this.eta = eta;
            this.polarisedInside = polarisedInside;
            this.maxDepth = maxDepth;
            this.nSamples = nSamples;
        }

        public static string Name()
        {
            return "LeafMaterial";
        }

        // The absorption coefficient per unit of thickness of the pigments at the wavelength, for the pigment contents
        public static Float Absorption(Float lambda, Float chlorophyll, Float carotenoid, Float anthocyanin)
        {
            Float chlorophyllA = Band(lambda, 430, 18, 1) + Band(lambda, 615, 25, 0.15f) + Band(lambda, 662, 16, 1);
            Float chlorophyllB = Band(lambda, 453, 16, 1) + Band(lambda, 642, 12, 0.7f);
            Float floor = Band(lambda, 560, 110, 1);
            // (the tail of the red band fades to nothing past 720 nm)
            Float cut = lambda > 720 ? (Float)std.exp(-0.5 * (lambda - 720) * (lambda - 720) / 150.0) : 1;
            Float chlorophyllTerm = chlorophyll / 40 * (7.5f * chlorophyllA + 3 * chlorophyllB + 1.2f * floor) * cut;
            Float carotenoidTerm = carotenoid / 8 * 5 * (Band(lambda, 450, 20, 1) + Band(lambda, 480, 18, 0.9f) + Band(lambda, 425, 15, 0.6f));
            Float anthocyaninTerm = anthocyanin / 20 * 4.5f * Band(lambda, 535, 35, 1);
            return std.max<Float>(0, chlorophyllTerm + carotenoidTerm + anthocyaninTerm);
        }

        private static Float Band(Float lambda, Float centre, Float width, Float height)
        {
            Float x = (lambda - centre) / width;
            return height * (Float)std.exp(-0.5 * x * x);
        }

        public override BSDF GetBSDF(MaterialEvalContext ctx, ref SampledWavelengths lambda)
        {
            Float chl = std.max<Float>(0, chlorophyll.Evaluate(ctx));
            Float car = std.max<Float>(0, carotenoid.Evaluate(ctx));
            Float ant = std.max<Float>(0, anthocyanin.Evaluate(ctx));
            Float waxAlpha = waxRoughness.Evaluate(ctx), lowerAlpha = lowerRoughness.Evaluate(ctx);
            if (remapRoughness)
            {
                waxAlpha = TrowbridgeReitzDistribution.RoughnessToAlpha(waxAlpha);
                lowerAlpha = TrowbridgeReitzDistribution.RoughnessToAlpha(lowerAlpha);
            }
            BxDF[] interfaces = new BxDF[2];
            interfaces[0] = new DielectricBxDF(eta, new TrowbridgeReitzDistribution(waxAlpha, waxAlpha));
            interfaces[1] = new DielectricBxDF(eta, new TrowbridgeReitzDistribution(lowerAlpha, lowerAlpha));
            SampledSpectrum sigmaA = new SampledSpectrum(0f);
            for (int i = 0; i < pbrt.NSpectrumSamples; ++i)
            {
                sigmaA[i] = Absorption(lambda[i], chl, car, ant);
            }
            LayerMedium[] media = new LayerMedium[1];
            media[0].thickness = std.max<Float>(0, thickness.Evaluate(ctx));
            media[0].sigmaS = sigmaS;
            media[0].g = g;
            media[0].sigmaA = sigmaA;
            // (the single scattering albedo is what is left of the scattering; the stack takes the absorption apart from the colour of the scattering)
            media[0].albedo = new SampledSpectrum(1f);
            LayerStackBxDF stack = new LayerStackBxDF(interfaces, media, maxDepth, nSamples, false);
            stack.polarisedInside = polarisedInside;
            return new BSDF(ctx.n, ctx.ns, ctx.dpdus, stack);
        }

        public override string ToString()
        {
            return "[ LeafMaterial ]";
        }

        public static LeafMaterial Create(TextureParameterDictionary parameters, Image normalMap, FileLoc loc)
        {
            return new LeafMaterial(parameters.GetFloatTexture("chlorophyll", 40f), parameters.GetFloatTexture("carotenoid", 8f),
                                    parameters.GetFloatTexture("anthocyanin", 0f), parameters.GetFloatTexture("thickness", 0.2f), parameters.GetOneFloat("sigmas", 10f),
                                    parameters.GetOneFloat("g", 0.3f), parameters.GetFloatTexture("waxroughness", 0.12f), parameters.GetFloatTexture("lowerroughness", 0.35f),
                                    parameters.GetOneBool("remaproughness", true), parameters.GetOneFloat("eta", 1.45f), parameters.GetOneBool("polarisedinside", false),
                                    parameters.GetOneInt("maxdepth", 1000000), parameters.GetOneInt("nsamples", 1), parameters.GetFloatTextureOrNull("displacement"), normalMap);
        }

        // LeafMaterial Private Data
        private FloatTexture chlorophyll, carotenoid, anthocyanin, thickness, waxRoughness, lowerRoughness;
        private Float sigmaS, g, eta;
        private bool remapRoughness, polarisedInside;
        private int maxDepth, nSamples;
    }
}
