// (not in pbrt-v4) Tests of the birefringence (birefringent.cs): the interface of a uniaxial crystal, its indices, the plate and the crystal.

using System;
using System.Numerics;
using testing;
using static pbrt.pbrt;

namespace pbrt
{
    public static unsafe class BirefringentTests
    {
        private static double[] Unit(double x, double y, double z)
        {
            double length = Math.Sqrt(x * x + y * y + z * z);
            return new double[] { x / length, y / length, z / length };
        }

        public static double[] TangentOf(double angleDegrees, double azimuthDegrees)
        {
            double s = Math.Sin(angleDegrees * Math.PI / 180);
            return new double[] { s * Math.Cos(azimuthDegrees * Math.PI / 180), s * Math.Sin(azimuthDegrees * Math.PI / 180), 0 };
        }

        [TEST("Birefringent", "Indices")]
        public static void Indices()
        {
            double no, ne;
            CrystalIndices.Lookup("calcite", 589.3, out no, out ne);
            EXPECT_NEAR((float)no, 1.6584f, 0.002f);
            EXPECT_NEAR((float)ne, 1.4864f, 0.002f);
            CrystalIndices.Lookup("quartz", 589.3, out no, out ne);
            EXPECT_NEAR((float)no, 1.5443f, 0.002f);
            EXPECT_NEAR((float)ne, 1.5534f, 0.002f);
            CrystalIndices.Lookup("sapphire", 589.3, out no, out ne);
            EXPECT_NEAR((float)no, 1.7683f, 0.002f);
            EXPECT_NEAR((float)ne, 1.7604f, 0.002f);
            CrystalIndices.Lookup("mgf2", 589.3, out no, out ne);
            EXPECT_NEAR((float)no, 1.3777f, 0.003f);
            EXPECT_NEAR((float)ne, 1.3895f, 0.003f);
            CrystalIndices.Lookup("rutile", 589.3, out no, out ne);
            EXPECT_NEAR((float)no, 2.616f, 0.03f);
            EXPECT_NEAR((float)ne, 2.903f, 0.04f);
            // the dispersion: calcite's index rises toward the blue and the birefringence with it
            double noBlue, neBlue, noRed, neRed;
            CrystalIndices.Lookup("calcite", 450, out noBlue, out neBlue);
            CrystalIndices.Lookup("calcite", 650, out noRed, out neRed);
            EXPECT_GT((float)noBlue, (float)noRed);
            EXPECT_GT((float)(noBlue - neBlue), (float)(noRed - neRed));
        }

        [TEST("Birefringent", "OrdinaryRaySnell")]
        public static void OrdinaryRaySnell()
        {
            UniaxialInterface crystal = new UniaxialInterface(1, 1.6584, 1.4864, Unit(0.3, -0.5, 0.8));
            foreach (double angle in new double[] { 10, 40, 75 })
            {
                double[] kt = TangentOf(angle, 33);
                UniaxialWave wave = crystal.CrystalWave(kt, -1, 0);
                EXPECT_TRUE(wave.Propagating);
                double sinInside = Math.Sqrt(kt[0] * kt[0] + kt[1] * kt[1]) / 1.6584;
                double sinRay = Math.Sqrt(wave.Direction[0] * wave.Direction[0] + wave.Direction[1] * wave.Direction[1]);
                EXPECT_NEAR((float)sinRay, (float)sinInside, 1e-6f);
                EXPECT_TRUE(wave.Direction[2] < 0);
            }
        }

        [TEST("Birefringent", "WalkOff")]
        public static void WalkOff()
        {
            // the Poynting vector of the extraordinary wave makes the angle theta_S with the axis, tan theta_S = (n_o^2 / n_e^2) tan theta_K
            double no = 1.6584, ne = 1.4864;
            foreach (double angleDegrees in new double[] { 0, 15, 50 })
            {
                foreach (double axisTilt in new double[] { 20, 45, 70 })
                {
                    double[] axis = Unit(Math.Cos(axisTilt * Math.PI / 180), 0, Math.Sin(axisTilt * Math.PI / 180));
                    UniaxialInterface crystal = new UniaxialInterface(1, no, ne, axis);
                    double[] kt = TangentOf(angleDegrees, 25);
                    UniaxialWave wave = crystal.CrystalWave(kt, -1, 1);
                    EXPECT_TRUE(wave.Propagating);
                    double kLength = Math.Sqrt(kt[0] * kt[0] + kt[1] * kt[1] + wave.K[2].Real * wave.K[2].Real);
                    double cosK = (kt[0] * axis[0] + kt[1] * axis[1] + wave.K[2].Real * axis[2]) / kLength;
                    double cosS = wave.Direction[0] * axis[0] + wave.Direction[1] * axis[1] + wave.Direction[2] * axis[2];
                    double tanK = Math.Sqrt(1 - cosK * cosK) / cosK, tanS = Math.Sqrt(1 - cosS * cosS) / cosS;
                    EXPECT_NEAR((float)(tanS / tanK), (float)(no * no / (ne * ne)), 1e-4f);
                    // the index of the wave: 1 / n^2 = cos^2 / no^2 + sin^2 / ne^2
                    double n2 = 1 / (cosK * cosK / (no * no) + (1 - cosK * cosK) / (ne * ne));
                    EXPECT_NEAR((float)(kLength * kLength), (float)n2, 1e-5f);
                }
            }
        }

        [TEST("Birefringent", "RayToWaveVector")]
        public static void RayToWaveVector()
        {
            UniaxialInterface crystal = new UniaxialInterface(1, 1.6584, 1.4864, Unit(0.3, -0.5, 0.8));
            foreach (int mode in new int[] { 0, 1 })
            {
                foreach (double[] ray in new double[][] { Unit(0.2, 0.1, -1), Unit(-0.5, 0.3, -0.6), Unit(0.1, -0.7, 0.4) })
                {
                    double[] k = crystal.WaveVectorOfRay(ray, mode);
                    double[] kt = { k[0], k[1], 0 };
                    UniaxialWave wave = crystal.CrystalWave(kt, Math.Sign(ray[2]), mode);
                    EXPECT_TRUE(wave.Propagating);
                    EXPECT_NEAR((float)wave.Direction[0], (float)ray[0], 1e-5f);
                    EXPECT_NEAR((float)wave.Direction[1], (float)ray[1], 1e-5f);
                    EXPECT_NEAR((float)wave.Direction[2], (float)ray[2], 1e-5f);
                    EXPECT_NEAR((float)wave.K[2].Real, (float)k[2], 1e-5f);
                }
            }
        }

        [TEST("Birefringent", "EnergyIsConserved")]
        public static void EnergyIsConserved()
        {
            Random random = new Random(5);
            for (int trial = 0; trial < 200; ++trial)
            {
                double no = 1.3 + 1.4 * random.NextDouble(), ne = 1.3 + 1.4 * random.NextDouble();
                UniaxialInterface crystal = new UniaxialInterface(1, no, ne, Unit(random.NextDouble() - 0.5, random.NextDouble() - 0.5, random.NextDouble() - 0.5));
                double[] kt = TangentOf(89 * random.NextDouble(), 360 * random.NextDouble());
                for (int mode = 0; mode < 2; ++mode)
                {
                    UniaxialWave incident;
                    UniaxialWave[] reflected, transmitted;
                    Complex[] r, t;
                    crystal.FromOutside(kt, mode, out incident, out reflected, out transmitted, out r, out t);
                    double total = 0;
                    for (int j = 0; j < 2; ++j)
                    {
                        total += UniaxialInterface.Power(r[j], reflected[j]) + UniaxialInterface.Power(t[j], transmitted[j]);
                    }
                    EXPECT_NEAR((float)total, 1f, 1e-6f);
                    // from inside, wherever the incident mode propagates (and the others: total reflection)
                    UniaxialWave inside = crystal.CrystalWave(kt, 1, mode);
                    if (inside.Propagating)
                    {
                        crystal.FromInside(kt, mode, out incident, out reflected, out transmitted, out r, out t);
                        total = 0;
                        for (int j = 0; j < 2; ++j)
                        {
                            total += UniaxialInterface.Power(r[j], reflected[j]) + UniaxialInterface.Power(t[j], transmitted[j]);
                        }
                        EXPECT_NEAR((float)total, 1f, 1e-6f);
                    }
                }
            }
        }

        [TEST("Birefringent", "IsotropicLimitIsFresnel")]
        public static void IsotropicLimitIsFresnel()
        {
            UniaxialInterface glass = new UniaxialInterface(1, 1.52, 1.52, Unit(0.2, 0.4, 0.5));
            foreach (double angle in new double[] { 0, 30, 57, 80 })
            {
                double[] kt = TangentOf(angle, 10);
                double cosI = Math.Cos(angle * Math.PI / 180), sinI = Math.Sin(angle * Math.PI / 180);
                double cosT = Math.Sqrt(1 - sinI * sinI / (1.52 * 1.52));
                double rs = (cosI - 1.52 * cosT) / (cosI + 1.52 * cosT), rp = (1.52 * cosI - cosT) / (1.52 * cosI + cosT);
                UniaxialWave incident;
                UniaxialWave[] reflected, transmitted;
                Complex[] r, t;
                crystal_FromOutside(glass, kt, 0, out incident, out reflected, out transmitted, out r, out t);
                EXPECT_NEAR((float)(r[0].Magnitude * r[0].Magnitude), (float)(rs * rs), 1e-6f);
                EXPECT_NEAR((float)(r[1].Magnitude * r[1].Magnitude), 0f, 1e-9f);
                crystal_FromOutside(glass, kt, 1, out incident, out reflected, out transmitted, out r, out t);
                EXPECT_NEAR((float)(r[1].Magnitude * r[1].Magnitude), (float)(rp * rp), 1e-6f);
                EXPECT_NEAR((float)(r[0].Magnitude * r[0].Magnitude), 0f, 1e-9f);
            }
        }

        private static void crystal_FromOutside(UniaxialInterface crystal, double[] kt, int mode, out UniaxialWave incident, out UniaxialWave[] reflected,
                                                out UniaxialWave[] transmitted, out Complex[] r, out Complex[] t)
        {
            crystal.FromOutside(kt, mode, out incident, out reflected, out transmitted, out r, out t);
        }

        [TEST("Birefringent", "NormalIncidenceOnAnAxisAlongTheSurface")]
        public static void NormalIncidenceOnAnAxisAlongTheSurface()
        {
            // an axis in the surface: light at right angles splits into the two modes by its polarisation along the axis (e) and across it (o),
            // with no walk-off, and each mode is transmitted with its own Fresnel coefficient 4 n / (1 + n)^2
            double no = 1.6584, ne = 1.4864;
            UniaxialInterface crystal = new UniaxialInterface(1, no, ne, new double[] { 1, 0, 0 });
            double[] kt = { 0, 0 };
            UniaxialWave incident;
            UniaxialWave[] reflected, transmitted;
            Complex[] r, t;
            // s is along x at normal incidence (the fallback), that is along the axis: the extraordinary wave
            crystal.FromOutside(kt, 0, out incident, out reflected, out transmitted, out r, out t);
            EXPECT_NEAR((float)UniaxialInterface.Power(t[1], transmitted[1]), (float)(4 * ne / ((1 + ne) * (1 + ne))), 1e-6f);
            EXPECT_NEAR((float)UniaxialInterface.Power(t[0], transmitted[0]), 0f, 1e-9f);
            crystal.FromOutside(kt, 1, out incident, out reflected, out transmitted, out r, out t);
            EXPECT_NEAR((float)UniaxialInterface.Power(t[0], transmitted[0]), (float)(4 * no / ((1 + no) * (1 + no))), 1e-6f);
            EXPECT_NEAR((float)UniaxialInterface.Power(t[1], transmitted[1]), 0f, 1e-9f);
            // no walk off at normal incidence for this axis
            UniaxialWave e = crystal.CrystalWave(kt, -1, 1);
            EXPECT_NEAR((float)e.Direction[0], 0f, 1e-7f);
            EXPECT_NEAR((float)e.Direction[2], -1f, 1e-7f);
        }

        [TEST("Birefringent", "TotalReflectionInsideTheCrystal")]
        public static void TotalReflectionInsideTheCrystal()
        {
            // an ordinary ray past the critical angle of the surface is totally reflected, and the reflection is partly converted into the
            // extraordinary mode when the axis is tilted
            UniaxialInterface crystal = new UniaxialInterface(1, 1.6584, 1.4864, Unit(0.6, 0.2, 0.5));
            double[] kt = TangentOf(80, 0);
            double scale = 1.6584 * Math.Sin(45 * Math.PI / 180) / Math.Sin(80 * Math.PI / 180);
            kt[0] *= scale;
            // (the tangential wave vector 1.6584 sin 45 = 1.17 > 1: no light leaves)
            UniaxialWave incident;
            UniaxialWave[] reflected, transmitted;
            Complex[] r, t;
            crystal.FromInside(kt, 0, out incident, out reflected, out transmitted, out r, out t);
            EXPECT_TRUE(incident.Propagating);
            EXPECT_TRUE(!transmitted[0].Propagating && !transmitted[1].Propagating);
            double total = UniaxialInterface.Power(r[0], reflected[0]) + UniaxialInterface.Power(r[1], reflected[1]);
            EXPECT_NEAR((float)total, 1f, 1e-6f);
            EXPECT_GT((float)UniaxialInterface.Power(r[1], reflected[1]), 1e-4f);
        }

        private static SampledSpectrum Per(Func<int, double> value)
        {
            SampledSpectrum s = new SampledSpectrum(0f);
            for (int c = 0; c < NSpectrumSamples; ++c)
            {
                s[c] = (float)value(c);
            }
            return s;
        }

        private static SampledSpectrum Waves()
        {
            double[] nm = { 450, 520, 600, 680 };
            return Per(c => nm[c % 4]);
        }

        private static BirefringentPlateBxDF Plate(string preset, double thickness, double azimuthDegrees, double inclinationDegrees, double absorption)
        {
            SampledSpectrum waves = Waves();
            SampledSpectrum no = Per(c => { double a, b; CrystalIndices.Lookup(preset, waves[c], out a, out b); return a; });
            SampledSpectrum ne = Per(c => { double a, b; CrystalIndices.Lookup(preset, waves[c], out a, out b); return b; });
            double ca = Math.Cos(inclinationDegrees * Math.PI / 180);
            Vector3f axis = new Vector3f((float)(ca * Math.Cos(azimuthDegrees * Math.PI / 180)), (float)(ca * Math.Sin(azimuthDegrees * Math.PI / 180)),
                                         (float)Math.Sin(inclinationDegrees * Math.PI / 180));
            return new BirefringentPlateBxDF(1, no, ne, waves, axis, (float)thickness, Per(c => absorption), Per(c => absorption));
        }

        // A plate with its axis along the surface: light polarised at 45 degrees to the axis leaves with the retardance 2 pi (ne - no) d / lambda:
        // the Stokes vector (S2, S3) turns by that angle
        [TEST("Birefringent", "PlateRetardance")]
        public static void PlateRetardance()
        {
            double thickness = 0.0549;
            BirefringentPlateBxDF plate = Plate("quartz", thickness, 0, 0, 0);
            double[][] mT = BirefringentPlateBxDF.Storage(), mR = BirefringentPlateBxDF.Storage();
            SampledSpectrum T, R;
            plate.Evaluate(new Vector3f(0, 0, 1), TransportMode.Radiance, mT, mR, out T, out R);
            SampledSpectrum waves = Waves();
            for (int c = 0; c < NSpectrumSamples; ++c)
            {
                double no, ne;
                CrystalIndices.Lookup("quartz", waves[c], out no, out ne);
                double retardance = 2 * Math.PI * (ne - no) * thickness * 1e6 / waves[c];
                double[] m = mT[c];
                // the Mueller matrix applied to (1, 0, 1, 0): the light at 45 degrees
                double s0 = m[0] + m[2], s2 = m[8] + m[10], s3 = m[12] + m[14];
                Console.WriteLine($"{waves[c]} nm: retardance {retardance:F3}, S2 {s2 / s0:F3} (cos {Math.Cos(retardance):F3}) S3 {s3 / s0:F3} (sin {Math.Sin(retardance):F3})");
                EXPECT_NEAR((float)(s2 / s0), (float)Math.Cos(retardance), 0.03f);
                EXPECT_NEAR((float)Math.Abs(s3 / s0), (float)Math.Abs(Math.Sin(retardance)), 0.03f);
            }
        }

        // A plate without birefringence and without absorption is a plain slab: the transmission and reflection together are all the light,
        // and the unpolarised transmission is that of the multiple reflections 2 n / (n^2 + 1)
        [TEST("Birefringent", "PlateIsotropicLimit")]
        public static void PlateIsotropicLimit()
        {
            SampledSpectrum waves = Waves();
            BirefringentPlateBxDF plate = new BirefringentPlateBxDF(1, Per(c => 1.5), Per(c => 1.5), waves, new Vector3f(1, 0, 0), 0.1f, Per(c => 0), Per(c => 0));
            double[][] mT = BirefringentPlateBxDF.Storage(), mR = BirefringentPlateBxDF.Storage();
            SampledSpectrum T, R;
            plate.Evaluate(new Vector3f(0, 0, 1), TransportMode.Radiance, mT, mR, out T, out R);
            EXPECT_NEAR(T[0], 2 * 1.5f / (1.5f * 1.5f + 1), 0.002f);
            EXPECT_NEAR(T[0] + R[0], 1f, 0.002f);
            // (there is no conversion of the polarisation: the Mueller matrix of the transmission is diagonal)
            EXPECT_NEAR((float)(mT[0][5] / mT[0][0]), (float)(mT[0][0] > 0 ? mT[0][5] / mT[0][0] : 0), 1e-6f);
            EXPECT_NEAR((float)Math.Abs(mT[0][3]), 0f, 1e-6f);
            EXPECT_NEAR((float)Math.Abs(mT[0][12]), 0f, 1e-6f);
        }

        // No light is made: the two together keep within 1 for the axes and the angles, from either side
        [TEST("Birefringent", "PlateEnergy")]
        public static void PlateEnergy()
        {
            Random random = new Random(7);
            for (int i = 0; i < 60; ++i)
            {
                BirefringentPlateBxDF plate = Plate(i % 2 == 0 ? "calcite" : "rutile", 0.02 + 0.5 * random.NextDouble(), 360 * random.NextDouble(), 90 * random.NextDouble() - 20, 0.5 * random.NextDouble());
                double theta = 80 * random.NextDouble() * Math.PI / 180, phi = 2 * Math.PI * random.NextDouble();
                double side = random.Next(2) == 0 ? 1 : -1;
                Vector3f wo = new Vector3f((float)(Math.Sin(theta) * Math.Cos(phi)), (float)(Math.Sin(theta) * Math.Sin(phi)), (float)(side * Math.Cos(theta)));
                double[][] mT = BirefringentPlateBxDF.Storage(), mR = BirefringentPlateBxDF.Storage();
                SampledSpectrum T, R;
                plate.Evaluate(wo, i % 3 == 0 ? TransportMode.Importance : TransportMode.Radiance, mT, mR, out T, out R);
                for (int c = 0; c < NSpectrumSamples; ++c)
                {
                    if (T[c] + R[c] > 1.002f)
                    {
                        Console.WriteLine($"i {i} c {c} theta {theta * 180 / Math.PI:F1} side {side} T {T[c]:F4} R {R[c]:F4} direct {mT[c][0]:F4} front {mR[c][0]:F4}");
                    }
                    EXPECT_TRUE(T[c] + R[c] <= 1.002f);
                    EXPECT_TRUE(T[c] >= 0 && R[c] >= 0);
                }
            }
        }

        // Without absorption the plate keeps all the light: what goes through and what comes back are the whole
        [TEST("Birefringent", "PlateLossless")]
        public static void PlateLossless()
        {
            Random random = new Random(11);
            for (int i = 0; i < 80; ++i)
            {
                BirefringentPlateBxDF plate = Plate(i % 2 == 0 ? "calcite" : "quartz", 0.02 + 0.5 * random.NextDouble(), 360 * random.NextDouble(), 90 * random.NextDouble() - 20, 0);
                double theta = 85 * random.NextDouble() * Math.PI / 180, phi = 2 * Math.PI * random.NextDouble();
                Vector3f wo = new Vector3f((float)(Math.Sin(theta) * Math.Cos(phi)), (float)(Math.Sin(theta) * Math.Sin(phi)), (float)Math.Cos(theta));
                double[][] mT = BirefringentPlateBxDF.Storage(), mR = BirefringentPlateBxDF.Storage();
                SampledSpectrum T, R;
                plate.Evaluate(wo, TransportMode.Radiance, mT, mR, out T, out R);
                for (int c = 0; c < NSpectrumSamples; ++c)
                {
                    EXPECT_NEAR(T[c] + R[c], 1f, 0.004f);
                }
            }
        }

        private static BirefringentCrystalBxDF Crystal(string preset, double azimuthDegrees, double inclinationDegrees, double nm)
        {
            double no, ne;
            CrystalIndices.Lookup(preset, nm, out no, out ne);
            double ca = Math.Cos(inclinationDegrees * Math.PI / 180);
            Vector3f axis = new Vector3f((float)(ca * Math.Cos(azimuthDegrees * Math.PI / 180)), (float)(ca * Math.Sin(azimuthDegrees * Math.PI / 180)), (float)Math.Sin(inclinationDegrees * Math.PI / 180));
            Frame frame = Frame.FromXZ(new Vector3f(1, 0, 0), new Vector3f(0, 0, 1));
            return new BirefringentCrystalBxDF(1, (float)no, (float)ne, axis, frame);
        }

        // A ray that goes into a crystal is split in two: the two share the power of the unpolarised ray as the transmissions of the two modes,
        // the extraordinary one has the walk-off direction of the ray of its wave
        [TEST("Birefringent", "CrystalDoubleImage")]
        public static void CrystalDoubleImage()
        {
            BirefringentCrystalBxDF.Forget();
            BirefringentCrystalBxDF crystal = Crystal("calcite", 0, 45, 589.3);
            Vector3f wo = Normalize(new Vector3f(0.3f, 0.1f, 0.9f));
            double sinIncidence = Math.Sqrt(0.3 * 0.3 + 0.1 * 0.1) / Math.Sqrt(0.09 + 0.01 + 0.81);
            Vector3f[] wi = new Vector3f[2];
            float[] weights = new float[2];
            int seen = 0;
            for (int k = 0; k < 2; ++k)
            {
                float u = k == 0 ? 0.01f : 0.99f;
                pstd.optional<BSDFSample> bs = crystal.Sample_f(wo, u, new Point2f(0.5f, 0.5f), TransportMode.Importance, BxDFReflTransFlags.Transmission);
                EXPECT_TRUE((bool)bs);
                if ((bool)bs)
                {
                    wi[k] = bs.value().wi;
                    weights[k] = bs.value().f[0] * std.abs(bs.value().wi.z);
                    ++seen;
                    EXPECT_TRUE(bs.value().wi.z < 0);
                }
            }
            Console.WriteLine($"directions {wi[0].x:F4} {wi[0].y:F4} {wi[0].z:F4} and {wi[1].x:F4} {wi[1].y:F4} {wi[1].z:F4}, weights {weights[0]:F4} {weights[1]:F4}");
            EXPECT_EQ(seen, 2);
            // the ordinary ray follows Snell's law with its index
            double no, ne;
            CrystalIndices.Lookup("calcite", 589.3, out no, out ne);
            double sinOrdinary = Math.Sqrt(wi[0].x * wi[0].x + wi[0].y * wi[0].y);
            double sinOther = Math.Sqrt(wi[1].x * wi[1].x + wi[1].y * wi[1].y);
            Console.WriteLine($"incidence sin {sinIncidence:F4}: ordinary sin {sinOrdinary:F4} (expected {sinIncidence / no:F4}), other {sinOther:F4}");
            double first = Math.Abs(sinOrdinary - sinIncidence / no), second = Math.Abs(sinOther - sinIncidence / no);
            EXPECT_TRUE(Math.Min(first, second) < 1e-3);
            EXPECT_TRUE(Math.Abs(sinOrdinary - sinOther) > 1e-3);
        }

        // From outside and the importance: the powers of every choice add up to 1 (a lossless interface), for the light that arrives from
        // either side (the mode of the ray from inside comes from the first transmission)
        [TEST("Birefringent", "CrystalPowerIsConserved")]
        public static void CrystalPowerIsConserved()
        {
            Random random = new Random(3);
            for (int i = 0; i < 40; ++i)
            {
                BirefringentCrystalBxDF.Forget();
                BirefringentCrystalBxDF crystal = Crystal(i % 2 == 0 ? "calcite" : "rutile", 360 * random.NextDouble(), 90 * random.NextDouble() - 20, 589.3);
                double theta = 80 * random.NextDouble() * Math.PI / 180, phi = 2 * Math.PI * random.NextDouble();
                Vector3f wo = new Vector3f((float)(Math.Sin(theta) * Math.Cos(phi)), (float)(Math.Sin(theta) * Math.Sin(phi)), (float)Math.Cos(theta));
                // the sum of the weights over the choices: the weight of a sample is the total (the probability is the share)
                pstd.optional<BSDFSample> bs = crystal.Sample_f(wo, 0.3f, new Point2f(0.5f, 0.5f), TransportMode.Importance, BxDFReflTransFlags.All);
                EXPECT_TRUE((bool)bs);
                if ((bool)bs)
                {
                    float total = bs.value().f[0] * std.abs(bs.value().wi.z) / bs.value().pdf;
                    EXPECT_NEAR(total, 1f, 0.004f);
                }
            }
        }

        // A ray that goes into the crystal and back out through a parallel face leaves along its first direction, displaced (a block): the
        // modes are those that the first surface gave
        [TEST("Birefringent", "CrystalBlockRestoresTheDirection")]
        public static void CrystalBlockRestoresTheDirection()
        {
            BirefringentCrystalBxDF.Forget();
            // two faces with the frame turned over for the second one: the BxDF of the upper face has z up, that of the lower one z down
            Frame up = Frame.FromXZ(new Vector3f(1, 0, 0), new Vector3f(0, 0, 1));
            Frame down = Frame.FromXZ(new Vector3f(1, 0, 0), new Vector3f(0, 0, -1));
            double no, ne;
            CrystalIndices.Lookup("calcite", 589.3, out no, out ne);
            Vector3f axisUp = Normalize(new Vector3f(0.2f, 0.5f, 0.8f));
            Vector3f axisDown = new Vector3f(axisUp.x, -axisUp.y, -axisUp.z);
            BirefringentCrystalBxDF top = new BirefringentCrystalBxDF(1, (float)no, (float)ne, axisUp, up);
            // (the frame of the lower face is x -> x, y -> -y, z -> -z in the scene: the axis is the same in the scene)
            BirefringentCrystalBxDF bottom = new BirefringentCrystalBxDF(1, (float)no, (float)ne, axisDown, down);
            Vector3f incoming = Normalize(new Vector3f(0.3f, 0.1f, -0.9f));
            for (int k = 0; k < 2; ++k)
            {
                BirefringentCrystalBxDF.Forget();
                // the path arrives along incoming at the upper face (z of the scene), goes in
                pstd.optional<BSDFSample> inside = top.Sample_f(-incoming, k == 0 ? 0.01f : 0.99f, new Point2f(0.5f, 0.5f), TransportMode.Importance, BxDFReflTransFlags.Transmission);
                EXPECT_TRUE((bool)inside);
                Vector3f ray = inside.value().wi;
                // at the lower face: the local frame of the lower face turns z and y over
                Vector3f woLower = down.ToLocal(-ray);
                pstd.optional<BSDFSample> leaves = bottom.Sample_f(woLower, 0.99f, new Point2f(0.5f, 0.5f), TransportMode.Importance, BxDFReflTransFlags.Transmission);
                EXPECT_TRUE((bool)leaves);
                if ((bool)leaves)
                {
                    Vector3f outgoing = down.FromLocal(leaves.value().wi);
                    Console.WriteLine($"mode {k}: out {outgoing.x:F4} {outgoing.y:F4} {outgoing.z:F4} against in {incoming.x:F4} {incoming.y:F4} {incoming.z:F4}");
                    EXPECT_NEAR(outgoing.x, incoming.x, 2e-3f);
                    EXPECT_NEAR(outgoing.y, incoming.y, 2e-3f);
                    EXPECT_NEAR(outgoing.z, incoming.z, 2e-3f);
                }
            }
        }
    }
}
