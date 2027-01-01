// (not in pbrt-v4) birefringent_crystal.cs
//
// Material "birefringentcrystal": a solid of a uniaxial crystal (calcite, quartz, sapphire, rutile, a film...) whose surface is the mesh that
// carries the material (a closed mesh with its normals out). Its parameters are those of "birefringentplate" (see birefringent.cs) without
// "thickness" and without the absorptions.
//
// At every surface hit the light of the path is a plane wave, and the interface problem of the crystal (birefringent.cs: the tangential
// field and the tangential wave vector are conserved) gives the amplitudes of the waves that leave it:
//   from outside: the reflected s and p waves, and the transmitted ordinary and extraordinary waves (the double image);
//   from inside, on the mode that the ray has: the reflections into both modes (a ray is converted from one to the other by a surface
//   that is not along an axis), and the transmitted s and p waves (all of them lost to the total reflection of an evanescent one).
// The path goes on along the direction of the Poynting vector of the wave that it chose (the walk-off of the extraordinary ray is in it),
// and the polarisation that it carries is the exact Mueller matrix of the Jones matrix of that choice. The probability of a choice is
// proportional to its power (the weight is the sum of the powers of the choices, as in a plain dielectric).
//
// Radiance carries the factor that the beam of a medium gets from the density of its states: for a light that goes from A to B it is
// det (d Sxy / d kt on A) / det (d Sxy / d kt on B) (Sxy the tangential part of the unit Poynting vector, kt the tangential wave vector),
// 1 / n^2 for an isotropic medium (the n^2 of the radiance of a dielectric) and the number that the shape of the extraordinary wave
// gives for the other. Importance carries none.
//
// The limit: a ray inside the crystal has the direction of its Poynting vector, and one direction is that of an ordinary and of an
// extraordinary ray. A ray does not carry its mode (the structure of Ray is the one of pbrt), so the BxDF remembers, per thread, the last
// directions that it gave to the paths that it sent into the crystal and their modes, and finds the mode of a ray that arrives from inside
// by its direction. The rays that start inside the crystal (a camera or a light in it) have the ordinary mode. There is no absorption
// (a ray inside has no length): the dichroic crystal is the plate.
#pragma warning disable CS1591
using System;
using System.Collections.Generic;
using System.Numerics;
using static pbrt.pbrt;
using Attenuation = pbrt.PolarisedLightSystem.Attenuation;

namespace pbrt
{
    public sealed unsafe class BirefringentCrystalBxDF : BxDF
    {
        public BirefringentCrystalBxDF()
        {
        }

        public BirefringentCrystalBxDF(Float outside, Float ordinary, Float extraordinary, Vector3f axis, Frame shading)
        {
            this.outside = outside;
            this.ordinary = ordinary;
            this.extraordinary = extraordinary;
            this.shading = shading;
            Vector3f a = Normalize(axis);
            interfaceOfTheCrystal = new UniaxialInterface(outside, ordinary, extraordinary, new double[] { a.x, a.y, a.z });
        }

        public static string Name()
        {
            return "BirefringentCrystalBxDF";
        }

        public override string ToString()
        {
            return StringPrintf("[ BirefringentCrystalBxDF ordinary: %f extraordinary: %f ]", ordinary, extraordinary);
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

        // ---- the modes of the rays that go into the crystal, per thread ----
        private struct Token
        {
            public double X, Y, Z;
            public int Mode;
        }

        private const int RingSize = 32;

        [ThreadStatic]
        private static Token[] ring;

        [ThreadStatic]
        private static int ringNext;

        public static void Remember(Vector3f direction, int mode)
        {
            if (ring == null)
            {
                ring = new Token[RingSize];
            }
            Vector3f d = Normalize(direction);
            ring[ringNext] = new Token { X = d.x, Y = d.y, Z = d.z, Mode = mode };
            ringNext = (ringNext + 1) % RingSize;
        }

        // The mode of the ray that goes along direction (render space): the most recent one that was sent along it, the ordinary mode if none
        public static int Recall(Vector3f direction)
        {
            if (ring == null)
            {
                return 0;
            }
            Vector3f d = Normalize(direction);
            for (int back = 1; back <= RingSize; ++back)
            {
                Token t = ring[((ringNext - back) % RingSize + RingSize) % RingSize];
                if (t.X == 0 && t.Y == 0 && t.Z == 0)
                {
                    break;
                }
                double dot = t.X * d.x + t.Y * d.y + t.Z * d.z;
                if (1 - dot < 2e-5)
                {
                    return t.Mode;
                }
            }
            return 0;
        }

        public static void Forget()
        {
            ring = null;
            ringNext = 0;
        }

        // ---- the choices ----
        private sealed class Choice
        {
            public bool Reflect;
            // The mode of the ray that goes on inside the crystal, -1 for one that goes out
            public int CrystalMode = -1;
            public double[] Direction;
            // The unit electric field vectors of the waves of the choice (local space) and the amplitudes [that leaves, that arrives]
            public double[][] OutVectors;
            public Complex[,] Amplitude;
            public double Power;
            public double RadianceFactor = 1;
            public double Weight;
        }

        // The Jacobian of the tangential part of the unit Poynting vector with the tangential wave vector, in the crystal for a mode (the
        // direction of the wave is up for sigma = 1)
        private double CrystalDeterminant(double[] kt, int sigma, int mode)
        {
            if (mode == 0)
            {
                return 1 / ((double)ordinary * ordinary);
            }
            double h = 1e-4;
            double[][] s = new double[4][];
            double[][] shifts = { new double[] { h, 0, 0 }, new double[] { -h, 0, 0 }, new double[] { 0, h, 0 }, new double[] { 0, -h, 0 } };
            for (int i = 0; i < 4; ++i)
            {
                double[] k = { kt[0] + shifts[i][0], kt[1] + shifts[i][1], 0 };
                UniaxialWave w = interfaceOfTheCrystal.CrystalWave(k, sigma, mode);
                if (!w.Propagating)
                {
                    return 1 / ((double)extraordinary * extraordinary);
                }
                s[i] = w.Direction;
            }
            double a = (s[0][0] - s[1][0]) / (2 * h), b = (s[2][0] - s[3][0]) / (2 * h);
            double c = (s[0][1] - s[1][1]) / (2 * h), d = (s[2][1] - s[3][1]) / (2 * h);
            double determinant = std.abs(a * d - b * c);
            return determinant > 1e-9 ? determinant : 1 / ((double)extraordinary * extraordinary);
        }

        private static double[] Field(UniaxialWave w)
        {
            double[] e = { w.E[0].Real, w.E[1].Real, w.E[2].Real };
            double length = std.sqrt(e[0] * e[0] + e[1] * e[1] + e[2] * e[2]);
            return new double[] { e[0] / length, e[1] / length, e[2] / length };
        }

        // The choices for the light of the path that arrives along -wo (local space): the vectors of the states of the wave that arrives, in
        // the order that the amplitudes of the choices use
        private List<Choice> Choices(Vector3f wo, int tokenMode, bool radiance, out double[][] arriving)
        {
            List<Choice> choices = new List<Choice>();
            double detOutside = 1 / ((double)outside * outside);
            if (wo.z > 0)
            {
                Vector3f d = -wo;
                double[] kt = { outside * d.x, outside * d.y, 0 };
                UniaxialWave[] incident = new UniaxialWave[2];
                UniaxialWave[] reflected = null, transmitted = null;
                Complex[][] r = new Complex[2][], t = new Complex[2][];
                for (int i = 0; i < 2; ++i)
                {
                    UniaxialWave inc;
                    UniaxialWave[] rw, tw;
                    interfaceOfTheCrystal.FromOutside(kt, i, out inc, out rw, out tw, out r[i], out t[i]);
                    incident[i] = inc;
                    reflected = rw;
                    transmitted = tw;
                }
                arriving = new double[][] { Field(incident[0]), Field(incident[1]) };
                Choice reflection = new Choice();
                reflection.Reflect = true;
                reflection.Direction = reflected[0].Direction;
                reflection.OutVectors = new double[][] { Field(reflected[0]), Field(reflected[1]) };
                reflection.Amplitude = new Complex[2, 2];
                for (int i = 0; i < 2; ++i)
                {
                    for (int j = 0; j < 2; ++j)
                    {
                        reflection.Amplitude[j, i] = r[i][j];
                    }
                }
                choices.Add(reflection);
                for (int m = 0; m < 2; ++m)
                {
                    if (!transmitted[m].Propagating)
                    {
                        continue;
                    }
                    Choice c = new Choice();
                    c.CrystalMode = m;
                    c.Direction = transmitted[m].Direction;
                    c.OutVectors = new double[][] { Field(transmitted[m]) };
                    c.Amplitude = new Complex[1, 2];
                    for (int i = 0; i < 2; ++i)
                    {
                        c.Amplitude[0, i] = t[i][m];
                    }
                    // (the light goes from the crystal, the side of the path that goes on, to the outside)
                    c.RadianceFactor = CrystalDeterminant(kt, -1, m) / detOutside;
                    choices.Add(c);
                }
            }
            else
            {
                Vector3f travel = -wo;
                double[] ray = { travel.x, travel.y, travel.z };
                double[] kw = interfaceOfTheCrystal.WaveVectorOfRay(ray, tokenMode);
                double[] kt = { kw[0], kw[1], 0 };
                UniaxialWave incident;
                UniaxialWave[] reflected, transmitted;
                Complex[] r, t;
                interfaceOfTheCrystal.FromInside(kt, tokenMode, out incident, out reflected, out transmitted, out r, out t);
                arriving = new double[][] { Field(incident) };
                double detArriving = CrystalDeterminant(kt, 1, tokenMode);
                for (int j = 0; j < 2; ++j)
                {
                    if (!reflected[j].Propagating)
                    {
                        continue;
                    }
                    Choice c = new Choice();
                    c.Reflect = true;
                    c.CrystalMode = j;
                    c.Direction = reflected[j].Direction;
                    c.OutVectors = new double[][] { Field(reflected[j]) };
                    c.Amplitude = new Complex[1, 1];
                    c.Amplitude[0, 0] = r[j];
                    c.RadianceFactor = CrystalDeterminant(kt, -1, j) / detArriving;
                    choices.Add(c);
                }
                if (transmitted[0].Propagating)
                {
                    Choice c = new Choice();
                    c.Direction = transmitted[0].Direction;
                    c.OutVectors = new double[][] { Field(transmitted[0]), Field(transmitted[1]) };
                    c.Amplitude = new Complex[2, 1];
                    c.Amplitude[0, 0] = t[0];
                    c.Amplitude[1, 0] = t[1];
                    // (the light goes from the outside to the crystal)
                    c.RadianceFactor = detOutside / detArriving;
                    choices.Add(c);
                }
            }
            foreach (Choice c in choices)
            {
                double power = 0;
                for (int o = 0; o < c.Amplitude.GetLength(0); ++o)
                {
                    for (int i = 0; i < c.Amplitude.GetLength(1); ++i)
                    {
                        power += c.Amplitude[o, i].Real * c.Amplitude[o, i].Real + c.Amplitude[o, i].Imaginary * c.Amplitude[o, i].Imaginary;
                    }
                }
                // (an unpolarised light divides itself in the states that arrive)
                c.Power = power / c.Amplitude.GetLength(1);
                c.Weight = c.Power * (radiance ? c.RadianceFactor : 1);
            }
            return choices;
        }

        // The Jones matrix of a choice in the frames that the Mueller matrix uses: for the light that arrives at the exit end along
        // directionExit... the frame vectors are in render space
        private static void FrameVectors(Vector3f direction, Vector3f normal, out double[] x, out double[] y)
        {
            Vector3f a = Cross(normal, direction);
            if (LengthSquared(a) == 0)
            {
                a = new Vector3f(1, 0, 0);
            }
            PolarisationFrame frame = default;
            frame.SetFromZX(direction, a);
            x = new double[] { frame.x.x, frame.x.y, frame.x.z };
            y = new double[] { frame.y.x, frame.y.y, frame.y.z };
        }

        private static double Dot3(double[] a, double[] b)
        {
            return a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
        }

        private double[] ToRender(double[] v)
        {
            Vector3f r = shading.FromLocal(new Vector3f((Float)v[0], (Float)v[1], (Float)v[2]));
            return new double[] { r.x, r.y, r.z };
        }

        // The Mueller matrix (normalised by its first element, 16 numbers) and that first element
        private double MuellerOf(Choice choice, double[][] arriving, Vector3f wo, Vector3f wi, bool radiance, double[] m)
        {
            Vector3f frameNormalWo, frameNormalWi;
            if (choice.Reflect)
            {
                frameNormalWo = frameNormalWi = new Vector3f(0, 0, 1);
            }
            else
            {
                Float side = wo.z > 0 ? 1 : -1;
                frameNormalWo = new Vector3f(0, 0, side);
                frameNormalWi = new Vector3f(0, 0, -side);
            }
            Vector3f exitDirection, exitNormal, enterDirection, enterNormal;
            if (radiance)
            {
                exitDirection = wo;
                exitNormal = frameNormalWo;
                enterDirection = -wi;
                enterNormal = frameNormalWi;
            }
            else
            {
                exitDirection = wi;
                exitNormal = frameNormalWi;
                enterDirection = -wo;
                enterNormal = frameNormalWo;
            }
            double[] xe, ye, xn, yn;
            FrameVectors(shading.FromLocal(exitDirection), shading.FromLocal(exitNormal), out xe, out ye);
            FrameVectors(shading.FromLocal(enterDirection), shading.FromLocal(enterNormal), out xn, out yn);
            double[][] exitBasis = { xe, ye }, enterBasis = { xn, yn };
            // The amplitude of the element [exit row, enter column]. The wave that the path arrives with is the one of the end that is given
            // (wo): the exit end for the radiance (the light goes from wi to wo), the enter end for the importance. The two ends
            // are in the other role in the process that was solved; the element is the same one (the reciprocity of the crystal).
            Complex[,] j = new Complex[2, 2];
            int outputs = choice.Amplitude.GetLength(0), inputs = choice.Amplitude.GetLength(1);
            for (int l = 0; l < 2; ++l)
            {
                for (int k = 0; k < 2; ++k)
                {
                    Complex sum = 0;
                    for (int o = 0; o < outputs; ++o)
                    {
                        for (int i = 0; i < inputs; ++i)
                        {
                            double projectionOfSampled = Dot3(ToRender(choice.OutVectors[o]), radiance ? enterBasis[k] : exitBasis[l]);
                            double projectionOfGiven = Dot3(ToRender(arriving[i]), radiance ? exitBasis[l] : enterBasis[k]);
                            sum += projectionOfSampled * choice.Amplitude[o, i] * projectionOfGiven;
                        }
                    }
                    j[l, k] = sum;
                }
            }
            SlabJones.Mueller(j[0, 0], j[0, 1], j[1, 0], j[1, 1], m);
            double first = m[0];
            if (first > 0)
            {
                for (int e = 0; e < 16; ++e)
                {
                    m[e] /= first;
                }
            }
            return first;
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

        private Choice Pick(List<Choice> choices, Float uc, BxDFReflTransFlags sampleFlags, Float* probability)
        {
            *probability = 0;
            double total = 0;
            foreach (Choice c in choices)
            {
                bool allowed = (c.Reflect ? (sampleFlags & BxDFReflTransFlags.Reflection) : (sampleFlags & BxDFReflTransFlags.Transmission)) != 0;
                if (!allowed)
                {
                    c.Weight = 0;
                }
                total += c.Weight;
            }
            if (!(total > 0))
            {
                return null;
            }
            double target = uc * total, running = 0;
            Choice last = null;
            foreach (Choice c in choices)
            {
                if (c.Weight <= 0)
                {
                    continue;
                }
                last = c;
                running += c.Weight;
                if (target < running)
                {
                    break;
                }
            }
            *probability = (Float)(last.Weight / total);
            return last;
        }

        private pstd.optional<BSDFSample> Sample(Vector3f wo, Float uc, TransportMode mode, BxDFReflTransFlags sampleFlags, out Choice chosen, out double[][] arriving)
        {
            chosen = null;
            arriving = null;
            if (wo.z == 0)
            {
                return default;
            }
            int token = 0;
            if (wo.z < 0)
            {
                token = Recall(-shading.FromLocal(wo));
            }
            List<Choice> choices = Choices(wo, token, mode == TransportMode.Radiance, out arriving);
            Float probability;
            Choice c = Pick(choices, uc, sampleFlags, &probability);
            if (c == null)
            {
                return default;
            }
            chosen = c;
            Vector3f wi = Normalize(new Vector3f((Float)c.Direction[0], (Float)c.Direction[1], (Float)c.Direction[2]));
            if (c.CrystalMode >= 0)
            {
                Remember(shading.FromLocal(wi), c.CrystalMode);
            }
            Float cosine = std.abs(wi.z);
            if (cosine == 0)
            {
                return default;
            }
            return new BSDFSample(new SampledSpectrum((Float)c.Weight / cosine), wi, probability, c.Reflect ? BxDFFlags.SpecularReflection : BxDFFlags.SpecularTransmission);
        }

        public override pstd.optional<BSDFSample> Sample_f(Vector3f wo, Float uc, Point2f u, TransportMode mode, BxDFReflTransFlags sampleFlags)
        {
            Choice chosen;
            double[][] arriving;
            return Sample(wo, uc, mode, sampleFlags, out chosen, out arriving);
        }

        public override pstd.optional<BSDFSample> Sample_f(BSDF bsdf, Vector3f wo, Float uc, Point2f u, TransportMode mode, BxDFReflTransFlags sampleFlags,
                                                           out bool polarised, out Attenuation matrix)
        {
            polarised = false;
            matrix = default;
            Choice chosen;
            double[][] arriving;
            pstd.optional<BSDFSample> sample = Sample(wo, uc, mode, sampleFlags, out chosen, out arriving);
            if (!(bool)sample)
            {
                return default;
            }
            BSDFSample bs = sample.value();
            bool radiance = mode == TransportMode.Radiance;
            double[] m = new double[16];
            double first = MuellerOf(chosen, arriving, wo, bs.wi, radiance, m);
            if (!(first > 0))
            {
                return sample;
            }
            SampledSpectrum[] e = new SampledSpectrum[16];
            for (int k = 0; k < 16; ++k)
            {
                e[k] = new SampledSpectrum((Float)m[k]);
            }
            Attenuation a = new Attenuation(new MuellerMatrix(e[0], e[1], e[2], e[3], e[4], e[5], e[6], e[7], e[8], e[9], e[10], e[11], e[12], e[13], e[14], e[15]));
            Vector3f nWo, nWi;
            if (chosen.Reflect)
            {
                nWo = nWi = new Vector3f(0, 0, 1);
            }
            else
            {
                Float side = wo.z > 0 ? 1 : -1;
                nWo = new Vector3f(0, 0, side);
                nWi = new Vector3f(0, 0, -side);
            }
            a = a.Scattered(bsdf.LocalToRender(wo), bsdf.LocalToRender(bs.wi), bsdf.LocalToRender(nWo), bsdf.LocalToRender(nWi), radiance);
            polarised = !a.HasNaNs();
            matrix = a;
            return sample;
        }

        private Float outside = 1, ordinary = 1.5f, extraordinary = 1.5f;
        private Frame shading;
        private UniaxialInterface interfaceOfTheCrystal;
    }

    public sealed unsafe class BirefringentCrystalMaterial : Material
    {
        public override BSDF GetBSDF(MaterialEvalContext ctx, ref SampledWavelengths lambda)
        {
            SampledSpectrum ordinarySpectrum, extraordinarySpectrum;
            BirefringentPlateMaterial.Indices(preset, noSpectrum, neSpectrum, delta, noDefault, ref lambda, out ordinarySpectrum, out extraordinarySpectrum);
            if (dispersive)
            {
                // (the directions depend on the wavelength: the path goes on with the first one)
                lambda.TerminateSecondary();
            }
            Vector3f local = BirefringentPlateMaterial.AxisInLocal(worldAxis, hasWorldAxis, azimuthDegrees * (Float)Math.PI / 180, inclinationDegrees * (Float)Math.PI / 180, ctx);
            Frame shading = Frame.FromXZ(Normalize(ctx.dpdus), (Vector3f)ctx.ns);
            BirefringentCrystalBxDF bxdf = new BirefringentCrystalBxDF(outside, ordinarySpectrum[0], extraordinarySpectrum[0], local, shading);
            return new BSDF(ctx.n, ctx.ns, ctx.dpdus, bxdf);
        }

        public static string Name()
        {
            return "BirefringentCrystalMaterial";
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
            return "[ BirefringentCrystalMaterial ]";
        }

        public static BirefringentCrystalMaterial Create(TextureParameterDictionary parameters, Image normalMap, FileLoc loc)
        {
            BirefringentCrystalMaterial m = new BirefringentCrystalMaterial();
            BirefringentPlateMaterial.ReadCrystal(parameters, loc, out m.preset, out m.noSpectrum, out m.neSpectrum, out m.delta, out m.noDefault, out m.azimuthDegrees,
                                                  out m.inclinationDegrees, out m.hasWorldAxis, out m.worldAxis, out m.outside);
            m.dispersive = m.preset.Length > 0 || (m.noSpectrum != null && !(m.noSpectrum is ConstantSpectrum)) || (m.neSpectrum != null && !(m.neSpectrum is ConstantSpectrum));
            if (parameters.GetOneFloat("absorptionordinary", 0f) != 0 || parameters.GetOneFloat("absorptionextraordinary", 0f) != 0)
            {
                ErrorExit(loc, "\"birefringentcrystal\" has no absorption (a ray inside has no length): use \"birefringentplate\" for a dichroic crystal.");
            }
            m.displacement = parameters.GetFloatTextureOrNull("displacement");
            m.normalMap = normalMap;
            return m;
        }

        private string preset;
        private Spectrum noSpectrum, neSpectrum;
        private Float delta, noDefault, azimuthDegrees, inclinationDegrees, outside;
        private bool hasWorldAxis, dispersive;
        private Vector3f worldAxis;
        private FloatTexture displacement;
        private Image normalMap;
    }
}
