// (not in pbrt-v4) photoelastic.cs
//
// Material "photoelastic": a clear plate of plastic or glass under stress. Stress makes it birefringent (the photoelastic effect):
// the principal stress axes become the fast and the slow axis of a wave plate, and the retardation is, by the stress-optic law,
//
//     delta (nm) = C (Brewster) * sigma (MPa) * t (mm)
//
// (the difference of the principal stresses sigma, the thickness t, the stress-optic coefficient C in Brewsters, 1e-12 per pascal: the
// factors of the units cancel). Between crossed polarisers the plate shows the isochromatic fringes of photoelasticity: the colour at
// a point is that of the retardation delta, as the colours of a Michel-Levy chart, with the black isoclinic where a principal axis is
// along a polariser. The light goes straight through, as through pbrt's thin dielectric, and the plate acts on its Stokes vector
// as one exact Mueller matrix per wavelength, from the Jones matrix diag(1, exp(i 2 pi delta / (lambda cos theta))) in the axes of the
// stress and the (1 - F_s, 1 - F_p) transmission of the two faces (as the optical slab, opticalslab.cs).
//
//   MakeNamedMaterial "plastic" "string type" "photoelastic" "string preset" "polycarbonate" "float thickness" 2
//        "texture stress" "stressmap" "texture stressangle" "anglemap"
//
// "stress" (MPa, a float texture, default 0: the difference of the principal stresses), "stressangle" (degrees from the tangent, dpdu, of
// the surface, counterclockwise from the side of the normal; a float texture, the direction of the larger principal stress, which is
// the slow axis for a positive coefficient), "thickness" (mm), "string preset" or "float stressoptic" (Brewster): polycarbonate 72,
// epoxy 55, glass 2.7, pmma -4.5, polystyrene -48; "eta" (1.58 for polycarbonate; as the index of the preset when not given).
// "retardation" (nm, a float texture, default 0) is added to the one of the stress (a molded-in retardation, a stretched film).
//
// What it leaves out. The retardation does not change with the wavelength (the dispersion of the stress-optic coefficient is a few percent
// over the visible); the axes are taken in the plane of the plate, as the optical slab takes them; light that reflects between the faces
// is the intensity ladder of the thin sheet.
#pragma warning disable CS1591
using System;
using System.Numerics;
using static pbrt.pbrt;
using Attenuation = pbrt.PolarisedLightSystem.Attenuation;

namespace pbrt
{
    public sealed unsafe class PhotoelasticBxDF : BxDF
    {
        public PhotoelasticBxDF()
        {
        }

        // retardation: the nm of path difference between the slow and the fast axis at normal incidence (negative: the axes are exchanged);
        // wavelengths: nm, for each wavelength of the path; axis: the angle of the fast axis from the tangent, in radians
        public PhotoelasticBxDF(Float eta, Float retardation, SampledSpectrum wavelengths, Float axis)
        {
            this.eta = eta;
            this.retardation = retardation;
            this.wavelengths = wavelengths;
            this.axis = axis;
        }

        public static string Name()
        {
            return "PhotoelasticBxDF";
        }

        public override string ToString()
        {
            return StringPrintf("[ PhotoelasticBxDF eta: %f retardation: %f nm ]", eta, retardation);
        }

        public override BxDFFlags Flags()
        {
            return BxDFFlags.Reflection | BxDFFlags.Transmission | BxDFFlags.Specular;
        }

        public override void Regularize()
        {
        }

        public override bool HasMuellerMatrix()
        {
            return true;
        }

        // The enter end of the light that goes through: its direction of propagation and the normal on that side, as the frames of the
        // polarised integrator have them (Attenuation.Scattered)
        private void EnterEnd(Vector3f wo, TransportMode mode, Vector3f* direction, Vector3f* normal)
        {
            Float side = wo.z > 0 ? 1 : -1;
            if (mode == TransportMode.Radiance)
            {
                // (the light goes from wi = -wo to wo: it arrives along wo, on the side of -wo)
                *direction = wo;
                *normal = new Vector3f(0, 0, -side);
            }
            else
            {
                *direction = -wo;
                *normal = new Vector3f(0, 0, side);
            }
        }

        // The Mueller matrix of the light that goes through for each wavelength of the path: the first element is what unpolarised light
        // keeps. a is the mean transmission of the inside alone.
        private void Transmission(Vector3f wo, TransportMode mode, double[][] matrices, SampledSpectrum* transmitted, SampledSpectrum* inside, Float* cosInside)
        {
            Float cosine = std.abs(wo.z);
            Float Fs, Fp, Ds, Dp;
            FrDielectricPolarised(cosine, eta, out Fs, out Fp, out Ds, out Dp);
            *cosInside = SafeSqrt(1 - (1 - cosine * cosine) / (eta * eta));
            Vector3f direction, normal;
            EnterEnd(wo, mode, &direction, &normal);
            Vector3f reference = Cross(normal, direction);
            PolarisationFrame frame = default;
            frame.SetFromZX(direction, LengthSquared(reference) == 0 ? new Vector3f(1, 0, 0) : reference);
            Vector3f firstAxis = new Vector3f(std.cos(axis), std.sin(axis), 0);
            double psi = std.atan2((double)(Dot(firstAxis, frame.y)), Dot(firstAxis, frame.x));
            *transmitted = new SampledSpectrum(0f);
            *inside = new SampledSpectrum(1f);
            double[] mm = new double[16];
            for (int c = 0; c < NSpectrumSamples; ++c)
            {
                // (the phase between the two axes, for the longer path of an oblique ray; the slab is clear)
                double phase = *cosInside > 0 ? 2 * Math.PI * retardation / (wavelengths[c] * *cosInside) : 0;
                Complex j00 = Complex.One, j01 = Complex.Zero, j10 = Complex.Zero, j11 = Complex.FromPolarCoordinates(1, phase);
                Complex k00, k01, k10, k11;
                SlabJones.Rotated(psi, j00, j01, j10, j11, &k00, &k01, &k10, &k11);
                // (the faces)
                double ts = 1 - Fs, tp = 1 - Fp;
                k00 *= ts;
                k01 *= ts;
                k10 *= tp;
                k11 *= tp;
                SlabJones.Mueller(k00, k01, k10, k11, matrices[c]);
                (*transmitted)[c] = (Float)matrices[c][0];
            }
        }

        // The thin sheet of the ladder with the mean transmission of the inside, for the light that is reflected and for the factor that the
        // reflections add to what goes through
        private ThinSheetBxDF Sheet(SampledSpectrum inside, Float cosInside)
        {
            SampledSpectrum colour = new SampledSpectrum(0f);
            for (int c = 0; c < NSpectrumSamples; ++c)
            {
                colour[c] = cosInside > 0 ? std.pow(std.max<Float>(inside[c], 0f), cosInside) : 0;
            }
            return new ThinSheetBxDF(eta, 0, 0, colour);
        }

        // What the slab reflects and transmits of light that is not polarised
        private void Lobes(Vector3f wo, TransportMode mode, double[][] matrices, out SampledSpectrum R, out SampledSpectrum T, out ThinSheetBxDF sheet)
        {
            SampledSpectrum transmitted, inside;
            Float cosInside;
            Transmission(wo, mode, matrices, &transmitted, &inside, &cosInside);
            sheet = Sheet(inside, cosInside);
            SampledSpectrum sheetR, sheetT;
            sheet.Sheet(std.abs(wo.z), &sheetR, &sheetT);
            Float Fs, Fp, Ds, Dp;
            FrDielectricPolarised(std.abs(wo.z), eta, out Fs, out Fp, out Ds, out Dp);
            R = sheetR;
            T = new SampledSpectrum(0f);
            for (int c = 0; c < NSpectrumSamples; ++c)
            {
                // (the reflections between the faces add the ladder to the first order of each polarisation)
                double ts2 = (1 - Fs) * (1 - Fs), tp2 = (1 - Fp) * (1 - Fp), i2 = (double)inside[c] * inside[c];
                double ladderS = 1 - (double)Fs * Fs * i2, ladderP = 1 - (double)Fp * Fp * i2;
                double first = ts2 + tp2;
                T[c] = first > 0 && ladderS > 0 && ladderP > 0 ? (Float)(transmitted[c] * (ts2 / ladderS + tp2 / ladderP) / first) : 0f;
            }
        }

        private static double[][] Storage()
        {
            double[][] m = new double[NSpectrumSamples][];
            for (int c = 0; c < NSpectrumSamples; ++c)
            {
                m[c] = new double[16];
            }
            return m;
        }

        // The Mueller matrix of the light that goes through, with a first element of 1 (the value of f carries the rest)
        private bool Matrix(BSDF bsdf, Vector3f wo, Vector3f wi, TransportMode mode, double[][] matrices, out Attenuation matrix)
        {
            matrix = default;
            SampledSpectrum[] e = new SampledSpectrum[16];
            for (int k = 0; k < 16; ++k)
            {
                e[k] = new SampledSpectrum(0f);
                for (int c = 0; c < NSpectrumSamples; ++c)
                {
                    if (!(matrices[c][0] > 0))
                    {
                        return false;
                    }
                    e[k][c] = (Float)(matrices[c][k] / matrices[c][0]);
                }
            }
            Float side = wo.z > 0 ? 1 : -1;
            Vector3f normalAtWo = new Vector3f(0, 0, side), normalAtWi = new Vector3f(0, 0, -side);
            matrix = new Attenuation(new MuellerMatrix(e[0], e[1], e[2], e[3], e[4], e[5], e[6], e[7], e[8], e[9], e[10], e[11], e[12], e[13], e[14], e[15]));
            matrix = matrix.Scattered(bsdf.LocalToRender(wo), bsdf.LocalToRender(wi), bsdf.LocalToRender(normalAtWo), bsdf.LocalToRender(normalAtWi), mode == TransportMode.Radiance);
            return !matrix.HasNaNs();
        }

        public override SampledSpectrum f(Vector3f wo, Vector3f wi, TransportMode mode)
        {
            return new SampledSpectrum(0f);
        }

        public override Float PDF(Vector3f wo, Vector3f wi, TransportMode mode, BxDFReflTransFlags sampleFlags)
        {
            return 0;
        }

        private bool Choose(Vector3f wo, TransportMode mode, Float uc, BxDFReflTransFlags sampleFlags, double[][] matrices, out bool reflect, out Float chosen,
                            out SampledSpectrum R, out SampledSpectrum T, out ThinSheetBxDF sheet)
        {
            reflect = false;
            chosen = 0;
            Lobes(wo, mode, matrices, out R, out T, out sheet);
            Float pr = (sampleFlags & BxDFReflTransFlags.Reflection) != 0 ? R.Average() : 0;
            Float pt = (sampleFlags & BxDFReflTransFlags.Transmission) != 0 ? T.Average() : 0;
            if (wo.z == 0 || (pr == 0 && pt == 0))
            {
                return false;
            }
            reflect = uc < pr / (pr + pt);
            chosen = (reflect ? pr : pt) / (pr + pt);
            return true;
        }

        public override pstd.optional<BSDFSample> Sample_f(Vector3f wo, Float uc, Point2f u, TransportMode mode, BxDFReflTransFlags sampleFlags)
        {
            double[][] matrices = Storage();
            bool reflect;
            Float chosen;
            SampledSpectrum R, T;
            ThinSheetBxDF sheet;
            if (!Choose(wo, mode, uc, sampleFlags, matrices, out reflect, out chosen, out R, out T, out sheet))
            {
                return default;
            }
            Float cosine = std.abs(wo.z);
            Float side = reflect ? (wo.z > 0 ? 1 : -1) : (wo.z > 0 ? -1 : 1);
            Vector3f wi = new Vector3f(-wo.x, -wo.y, side * cosine);
            return new BSDFSample((reflect ? R : T) / cosine, wi, chosen, reflect ? BxDFFlags.SpecularReflection : BxDFFlags.SpecularTransmission);
        }

        public override SampledSpectrum f(BSDF bsdf, Vector3f wo, Vector3f wi, TransportMode mode, out bool polarised, out Attenuation matrix)
        {
            polarised = false;
            matrix = default;
            return new SampledSpectrum(0f);
        }

        public override pstd.optional<BSDFSample> Sample_f(BSDF bsdf, Vector3f wo, Float uc, Point2f u, TransportMode mode, BxDFReflTransFlags sampleFlags,
                                                           out bool polarised, out Attenuation matrix)
        {
            polarised = false;
            matrix = default;
            double[][] matrices = Storage();
            bool reflect;
            Float chosen;
            SampledSpectrum R, T;
            ThinSheetBxDF sheet;
            if (!Choose(wo, mode, uc, sampleFlags, matrices, out reflect, out chosen, out R, out T, out sheet))
            {
                return default;
            }
            if (reflect)
            {
                // (the front face and the ladder of the thin sheet, with the polarisation of the sheet)
                pstd.optional<BSDFSample> mirrored = sheet.Sample_f(bsdf, wo, 0.5f, u, mode, BxDFReflTransFlags.Reflection, out polarised, out matrix);
                if (!mirrored)
                {
                    return default;
                }
                BSDFSample s = mirrored.value();
                return new BSDFSample(s.f, s.wi, s.pdf * chosen, s.flags);
            }
            Float cosine = std.abs(wo.z);
            Vector3f wi = new Vector3f(-wo.x, -wo.y, (wo.z > 0 ? -1 : 1) * cosine);
            polarised = Matrix(bsdf, wo, wi, mode, matrices, out matrix);
            return new BSDFSample(T / cosine, wi, chosen, BxDFFlags.SpecularTransmission);
        }

        private Float eta = 1.55f, retardation = 0, axis = 0;
        private SampledSpectrum wavelengths;
    }

    public sealed unsafe class PhotoelasticMaterial : Material
    {
        public override BSDF GetBSDF(MaterialEvalContext ctx, ref SampledWavelengths lambda)
        {
            Float sigma = stress.Evaluate(ctx);
            Float delta = coefficient * sigma * thickness + extraRetardation.Evaluate(ctx);
            Float angle = stressAngle.Evaluate(ctx) * (Float)Math.PI / 180;
            SampledSpectrum wavelengths = new SampledSpectrum(0f);
            for (int c = 0; c < NSpectrumSamples; ++c)
            {
                wavelengths[c] = lambda[c];
            }
            PhotoelasticBxDF bxdf = new PhotoelasticBxDF(eta, delta, wavelengths, angle);
            return new BSDF(ctx.n, ctx.ns, ctx.dpdus, bxdf);
        }

        public static string Name()
        {
            return "PhotoelasticMaterial";
        }

        public override FloatTexture GetDisplacement()
        {
            return displacement;
        }

        public override Image GetNormalMap()
        {
            return normalMap;
        }

        public override bool HasSubsurfaceScattering()
        {
            return false;
        }

        public override BSSRDF GetBSSRDF(MaterialEvalContext ctx, ref SampledWavelengths lambda)
        {
            return null;
        }

        public override string ToString()
        {
            return StringPrintf("[ PhotoelasticMaterial thickness: %f mm C: %f B ]", thickness, coefficient);
        }

        public static PhotoelasticMaterial Create(TextureParameterDictionary parameters, Image normalMap, FileLoc loc)
        {
            PhotoelasticMaterial m = new PhotoelasticMaterial();
            string preset = parameters.GetOneString("preset", "polycarbonate");
            Float presetCoefficient, presetEta;
            switch (preset)
            {
                case "polycarbonate": presetCoefficient = 72; presetEta = 1.586f; break;
                case "epoxy": presetCoefficient = 55; presetEta = 1.55f; break;
                case "glass": presetCoefficient = 2.7f; presetEta = 1.52f; break;
                case "pmma": presetCoefficient = -4.5f; presetEta = 1.49f; break;
                case "polystyrene": presetCoefficient = -48; presetEta = 1.59f; break;
                default:
                    ErrorExit(loc, StringPrintf("%s: unknown \"preset\" of \"photoelastic\": polycarbonate, epoxy, glass, pmma or polystyrene.", preset));
                    return null;
            }
            m.coefficient = parameters.GetOneFloat("stressoptic", presetCoefficient);
            m.eta = parameters.GetOneFloat("eta", presetEta);
            m.thickness = parameters.GetOneFloat("thickness", 2f);
            if (!(m.thickness > 0) || !(m.eta >= 1))
            {
                ErrorExit(loc, "\"photoelastic\": \"thickness\" (mm) must be positive and \"eta\" at least one.");
            }
            m.stress = parameters.GetFloatTexture("stress", 0f);
            m.stressAngle = parameters.GetFloatTexture("stressangle", 0f);
            m.extraRetardation = parameters.GetFloatTexture("retardation", 0f);
            m.displacement = parameters.GetFloatTextureOrNull("displacement");
            m.normalMap = normalMap;
            return m;
        }

        private FloatTexture stress, stressAngle, extraRetardation, displacement;
        private Image normalMap;
        private Float coefficient, eta, thickness;
    }
}
