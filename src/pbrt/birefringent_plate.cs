// (not in pbrt-v4) birefringent_plate.cs
//
// Material "birefringentplate": a thin plate of a uniaxial crystal (see birefringent.cs for the parameters). The light goes straight
// through, as through pbrt's thin dielectric, and the plate acts on its Stokes vector as one exact Mueller matrix per wavelength: the
// Jones matrix
//     J = T_out . diag (exp (i phi_o) a_o, exp (i phi_e) a_e) . T_in
// where T_in (2 x 2, the s and p fields of the air into the ordinary and extraordinary fields of the crystal) and T_out (back to s and p
// at the other face) are the solution of the boundary conditions of the crystal at the angle of the light and the direction of the axis, phi_m = 2 pi Re (k_z,m) d / lambda
// is the phase of the mode m through the thickness d, and a_m the absorption along the ray. The retardance, the change of the
// retardance with the angle of the light and with the direction of the axis, the fast axis and the Fresnel losses of the two modes
// are all in it; nothing is a model of a wave plate. Its first element is the intensity that unpolarised light keeps.
// The light that the front face reflects has the Jones matrix of the crystal reflection (with the conversion of s into p that an axis
// that is tilted gives).
#pragma warning disable CS1591
using System;
using System.Collections.Generic;
using System.Numerics;
using static pbrt.pbrt;
using Attenuation = pbrt.PolarisedLightSystem.Attenuation;

namespace pbrt
{
    public sealed unsafe class BirefringentPlateBxDF : BxDF
    {
        public BirefringentPlateBxDF()
        {
        }

        // outside: the index of the medium; no, ne: the indices for each wavelength of the path; wavelengths in nm; axis: the unit vector in the local frame;
        // thickness in mm; absorption of each mode in 1/mm
        public BirefringentPlateBxDF(Float outside, SampledSpectrum no, SampledSpectrum ne, SampledSpectrum wavelengths, Vector3f axis, Float thickness,
                                     SampledSpectrum absorptionOrdinary, SampledSpectrum absorptionExtraordinary)
        {
            this.outside = outside;
            this.no = no;
            this.ne = ne;
            this.wavelengths = wavelengths;
            this.axis = Normalize(axis);
            this.thickness = thickness;
            this.absorptionOrdinary = absorptionOrdinary;
            this.absorptionExtraordinary = absorptionExtraordinary;
        }

        public static string Name()
        {
            return "BirefringentPlateBxDF";
        }

        public override string ToString()
        {
            return StringPrintf("[ BirefringentPlateBxDF thickness: %f mm ]", thickness);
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

        // ---- helpers ----
        private static Vector3f StokesAxis(Vector3f normal, Vector3f direction)
        {
            Vector3f a = Cross(normal, direction);
            return LengthSquared(a) == 0 ? new Vector3f(1, 0, 0) : a;
        }

        private static void FrameVectors(Vector3f direction, Vector3f normal, out double[] x, out double[] y)
        {
            PolarisationFrame frame = default;
            frame.SetFromZX(direction, StokesAxis(normal, direction));
            x = new double[] { frame.x.x, frame.x.y, frame.x.z };
            y = new double[] { frame.y.x, frame.y.y, frame.y.z };
        }

        private static double Dot3(double[] a, double[] b)
        {
            return a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
        }

        // The unit vector of the electric field of a wave (a propagating one: real), with the z of the frame flipped when mirrored
        private static double[] FieldDirection(UniaxialWave w, bool mirror)
        {
            double[] e = { w.E[0].Real, w.E[1].Real, w.E[2].Real };
            double length = std.sqrt(e[0] * e[0] + e[1] * e[1] + e[2] * e[2]);
            return new double[] { e[0] / length, e[1] / length, (mirror ? -1 : 1) * e[2] / length };
        }

        private void EnterEnd(Vector3f wo, TransportMode mode, Vector3f* direction, Vector3f* normal)
        {
            Float side = wo.z > 0 ? 1 : -1;
            if (mode == TransportMode.Radiance)
            {
                *direction = wo;
                *normal = new Vector3f(0, 0, -side);
            }
            else
            {
                *direction = -wo;
                *normal = new Vector3f(0, 0, side);
            }
        }

        // The Jones matrix in the frame whose basis vectors (local space) are x and y, for the light that travels along direction
        // (local space) through the plate, and the Jones matrix of the reflection with the enter frame (xIn, yIn) of the light that
        // arrives along directionIn and the exit frame (xOut, yOut) along directionOut. Also the mean internal reflectance and the mean
        // intensity factor of one pass of the plate.
        private void Matrices(int c, Vector3f travel, double[] xT, double[] yT, Vector3f travelIn, double[] xIn, double[] yIn, double[] xOut, double[] yOut,
                              out Complex[,] transmission, out Complex[,] reflection, out double scalarTransmission, out double scalarReflection)
        {
            bool mirror = travel.z > 0;
            double mz = mirror ? -1 : 1;
            double[] axisCanonical = { axis.x, axis.y, mz * axis.z };
            double[] axisExit = { axis.x, axis.y, -mz * axis.z };
            UniaxialInterface entry = new UniaxialInterface(outside, no[c], ne[c], axisCanonical);
            UniaxialInterface exit = new UniaxialInterface(outside, no[c], ne[c], axisExit);
            double[] kt = { outside * travel.x, outside * travel.y, 0 };
            double[] kt2 = { outside * travelIn.x, outside * travelIn.y, 0 };
            double[] e1 = { xT[0], xT[1], mz * xT[2] }, e2 = { yT[0], yT[1], mz * yT[2] };

            transmission = new Complex[2, 2];
            reflection = new Complex[2, 2];
            scalarTransmission = 0;
            scalarReflection = 0;
            double[] modePass = new double[2];
            double[,] backReflection = new double[2, 2], frontReflection = new double[2, 2];
            double[] exitPower = new double[2], entryPower = new double[2];

            // refraction in
            UniaxialWave[] incident = new UniaxialWave[2];
            Complex[][] tIn = new Complex[2][];
            UniaxialWave[][] crystalWaves = new UniaxialWave[2][];
            for (int i = 0; i < 2; ++i)
            {
                UniaxialWave inc;
                UniaxialWave[] reflectedWaves, transmittedWaves;
                Complex[] r, t;
                entry.FromOutside(kt, i, out inc, out reflectedWaves, out transmittedWaves, out r, out t);
                incident[i] = inc;
                tIn[i] = t;
                crystalWaves[i] = transmittedWaves;
            }
            // the modes through the plate and out
            Complex[,] amplitudeOut = new Complex[2, 2];
            for (int m = 0; m < 2; ++m)
            {
                UniaxialWave mode = crystalWaves[0][m];
                if (!mode.Propagating)
                {
                    continue;
                }
                UniaxialWave inc;
                UniaxialWave[] reflectedWaves, transmittedWaves;
                Complex[] r, t;
                exit.FromInside(kt, m, out inc, out reflectedWaves, out transmittedWaves, out r, out t);
                double nanometres = thickness * 1e6;
                double phase = 2 * Math.PI * std.abs(mode.K[2].Real) * nanometres / wavelengths[c];
                double length = thickness / std.max(std.abs(mode.Direction[2]), 1e-6);
                double alpha = m == 0 ? absorptionOrdinary[c] : absorptionExtraordinary[c];
                double a = std.exp(-0.5 * alpha * length);
                // (the sign of the field vector of a mode is a convention of each interface: the amplitude of the mode at the exit is that of the entry
                // along the same field)
                double sign = Dot3(FieldDirection(mode, false), FieldDirection(inc, true)) >= 0 ? 1 : -1;
                Complex factor = Complex.FromPolarCoordinates(a, phase) * sign;
                for (int j = 0; j < 2; ++j)
                {
                    for (int i = 0; i < 2; ++i)
                    {
                        amplitudeOut[j, i] += t[j] * factor * tIn[i][m];
                    }
                }
                modePass[m] = a * a;
                // the power that each mode sends to the modes, and out, at the exit face (from inside) and at the entry face (from inside)
                for (int j = 0; j < 2; ++j)
                {
                    backReflection[j, m] = UniaxialInterface.Power(r[j], reflectedWaves[j]);
                    exitPower[m] += UniaxialInterface.Power(t[j], transmittedWaves[j]);
                }
                UniaxialWave incomingFront;
                UniaxialWave[] reflectedFrontWaves, transmittedFrontWaves;
                Complex[] rf, tf;
                entry.FromInside(kt, m, out incomingFront, out reflectedFrontWaves, out transmittedFrontWaves, out rf, out tf);
                for (int j = 0; j < 2; ++j)
                {
                    frontReflection[j, m] = UniaxialInterface.Power(rf[j], reflectedFrontWaves[j]);
                    entryPower[m] += UniaxialInterface.Power(tf[j], transmittedFrontWaves[j]);
                }
            }
            // (the exit problem is the mirror image of the entry one: its outgoing field vectors are mirrored back)
            double[][] outField = { FieldDirection(exit.IsotropicWave(kt, 1, 0), true), FieldDirection(exit.IsotropicWave(kt, 1, 1), true) };
            double[] incidentField0 = FieldDirection(incident[0], false), incidentField1 = FieldDirection(incident[1], false);
            double[][] incidentFields = { incidentField0, incidentField1 };
            double[][] basisIn = { e1, e2 };
            for (int l = 0; l < 2; ++l)
            {
                for (int k = 0; k < 2; ++k)
                {
                    Complex sum = 0;
                    for (int j = 0; j < 2; ++j)
                    {
                        for (int i = 0; i < 2; ++i)
                        {
                            sum += Dot3(outField[j], basisIn[l]) * amplitudeOut[j, i] * Dot3(basisIn[k], incidentFields[i]);
                        }
                    }
                    transmission[l, k] = sum;
                }
            }
            // reflection at the front face, in the frames of the reflection (mirrored by the travel direction of the light that arrives)
            bool mirrorIn = travelIn.z > 0;
            double mzIn = mirrorIn ? -1 : 1;
            UniaxialInterface front = new UniaxialInterface(outside, no[c], ne[c], new double[] { axis.x, axis.y, mzIn * axis.z });
            double[] f1 = { xIn[0], xIn[1], mzIn * xIn[2] }, f2 = { yIn[0], yIn[1], mzIn * yIn[2] };
            double[] g1 = { xOut[0], xOut[1], mzIn * xOut[2] }, g2 = { yOut[0], yOut[1], mzIn * yOut[2] };
            double[][] basisFront = { f1, f2 }, basisBack = { g1, g2 };
            UniaxialWave[] incidentWaves = new UniaxialWave[2];
            Complex[][] rFront = new Complex[2][];
            UniaxialWave[][] reflectedFront = new UniaxialWave[2][];
            for (int i = 0; i < 2; ++i)
            {
                UniaxialWave inc;
                UniaxialWave[] reflectedWaves, transmittedWaves;
                Complex[] r, t;
                front.FromOutside(kt2, i, out inc, out reflectedWaves, out transmittedWaves, out r, out t);
                incidentWaves[i] = inc;
                rFront[i] = r;
                reflectedFront[i] = reflectedWaves;
            }
            for (int l = 0; l < 2; ++l)
            {
                for (int k = 0; k < 2; ++k)
                {
                    Complex sum = 0;
                    for (int j = 0; j < 2; ++j)
                    {
                        for (int i = 0; i < 2; ++i)
                        {
                            sum += Dot3(FieldDirection(reflectedFront[i][j], false), basisBack[l]) * rFront[i][j] * Dot3(basisFront[k], FieldDirection(incidentWaves[i], false));
                        }
                    }
                    reflection[l, k] = sum;
                }
            }
            // The light that goes back and forth between the faces is an intensity, taken for each of the two polarisations that arrive
            for (int i = 0; i < 2; ++i)
            {
                double frontPower = UniaxialInterface.Power(rFront[i][0], reflectedFront[i][0]) + UniaxialInterface.Power(rFront[i][1], reflectedFront[i][1]);
                // The powers of the two modes that go down, summed over the trips between the faces: S = p0 + F A B A S
                double[] p0 = new double[2];
                for (int m = 0; m < 2; ++m)
                {
                    p0[m] = crystalWaves[i][m].Propagating ? UniaxialInterface.Power(tIn[i][m], crystalWaves[i][m]) : 0;
                }
                double[,] loop = new double[2, 2];
                for (int a1 = 0; a1 < 2; ++a1)
                {
                    for (int b1 = 0; b1 < 2; ++b1)
                    {
                        for (int k = 0; k < 2; ++k)
                        {
                            loop[a1, b1] += frontReflection[a1, k] * modePass[k] * backReflection[k, b1] * modePass[b1];
                        }
                    }
                }
                double d00 = 1 - loop[0, 0], d01 = -loop[0, 1], d10 = -loop[1, 0], d11 = 1 - loop[1, 1];
                double det = d00 * d11 - d01 * d10;
                double[] S = { p0[0], p0[1] };
                if (std.abs(det) > 1e-9)
                {
                    S[0] = (d11 * p0[0] - d01 * p0[1]) / det;
                    S[1] = (d00 * p0[1] - d10 * p0[0]) / det;
                }
                double transmitted = 0, up0 = 0, up1 = 0;
                for (int m = 0; m < 2; ++m)
                {
                    transmitted += S[m] * modePass[m] * exitPower[m];
                    up0 += backReflection[0, m] * modePass[m] * S[m];
                    up1 += backReflection[1, m] * modePass[m] * S[m];
                }
                double escaped = up0 * modePass[0] * entryPower[0] + up1 * modePass[1] * entryPower[1];
                scalarTransmission += 0.5 * transmitted;
                scalarReflection += 0.5 * (frontPower + escaped);
            }
        }

        // The Mueller matrices and the scalars of the transmission and the reflection for the light of a given wo
        public void Evaluate(Vector3f wo, TransportMode mode, double[][] mT, double[][] mR, out SampledSpectrum T, out SampledSpectrum R)
        {
            Vector3f travel, normal;
            EnterEnd(wo, mode, &travel, &normal);
            double[] xT, yT;
            FrameVectors(travel, normal, out xT, out yT);
            // the reflection: the wi is the mirror image of wo
            Vector3f wi = new Vector3f(-wo.x, -wo.y, wo.z);
            bool fromCamera = mode == TransportMode.Radiance;
            Vector3f directionExit = fromCamera ? wo : wi;
            Vector3f directionEnter = fromCamera ? -wi : -wo;
            Vector3f frameNormal = new Vector3f(0, 0, 1);
            double[] xIn, yIn, xOut, yOut;
            FrameVectors(directionEnter, frameNormal, out xIn, out yIn);
            FrameVectors(directionExit, frameNormal, out xOut, out yOut);
            T = new SampledSpectrum(0f);
            R = new SampledSpectrum(0f);
            for (int c = 0; c < NSpectrumSamples; ++c)
            {
                Complex[,] jt, jr;
                double scalarT, scalarR;
                Matrices(c, travel, xT, yT, directionEnter, xIn, yIn, xOut, yOut, out jt, out jr, out scalarT, out scalarR);
                SlabJones.Mueller(jt[0, 0], jt[0, 1], jt[1, 0], jt[1, 1], mT[c]);
                SlabJones.Mueller(jr[0, 0], jr[0, 1], jr[1, 0], jr[1, 1], mR[c]);
                T[c] = (Float)scalarT;
                R[c] = (Float)scalarR;
            }
        }

        public static double[][] Storage()
        {
            double[][] m = new double[NSpectrumSamples][];
            for (int c = 0; c < NSpectrumSamples; ++c)
            {
                m[c] = new double[16];
            }
            return m;
        }

        private bool Matrix(BSDF bsdf, Vector3f wo, Vector3f wi, TransportMode mode, bool reflect, double[][] matrices, out Attenuation matrix)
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
            matrix = new Attenuation(new MuellerMatrix(e[0], e[1], e[2], e[3], e[4], e[5], e[6], e[7], e[8], e[9], e[10], e[11], e[12], e[13], e[14], e[15]));
            Float side = wo.z > 0 ? 1 : -1;
            if (reflect)
            {
                Vector3f up = new Vector3f(0, 0, 1);
                matrix = matrix.Scattered(bsdf.LocalToRender(wo), bsdf.LocalToRender(wi), bsdf.LocalToRender(up), bsdf.LocalToRender(up), mode == TransportMode.Radiance);
            }
            else
            {
                matrix = matrix.Scattered(bsdf.LocalToRender(wo), bsdf.LocalToRender(wi), bsdf.LocalToRender(new Vector3f(0, 0, side)),
                                          bsdf.LocalToRender(new Vector3f(0, 0, -side)), mode == TransportMode.Radiance);
            }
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

        public override SampledSpectrum f(BSDF bsdf, Vector3f wo, Vector3f wi, TransportMode mode, out bool polarised, out Attenuation matrix)
        {
            polarised = false;
            matrix = default;
            return new SampledSpectrum(0f);
        }

        private bool Choose(Vector3f wo, TransportMode mode, Float uc, BxDFReflTransFlags sampleFlags, double[][] mT, double[][] mR, out bool reflect, out Float chosen,
                            out SampledSpectrum R, out SampledSpectrum T)
        {
            reflect = false;
            chosen = 0;
            Evaluate(wo, mode, mT, mR, out T, out R);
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
            double[][] mT = Storage(), mR = Storage();
            bool reflect;
            Float chosen;
            SampledSpectrum R, T;
            if (!Choose(wo, mode, uc, sampleFlags, mT, mR, out reflect, out chosen, out R, out T))
            {
                return default;
            }
            Float cosine = std.abs(wo.z);
            Vector3f wi = reflect ? new Vector3f(-wo.x, -wo.y, wo.z) : -wo;
            return new BSDFSample((reflect ? R : T) / cosine, wi, chosen, reflect ? BxDFFlags.SpecularReflection : BxDFFlags.SpecularTransmission);
        }

        public override pstd.optional<BSDFSample> Sample_f(BSDF bsdf, Vector3f wo, Float uc, Point2f u, TransportMode mode, BxDFReflTransFlags sampleFlags,
                                                           out bool polarised, out Attenuation matrix)
        {
            polarised = false;
            matrix = default;
            double[][] mT = Storage(), mR = Storage();
            bool reflect;
            Float chosen;
            SampledSpectrum R, T;
            if (!Choose(wo, mode, uc, sampleFlags, mT, mR, out reflect, out chosen, out R, out T))
            {
                return default;
            }
            Float cosine = std.abs(wo.z);
            Vector3f wi = reflect ? new Vector3f(-wo.x, -wo.y, wo.z) : -wo;
            polarised = Matrix(bsdf, wo, wi, mode, reflect, reflect ? mR : mT, out matrix);
            return new BSDFSample((reflect ? R : T) / cosine, wi, chosen, reflect ? BxDFFlags.SpecularReflection : BxDFFlags.SpecularTransmission);
        }

        private Float outside = 1, thickness = 1;
        private SampledSpectrum no, ne, wavelengths, absorptionOrdinary, absorptionExtraordinary;
        private Vector3f axis = new Vector3f(1, 0, 0);
    }

    public sealed unsafe class BirefringentPlateMaterial : Material
    {
        // The two indices at each wavelength of the path
        public static void Indices(string preset, Spectrum no, Spectrum ne, Float delta, Float noDefault, ref SampledWavelengths lambda, out SampledSpectrum ordinary, out SampledSpectrum extraordinary)
        {
            ordinary = new SampledSpectrum(0f);
            extraordinary = new SampledSpectrum(0f);
            for (int c = 0; c < NSpectrumSamples; ++c)
            {
                double o = noDefault, e = noDefault + delta;
                if (preset.Length > 0)
                {
                    CrystalIndices.Lookup(preset, lambda[c], out o, out e);
                }
                if (no != null)
                {
                    o = no.Evaluate(lambda[c]);
                    if (preset.Length == 0)
                    {
                        e = o + delta;
                    }
                }
                if (ne != null)
                {
                    e = ne.Evaluate(lambda[c]);
                }
                ordinary[c] = (Float)o;
                extraordinary[c] = (Float)e;
            }
        }

        public static Vector3f AxisInLocal(Vector3f worldAxis, bool hasWorldAxis, Float azimuth, Float inclination, MaterialEvalContext ctx)
        {
            Vector3f s = Normalize(ctx.dpdus);
            Vector3f n = Normalize((Vector3f)ctx.ns);
            s = Normalize(s - n * Dot(s, n));
            Vector3f t = Cross(n, s);
            if (hasWorldAxis)
            {
                Vector3f a = Normalize(worldAxis);
                return new Vector3f(Dot(a, s), Dot(a, t), Dot(a, n));
            }
            Float ca = (Float)std.cos(inclination), sa = (Float)std.sin(inclination);
            return new Vector3f(ca * (Float)std.cos(azimuth), ca * (Float)std.sin(azimuth), sa);
        }

        public override BSDF GetBSDF(MaterialEvalContext ctx, ref SampledWavelengths lambda)
        {
            SampledSpectrum ordinary, extraordinary;
            Indices(preset, noSpectrum, neSpectrum, delta, noDefault, ref lambda, out ordinary, out extraordinary);
            SampledSpectrum wavelengths = new SampledSpectrum(0f);
            for (int c = 0; c < NSpectrumSamples; ++c)
            {
                wavelengths[c] = lambda[c];
            }
            Vector3f local = AxisInLocal(worldAxis, hasWorldAxis, azimuthDegrees * (Float)Math.PI / 180, inclinationDegrees * (Float)Math.PI / 180, ctx);
            BirefringentPlateBxDF bxdf = new BirefringentPlateBxDF(outside, ordinary, extraordinary, wavelengths, local, thickness, absorptionOrdinary.Sample(lambda),
                                                                   absorptionExtraordinary.Sample(lambda));
            return new BSDF(ctx.n, ctx.ns, ctx.dpdus, bxdf);
        }

        public static string Name()
        {
            return "BirefringentPlateMaterial";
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
            return StringPrintf("[ BirefringentPlateMaterial thickness: %f mm ]", thickness);
        }

        public static Spectrum Coefficient(TextureParameterDictionary parameters, string name)
        {
            Spectrum s = parameters.GetOneSpectrum(name, null, SpectrumType.Unbounded);
            return s != null ? s : new ConstantSpectrum(parameters.GetOneFloat(name, 0f));
        }

        public static void ReadCrystal(TextureParameterDictionary parameters, FileLoc loc, out string preset, out Spectrum no, out Spectrum ne, out Float delta, out Float noDefault,
                                       out Float azimuth, out Float inclination, out bool hasWorldAxis, out Vector3f worldAxis, out Float outside)
        {
            preset = parameters.GetOneString("preset", "");
            if (preset.Length > 0)
            {
                double a, b;
                if (!CrystalIndices.Lookup(preset, 589.3, out a, out b))
                {
                    ErrorExit(loc, "unknown \"preset\" \"" + preset + "\": calcite, quartz, sapphire, mgf2 or rutile.");
                }
            }
            no = ParametricSpectra.Index(parameters, "ordinaryeta");
            ne = ParametricSpectra.Index(parameters, "extraordinaryeta");
            delta = parameters.GetOneFloat("delta", 0f);
            noDefault = parameters.GetOneFloat("nodefault", 1.5f);
            azimuth = parameters.GetOneFloat("axisazimuth", 0f);
            inclination = parameters.GetOneFloat("axisinclination", 0f);
            worldAxis = parameters.GetOneVector3f("axis", new Vector3f(0, 0, 0));
            hasWorldAxis = LengthSquared(worldAxis) > 0;
            outside = parameters.GetOneFloat("outside", 1f);
            if (preset.Length == 0 && no == null && ne == null)
            {
                ErrorExit(loc, "needs a \"preset\", or \"ordinaryeta\" and \"extraordinaryeta\" (or \"delta\").");
            }
        }

        public static BirefringentPlateMaterial Create(TextureParameterDictionary parameters, Image normalMap, FileLoc loc)
        {
            BirefringentPlateMaterial m = new BirefringentPlateMaterial();
            ReadCrystal(parameters, loc, out m.preset, out m.noSpectrum, out m.neSpectrum, out m.delta, out m.noDefault, out m.azimuthDegrees, out m.inclinationDegrees,
                        out m.hasWorldAxis, out m.worldAxis, out m.outside);
            m.thickness = parameters.GetOneFloat("thickness", 1f);
            m.absorptionOrdinary = Coefficient(parameters, "absorptionordinary");
            m.absorptionExtraordinary = Coefficient(parameters, "absorptionextraordinary");
            if (!(m.thickness > 0))
            {
                ErrorExit(loc, "\"birefringentplate\": \"thickness\" (mm) must be positive.");
            }
            m.displacement = parameters.GetFloatTextureOrNull("displacement");
            m.normalMap = normalMap;
            return m;
        }

        private string preset;
        private Spectrum noSpectrum, neSpectrum, absorptionOrdinary, absorptionExtraordinary;
        private Float delta, noDefault, azimuthDegrees, inclinationDegrees, outside, thickness;
        private bool hasWorldAxis;
        private Vector3f worldAxis;
        private FloatTexture displacement;
        private Image normalMap;
    }
}
