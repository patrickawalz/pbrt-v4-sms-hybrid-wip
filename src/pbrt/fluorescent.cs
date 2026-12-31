// (not in pbrt-v4) fluorescent.cs
//
// Fluorescent materials by the vector light transport of Jarabo and Arellano, "Bidirectional Rendering of Vector Light Transport"
// (Computer Graphics Forum 2017). The light is a vector of L spectral bins, and a scattering is a matrix K of L by L: its diagonal is the
// elastic part (no energy goes from one wavelength to another), and the off-diagonal entries are the light that is absorbed at one bin and
// re-radiated at another, a Stokes shift. The throughput of a path is the product of the matrices of its vertices (in order), the light
// subpath is a vector that every vertex multiplies from the left, the camera subpath is a matrix that every vertex multiplies from the
// right, and a connection of the two is  T(camera) K G V K T(light)  (the paper's Eq. 17).
//
// Magi keeps hero wavelength sampling: the three wavelengths of a sample are the three that the visible density gives at u, u + 1/3 and
// u + 2/3, so there is exactly one in each of the three bins that cut the visible range into thirds of probability (about 360 to 487,
// 487 to 589 and 589 to 830 nm), and a fluorescent scene has three live wavelengths instead of four (pbrt.SpectralLanes). The bin of a lane
// is the bin its wavelength is in, whichever lane that is.
//
// The matrix of a surface at the wavelengths of a path, for a Lambertian surface with the elastic reflectance R and a fluorophore of
// absorption a(lambda) (the share of the light that the fluorophore absorbs), emission e(lambda) (a shape, integral 1) and quantum yield eta:
//
//     K[i][j] = R(lambda_i) delta_ij  +  e(lambda_i) A(bin(j)),     A(bin) = eta / lambda_e  integral over the bin of a(l) l dl,
//
// where lambda_e is the mean of e. The factor l / lambda_e is the energy of a photon that is absorbed over that of a photon that is emitted
// (the quantum yield counts photons). The elastic part is evaluated at the wavelength of the path, the absorbed light is integrated over the
// bin that the other lane stands for, as the radiance of that lane is taken for the radiance of its bin. That is the discretisation that the
// paper makes with its three bins, and its only bias: it is exact when the radiance that arrives is constant over a bin, and its error is the
// part of the spectrum of the incident light that varies over a bin and correlates with the absorption of the fluorophore. The scattering is
// Lambertian and depolarises (the Mueller matrix of the scattering is the one of a depolarising diffuse surface); the polarised part of the
// light that arrives is lost at the vertex, as at any diffuse surface.
//
//   Material "fluorescent"
//     "spectrum reflectance"   the elastic reflectance (a texture), default 0.5 (what the surface reflects at the wavelength it receives)
//     "string fluorophore"     "chlorophyll", "fluorescein", "rhodamine6g", "rhodamineb", "brightener" (a stilbene, ultraviolet to blue) or
//                              "daylightorange" (a daylight fluorescent orange): model spectra of the shape of those of the dyes, with their
//                              yields; "none": the spectra given below
//     "spectrum absorption"    the share (0 to 1) of the light that the fluorophore absorbs, by wavelength; the part of the reflectance and of
//                              this one must not add to more than one
//     "spectrum emission"      the shape of the emission (any scale, it is divided by its integral)
//     "float quantumyield"     the photons emitted over the photons absorbed (0 to 1), default 1 with given spectra
//     "float concentration"    a factor of the absorption (default 1; the absorption is cut at 1)
//
// The integrators "volpath", "integralvolpath", "bdpt" and "integralbdpt" carry the matrices. The others cannot, and the scene is refused.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using static pbrt.pbrt;

namespace pbrt
{

    // SpectralMatrix Definition: a 3 by 3 matrix over the three live wavelengths of a path, the matrix of the paper's vector transport
    public struct SpectralMatrix
    {
        public Float m00, m01, m02;
        public Float m10, m11, m12;
        public Float m20, m21, m22;

        public static SpectralMatrix Identity()
        {
            SpectralMatrix m = default;
            m.m00 = 1;
            m.m11 = 1;
            m.m22 = 1;
            return m;
        }

        public static SpectralMatrix Diagonal(SampledSpectrum d)
        {
            SpectralMatrix m = default;
            m.m00 = d[0];
            m.m11 = d[1];
            m.m22 = d[2];
            return m;
        }

        // The diagonal, the elastic part
        public SampledSpectrum DiagonalOf()
        {
            return new SampledSpectrum(m00, m11, m22, 0);
        }

        // The product of this matrix with the diagonal matrix of d on its right (the columns scaled)
        public SpectralMatrix ScaleColumns(SampledSpectrum d)
        {
            SpectralMatrix m = this;
            m.m00 *= d[0]; m.m10 *= d[0]; m.m20 *= d[0];
            m.m01 *= d[1]; m.m11 *= d[1]; m.m21 *= d[1];
            m.m02 *= d[2]; m.m12 *= d[2]; m.m22 *= d[2];
            return m;
        }

        public static SpectralMatrix operator *(SpectralMatrix a, SpectralMatrix b)
        {
            SpectralMatrix r;
            r.m00 = a.m00 * b.m00 + a.m01 * b.m10 + a.m02 * b.m20;
            r.m01 = a.m00 * b.m01 + a.m01 * b.m11 + a.m02 * b.m21;
            r.m02 = a.m00 * b.m02 + a.m01 * b.m12 + a.m02 * b.m22;
            r.m10 = a.m10 * b.m00 + a.m11 * b.m10 + a.m12 * b.m20;
            r.m11 = a.m10 * b.m01 + a.m11 * b.m11 + a.m12 * b.m21;
            r.m12 = a.m10 * b.m02 + a.m11 * b.m12 + a.m12 * b.m22;
            r.m20 = a.m20 * b.m00 + a.m21 * b.m10 + a.m22 * b.m20;
            r.m21 = a.m20 * b.m01 + a.m21 * b.m11 + a.m22 * b.m21;
            r.m22 = a.m20 * b.m02 + a.m21 * b.m12 + a.m22 * b.m22;
            return r;
        }

        public void operator *=(SpectralMatrix b)
        {
            this = this * b;
        }

        // The vector of the matrix applied to the light of the three wavelengths (the dead fourth wavelength stays zero)
        public static SampledSpectrum operator *(SpectralMatrix a, SampledSpectrum v)
        {
            return new SampledSpectrum(a.m00 * v[0] + a.m01 * v[1] + a.m02 * v[2],
                                       a.m10 * v[0] + a.m11 * v[1] + a.m12 * v[2],
                                       a.m20 * v[0] + a.m21 * v[1] + a.m22 * v[2], 0);
        }

        public static SpectralMatrix operator *(SpectralMatrix a, Float s)
        {
            a.m00 *= s; a.m01 *= s; a.m02 *= s;
            a.m10 *= s; a.m11 *= s; a.m12 *= s;
            a.m20 *= s; a.m21 *= s; a.m22 *= s;
            return a;
        }

        public override string ToString()
        {
            return StringPrintf("[ %f %f %f; %f %f %f; %f %f %f ]", m00, m01, m02, m10, m11, m12, m20, m21, m22);
        }
    }

    // FluorescenceBins Definition: the three bins that the wavelengths of a sample fall in, one each
    public static class FluorescenceBins
    {
        // The edges of the bins in nm: the visible density of wavelengths has a third of its probability in each
        public static readonly Float[] Edges = new Float[] { Lambda_min, SampleVisibleWavelengths(1.0f / 3), SampleVisibleWavelengths(2.0f / 3), Lambda_max };

        public static int BinOf(Float lambda)
        {
            return lambda < Edges[1] ? 0 : (lambda < Edges[2] ? 1 : 2);
        }
    }

    // GaussianSumSpectrum Definition: a sum of Gaussians of wavelength, the model spectra of the fluorophores
    public sealed class GaussianSumSpectrum : Spectrum
    {
        public GaussianSumSpectrum(params Float[] centreWidthHeight)
        {
            terms = centreWidthHeight;
        }

        public override Float Evaluate(Float lambda)
        {
            Float sum = 0;
            for (int i = 0; i < terms.Length; i += 3)
            {
                Float x = (lambda - terms[i]) / terms[i + 1];
                sum += terms[i + 2] * (Float)Math.Exp(-0.5 * x * x);
            }
            return sum;
        }

        public override Float MaxValue()
        {
            Float m = 0;
            for (Float l = Lambda_min; l <= Lambda_max; l += 1)
            {
                m = Math.Max(m, Evaluate(l));
            }
            return m;
        }

        public override SampledSpectrum Sample(SampledWavelengths lambda)
        {
            SampledSpectrum s = new SampledSpectrum();
            for (int i = 0; i < NSpectrumSamples; ++i)
            {
                s[i] = Evaluate(lambda[i]);
            }
            return s;
        }

        public override string ToString() { return "[ GaussianSumSpectrum ]"; }

        private readonly Float[] terms;
    }

    // Fluorophore Definition: the absorption, the emission shape and the yield, and what the bins make of them
    public sealed class Fluorophore
    {
        public Spectrum absorption;
        public Spectrum emission;
        public Float quantumYield;
        // The emission over its integral, and the mean wavelength of that (nm)
        private Float emissionNorm;
        private Float emissionMeanLambda;
        // A of each bin: the energy emitted over the energy that the bin has in a constant radiance
        public readonly Float[] binAbsorption = new Float[3];
        // (the fluorescent media, fluorescent_medium.cs) The same in the units of a coefficient: the mean over each bin of the concentration times the
        // absorption (the extinction of the fluorophore, 1 / length, that a wavelength stands for), and the energy that the bin absorbs and re-radiates
        // over the mean wavelength of the emission, in nm / length (the share of the bin, as binAbsorption, but not cut at one)
        public readonly Float[] binExtinction = new Float[3];
        public readonly Float[] binEnergy = new Float[3];

        public Fluorophore(Spectrum absorption, Spectrum emission, Float quantumYield, Float concentration)
        {
            this.absorption = absorption;
            this.emission = emission;
            this.quantumYield = quantumYield;
            double integral = 0, weighted = 0;
            for (Float l = Lambda_min + 0.5f; l < Lambda_max; l += 1)
            {
                Float e = emission.Evaluate(l);
                integral += e;
                weighted += e * l;
            }
            emissionNorm = (Float)(1 / Math.Max(integral, 1e-30));
            emissionMeanLambda = (Float)(weighted / Math.Max(integral, 1e-30));
            for (int b = 0; b < 3; ++b)
            {
                double sum = 0, unclamped = 0, mean = 0;
                int steps = 0;
                for (Float l = FluorescenceBins.Edges[b] + 0.5f; l < FluorescenceBins.Edges[b + 1]; l += 1)
                {
                    Float raw = Math.Max(0, concentration * absorption.Evaluate(l));
                    Float a = Math.Min(1, raw);
                    sum += a * l;
                    unclamped += raw * l;
                    mean += raw;
                    ++steps;
                }
                binAbsorption[b] = (Float)(quantumYield * sum / emissionMeanLambda);
                binExtinction[b] = (Float)(mean / Math.Max(1, steps));
                binEnergy[b] = (Float)(quantumYield * unclamped / emissionMeanLambda);
            }
        }

        // The emission shape at a wavelength (per nm, integral 1)
        public Float Emission(Float lambda)
        {
            return emission.Evaluate(lambda) * emissionNorm;
        }

        // The matrix of the surface at the wavelengths of a path: the elastic reflectance on the diagonal and the re-radiation
        public SpectralMatrix Matrix(SampledSpectrum reflectance, SampledWavelengths lambda)
        {
            SpectralMatrix m = default;
            Float e0 = Emission(lambda[0]), e1 = Emission(lambda[1]), e2 = Emission(lambda[2]);
            Float a0 = binAbsorption[FluorescenceBins.BinOf(lambda[0])];
            Float a1 = binAbsorption[FluorescenceBins.BinOf(lambda[1])];
            Float a2 = binAbsorption[FluorescenceBins.BinOf(lambda[2])];
            m.m00 = reflectance[0] + e0 * a0; m.m01 = e0 * a1; m.m02 = e0 * a2;
            m.m10 = e1 * a0; m.m11 = reflectance[1] + e1 * a1; m.m12 = e1 * a2;
            m.m20 = e2 * a0; m.m21 = e2 * a1; m.m22 = reflectance[2] + e2 * a2;
            return m;
        }

        // (phosphorescence) The matrix of a phosphor in the afterglow: the lights are off, the elastic part is gone and what remains is the stored energy,
        // coming out as the re-radiation scaled by the decay of the afterglow
        public SpectralMatrix ConversionMatrix(Float scale, SampledWavelengths lambda)
        {
            SpectralMatrix m = default;
            Float e0 = scale * Emission(lambda[0]), e1 = scale * Emission(lambda[1]), e2 = scale * Emission(lambda[2]);
            Float a0 = binAbsorption[FluorescenceBins.BinOf(lambda[0])];
            Float a1 = binAbsorption[FluorescenceBins.BinOf(lambda[1])];
            Float a2 = binAbsorption[FluorescenceBins.BinOf(lambda[2])];
            m.m00 = e0 * a0; m.m01 = e0 * a1; m.m02 = e0 * a2;
            m.m10 = e1 * a0; m.m11 = e1 * a1; m.m12 = e1 * a2;
            m.m20 = e2 * a0; m.m21 = e2 * a1; m.m22 = e2 * a2;
            return m;
        }

        // The model spectra of the named fluorophores
        public static bool Preset(string name, out Spectrum absorption, out Spectrum emission, out Float quantumYield)
        {
            switch (name)
            {
            case "chlorophyll":
                absorption = new GaussianSumSpectrum(435, 18, 0.9f, 410, 12, 0.4f, 615, 12, 0.15f, 662, 12, 0.8f);
                emission = new GaussianSumSpectrum(680, 11, 1, 725, 16, 0.25f);
                quantumYield = 0.3f;
                return true;
            case "fluorescein":
                absorption = new GaussianSumSpectrum(490, 16, 0.95f, 465, 12, 0.35f);
                emission = new GaussianSumSpectrum(515, 16, 1, 545, 20, 0.35f);
                quantumYield = 0.92f;
                return true;
            case "rhodamine6g":
                absorption = new GaussianSumSpectrum(530, 15, 0.95f, 500, 12, 0.4f);
                emission = new GaussianSumSpectrum(555, 15, 1, 588, 20, 0.35f);
                quantumYield = 0.95f;
                return true;
            case "rhodamineb":
                absorption = new GaussianSumSpectrum(554, 16, 0.95f, 520, 14, 0.35f);
                emission = new GaussianSumSpectrum(578, 17, 1, 612, 22, 0.3f);
                quantumYield = 0.65f;
                return true;
            case "brightener":
                absorption = new GaussianSumSpectrum(365, 22, 0.9f, 392, 15, 0.5f);
                emission = new GaussianSumSpectrum(435, 20, 1, 462, 24, 0.5f);
                quantumYield = 0.85f;
                return true;
            case "highlighteryellow":
                // a yellow highlighter (a pyranine-like dye): it takes in violet and blue and gives out yellow-green
                absorption = new GaussianSumSpectrum(405, 20, 0.9f, 455, 26, 1.0f);
                emission = new GaussianSumSpectrum(510, 22, 1, 545, 28, 0.45f);
                quantumYield = 0.75f;
                return true;
            case "highlightergreen":
                absorption = new GaussianSumSpectrum(425, 22, 0.9f, 475, 22, 0.95f);
                emission = new GaussianSumSpectrum(520, 20, 1, 555, 26, 0.35f);
                quantumYield = 0.7f;
                return true;
            case "highlighterorange":
                absorption = new GaussianSumSpectrum(500, 30, 0.9f, 540, 24, 0.8f);
                emission = new GaussianSumSpectrum(575, 20, 1, 610, 28, 0.4f);
                quantumYield = 0.65f;
                return true;
            case "highlighterpink":
                // a pink highlighter (a rhodamine-like dye)
                absorption = new GaussianSumSpectrum(530, 22, 0.95f, 565, 18, 0.7f);
                emission = new GaussianSumSpectrum(590, 18, 1, 630, 28, 0.35f);
                quantumYield = 0.55f;
                return true;
            case "hivisyellow":
                // the yellow-green of safety vests and tennis balls
                absorption = new GaussianSumSpectrum(420, 26, 0.9f, 465, 30, 1.0f);
                emission = new GaussianSumSpectrum(515, 24, 1, 550, 30, 0.5f);
                quantumYield = 0.8f;
                return true;
            case "quinine":
                // quinine (tonic water): it takes in the near ultraviolet (the band is at 350 nm, and its tail reaches 390 nm) and gives out a broad blue
                absorption = new GaussianSumSpectrum(350, 24, 0.95f, 330, 16, 0.5f);
                emission = new GaussianSumSpectrum(450, 32, 1, 485, 40, 0.35f);
                quantumYield = 0.55f;
                return true;
            case "amber":
                // (amber) fossil resin: it takes in the near ultraviolet and violet (the band is broad, 340 to 420 nm) and gives out a broad blue-green, strongest around 500 nm
                absorption = new GaussianSumSpectrum(350, 30, 0.9f, 405, 32, 0.55f);
                emission = new GaussianSumSpectrum(475, 38, 0.6f, 515, 48, 1);
                quantumYield = 0.3f;
                return true;
            case "uranyl":
                // the uranyl ion (uranium glass): the violet and blue are absorbed, and the green comes out in the lines of the ion
                absorption = new GaussianSumSpectrum(405, 26, 0.9f, 425, 18, 0.7f, 450, 14, 0.4f);
                emission = new GaussianSumSpectrum(488, 5, 0.5f, 509, 5, 0.85f, 521, 5, 1, 545, 6, 0.8f, 572, 7, 0.35f);
                quantumYield = 0.6f;
                return true;
            case "zincsulfide":
                // (phosphors) copper-doped zinc sulphide, the glow-in-the-dark of the old toys: charges in the violet and blue, glows green
                absorption = new GaussianSumSpectrum(360, 40, 0.9f, 420, 36, 0.55f);
                emission = new GaussianSumSpectrum(530, 38, 1);
                quantumYield = 0.5f;
                return true;
            case "strontiumaluminate":
                // europium and dysprosium doped strontium aluminate, the long-lasting green
                absorption = new GaussianSumSpectrum(365, 45, 0.9f, 420, 40, 0.6f);
                emission = new GaussianSumSpectrum(520, 34, 1);
                quantumYield = 0.7f;
                return true;
            case "calciumsulfide":
                // bismuth doped calcium sulphide, a violet-blue glow
                absorption = new GaussianSumSpectrum(380, 40, 0.9f, 340, 30, 0.5f);
                emission = new GaussianSumSpectrum(450, 30, 1);
                quantumYield = 0.5f;
                return true;
            case "calciumsulfideeu":
                // europium doped calcium sulphide, a red glow
                absorption = new GaussianSumSpectrum(450, 60, 0.9f, 400, 40, 0.5f);
                emission = new GaussianSumSpectrum(650, 30, 1);
                quantumYield = 0.55f;
                return true;
            case "daylightorange":
                absorption = new GaussianSumSpectrum(535, 38, 0.9f);
                emission = new GaussianSumSpectrum(602, 24, 1, 645, 30, 0.3f);
                quantumYield = 0.8f;
                return true;
            }
            absorption = null;
            emission = null;
            quantumYield = 0;
            return false;
        }
    }

    // FluorescentBxDF Definition: a Lambertian surface whose scattering is a matrix over the wavelengths
    public sealed unsafe class FluorescentBxDF : BxDF
    {
        public FluorescentBxDF(SpectralMatrix matrix)
        {
            this.matrix = matrix;
        }

        public SpectralMatrix matrix;
        // The integrators that carry the matrices set it: f is then the Lambertian 1 / pi of every wavelength alike, and the matrix is theirs to
        // apply (a BxDF cannot mix wavelengths). Where it is not set (a BSDF that another material wraps) f is the diagonal of the matrix over pi.
        public bool transfer;

        // The fluorescent BxDF of a BSDF, or null
        public static FluorescentBxDF Of(BSDF bsdf)
        {
            return bsdf ? bsdf.GetBxDF() as FluorescentBxDF : null;
        }

        public override BxDFFlags Flags() { return BxDFFlags.DiffuseReflection; }

        public override SampledSpectrum f(Vector3f wo, Vector3f wi, TransportMode mode)
        {
            if (!SameHemisphere(wo, wi))
            {
                return new SampledSpectrum(0f);
            }
            return transfer ? new SampledSpectrum(InvPi, InvPi, InvPi, 0) : matrix.DiagonalOf() * InvPi;
        }

        public override pstd.optional<BSDFSample> Sample_f(Vector3f wo, Float uc, Point2f u, TransportMode mode, BxDFReflTransFlags sampleFlags)
        {
            if ((sampleFlags & BxDFReflTransFlags.Reflection) == 0)
            {
                return default;
            }
            Vector3f wi = SampleCosineHemisphere(u);
            if (wo.z < 0)
            {
                wi.z *= -1;
            }
            Float pdf = CosineHemispherePDF(AbsCosTheta(wi));
            SampledSpectrum value = transfer ? new SampledSpectrum(InvPi, InvPi, InvPi, 0) : matrix.DiagonalOf() * InvPi;
            return new BSDFSample(value, wi, pdf, BxDFFlags.DiffuseReflection);
        }

        public override Float PDF(Vector3f wo, Vector3f wi, TransportMode mode, BxDFReflTransFlags sampleFlags)
        {
            if ((sampleFlags & BxDFReflTransFlags.Reflection) == 0 || !SameHemisphere(wo, wi))
            {
                return 0;
            }
            return CosineHemispherePDF(AbsCosTheta(wi));
        }

        public override void Regularize() { }

        public override string ToString() { return StringPrintf("[ FluorescentBxDF matrix: %s ]", matrix); }
    }

    // FluorescentMaterial Definition
    public sealed unsafe class FluorescentMaterial : Material
    {
        public override BSDF GetBSDF(MaterialEvalContext ctx, ref SampledWavelengths lambda)
        {
            SampledSpectrum r = Clamp(reflectance.Evaluate(ctx, lambda), 0, 1);
            SpectralMatrix matrix = fluorophore.Matrix(r, lambda);
            if (decay != null && Phosphorescence.Active)
            {
                matrix = fluorophore.ConversionMatrix(charge * decay.At(Phosphorescence.Time), lambda);
            }
            FluorescentBxDF bxdf = new FluorescentBxDF(matrix);
            return new BSDF(ctx.n, ctx.ns, ctx.dpdus, bxdf);
        }

        public override FloatTexture GetDisplacement() { return displacement; }
        public override Image GetNormalMap() { return normalMap; }
        public override bool HasSubsurfaceScattering() { return false; }

        public override BSSRDF GetBSSRDF(MaterialEvalContext ctx, ref SampledWavelengths lambda)
        {
            return null;
        }

        public override string ToString() { return "[ FluorescentMaterial ]"; }

        public static FluorescentMaterial Create(TextureParameterDictionary parameters, Image normalMap, FileLoc loc, bool phosphor = false)
        {
            FluorescentMaterial m = new FluorescentMaterial();
            if (phosphor)
            {
                m.decay = PhosphorDecay.Create(parameters, loc);
                m.charge = parameters.GetOneFloat("charge", 1f);
                if (m.charge < 0 || m.charge > 1)
                {
                    ErrorExit(loc, "\"phosphorescent\": \"charge\" is between 0 and 1 (how far the phosphor was charged by the lights before they went off).");
                }
            }
            else
            {
                Fluorescence.nonPhosphor++;
            }
            m.reflectance = parameters.GetSpectrumTexture("reflectance", null, SpectrumType.Albedo);
            if (m.reflectance == null)
            {
                m.reflectance = new SpectrumConstantTexture(new ConstantSpectrum(0.5f));
            }
            string name = parameters.GetOneString("fluorophore", phosphor ? parameters.GetOneString("phosphor", "zincsulfide") : "none");
            Spectrum absorption = parameters.GetOneSpectrum("absorption", null, SpectrumType.Unbounded);
            Spectrum emission = parameters.GetOneSpectrum("emission", null, SpectrumType.Unbounded);
            Float yield = parameters.GetOneFloat("quantumyield", -1f);
            Float concentration = parameters.GetOneFloat("concentration", 1f);
            if (name != "none")
            {
                if (!Fluorophore.Preset(name, out Spectrum presetAbsorption, out Spectrum presetEmission, out Float presetYield))
                {
                    ErrorExit(loc, StringPrintf("\"fluorescent\": the fluorophore \"%s\" is unknown (\"chlorophyll\", \"fluorescein\", \"rhodamine6g\", \"rhodamineb\", \"brightener\", \"daylightorange\", \"highlighteryellow\", \"highlightergreen\", \"highlighterorange\", \"highlighterpink\", \"hivisyellow\", \"quinine\", \"uranyl\", \"zincsulfide\", \"strontiumaluminate\", \"calciumsulfide\", \"calciumsulfideeu\", \"none\").", name));
                }
                if (absorption == null)
                {
                    absorption = presetAbsorption;
                }
                if (emission == null)
                {
                    emission = presetEmission;
                }
                if (yield < 0)
                {
                    yield = presetYield;
                }
            }
            if (absorption == null || emission == null)
            {
                ErrorExit(loc, "\"fluorescent\": give a \"fluorophore\" or both \"absorption\" and \"emission\".");
            }
            if (yield < 0)
            {
                yield = 1;
            }
            if (yield > 1)
            {
                ErrorExit(loc, "\"fluorescent\": \"quantumyield\" is at most 1 (photons emitted over photons absorbed).");
            }
            m.fluorophore = new Fluorophore(absorption, emission, yield, concentration);
            m.displacement = parameters.GetFloatTextureOrNull("displacement");
            m.normalMap = normalMap;
            // Three live wavelengths for the whole render (the matrices are 3 by 3)
            Fluorescence.Enable();
            return m;
        }

        private SpectrumTexture reflectance;
        private Fluorophore fluorophore;
        // (phosphorescence) The decay of the afterglow (null for a fluorescent material) and how far the phosphor was charged (0 to 1)
        private PhosphorDecay decay;
        private Float charge = 1;
        private FloatTexture displacement;
        private Image normalMap;
    }

    // Fluorescence Definition: whether the scene has fluorescent materials, and what that asks of the integrators
    public static class Fluorescence
    {
        public static bool Active;
        // (phosphorescence) The fluorescent materials and media that are not phosphors: with the lights off, they would glow with nothing to charge them
        public static int nonPhosphor;

        public static void Enable()
        {
            Active = true;
            SpectralLanes = 3;
        }

        // For the tests: the four wavelengths of the other scenes again
        public static void Disable()
        {
            Active = false;
            nonPhosphor = 0;
            Phosphorescence.Active = false;
            Phosphorescence.Time = -1;
            SpectralLanes = 4;
        }

        // The strategies that connect through surfaces other than the vertex they start from do not carry the matrices of those surfaces
        public static void CheckOptions(ParameterDictionary parameters, FileLoc loc)
        {
            Phosphorescence.Configure(parameters, loc);
            if (!Active)
            {
                return;
            }
            foreach (string option in new string[] { "nnee", "snee", "omvnee", "sms", "specularnee", "proxytracing" })
            {
                if (parameters.GetOneBool(option, false))
                {
                    ErrorExit(loc, StringPrintf("The scene has fluorescent materials: \"%s\" connects through other surfaces than the one it starts from, and cannot carry their matrices.", option));
                }
            }
        }

        // The integrators that the matrices are carried by
        public static void CheckIntegrator(string name, FileLoc loc)
        {
            if (!Active)
            {
                return;
            }
            if (name != "volpath" && name != "integralvolpath" && name != "bdpt" && name != "integralbdpt")
            {
                ErrorExit(loc, StringPrintf("The scene has fluorescent materials, which the integrator \"%s\" cannot render (the light is a vector of wavelengths there): use \"volpath\", \"integralvolpath\", \"bdpt\" or \"integralbdpt\".", name));
            }
            if (SpectralLineSampling.Active || EmitterWavelengthSampling.Active)
            {
                ErrorExit(loc, "Fluorescent materials need the wavelengths of the film to be sampled by the visible density alone: the scene has line spectra or emitter wavelength sampling.");
            }
        }
    }

}  // namespace pbrt
