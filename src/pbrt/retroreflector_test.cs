// (not in pbrt-v4) Tests of the retroreflectors (retroreflector.cs): the geometry of the cube corner, the return of the light, the energy of both sheets,
// the table of the glass bead and Sample_f against f and PDF.

using System;
using testing;
using static pbrt.pbrt;

namespace pbrt
{
    public static unsafe class RetroTests
    {
        private static SampledWavelengths Wavelengths()
        {
            return SampledWavelengths.SampleUniform(0.1f, 450, 650);
        }

        [TEST("Retro", "CornerAperture")]
        public static void CornerAperture()
        {
            // An ideal cube along the normal: the light enters the corner by six orders, a sixth of the area each when it returns... in all two thirds of the opening
            CubeCornerGeometry corner = new CubeCornerGeometry(0, 0, 0, 0, 0, 0);
            Vector3<double> straight = new Vector3<double>(0, 0, -1);
            double total = 0;
            int orders = 0;
            foreach (int[] order in CubeCornerGeometry.Orders)
            {
                if (corner.Region(order, straight, out double share, out Vector3<double> exit))
                {
                    total += share;
                    ++orders;
                    EXPECT_NEAR((float)exit.x, 0f, 1e-6f);
                    EXPECT_NEAR((float)exit.y, 0f, 1e-6f);
                    EXPECT_NEAR((float)exit.z, 1f, 1e-6f);
                }
            }
            Console.WriteLine("the effective aperture of the ideal cube at normal incidence: " + total + " by " + orders + " orders");
            EXPECT_EQ(6, orders);
            EXPECT_NEAR((float)total, 2f / 3f, 2e-3f);
        }

        [TEST("Retro", "CornerReversesTheRay")]
        public static void CornerReversesTheRay()
        {
            CubeCornerGeometry corner = new CubeCornerGeometry(0, 0, 0, 0, 0, 0);
            RNG rng = new RNG(5);
            int checks = 0;
            for (int i = 0; i < 200; ++i)
            {
                double z = 0.5 + 0.5 * rng.Uniform<Float>(), phi = 2 * Math.PI * rng.Uniform<Float>(), s = std.sqrt(1 - z * z);
                Vector3<double> d = new Vector3<double>(s * std.cos(phi), s * std.sin(phi), -z);
                foreach (int[] order in CubeCornerGeometry.Orders)
                {
                    if (corner.Region(order, d, out double share, out Vector3<double> exit))
                    {
                        ++checks;
                        EXPECT_NEAR((float)exit.x, (float)(-d.x), 1e-5f);
                        EXPECT_NEAR((float)exit.y, (float)(-d.y), 1e-5f);
                        EXPECT_NEAR((float)exit.z, (float)(-d.z), 1e-5f);
                    }
                }
            }
            EXPECT_GT(checks, 100);
        }

        [TEST("Retro", "ApertureFallsWithTheAngle")]
        public static void ApertureFallsWithTheAngle()
        {
            CubeCornerGeometry corner = new CubeCornerGeometry(0, 0, 0, 0, 0, 0);
            double previous = 1;
            foreach (double degrees in new double[] { 0, 20, 40, 55 })
            {
                double a = degrees * Math.PI / 180;
                Vector3<double> d = new Vector3<double>(std.sin(a), 0, -std.cos(a));
                double total = 0;
                foreach (int[] order in CubeCornerGeometry.Orders)
                {
                    if (corner.Region(order, d, out double share, out Vector3<double> exit))
                    {
                        total += share;
                    }
                }
                Console.WriteLine("entry angle " + degrees + ": share " + total);
                EXPECT_LE((float)total, (float)previous + 1e-4f);
                previous = total;
            }
            EXPECT_LT((float)previous, 0.5f);
        }

        private static RetroPrismBxDF Prism(Float sigma, bool metal, Float tilt, bool shortPaths = false)
        {
            SampledWavelengths lambda = Wavelengths();
            CubeCornerGeometry corner = new CubeCornerGeometry(tilt, 0, 0, 3, 3, 3);
            return new RetroPrismBxDF(corner, 1.59f, sigma, metal, GetNamedSpectrum("metal-Al-eta").Sample(lambda), GetNamedSpectrum("metal-Al-k").Sample(lambda), shortPaths, new SampledSpectrum(0f), 0.06f);
        }

        [TEST("Retro", "PrismReturnsTheLight")]
        public static void PrismReturnsTheLight()
        {
            RetroPrismBxDF sheet = Prism(0.01f, false, 0);
            Vector3f wo = Normalize(new Vector3f(0.3f, 0.1f, 0.9f));
            Float onAxis = sheet.f(wo, wo, TransportMode.Radiance)[0];
            Float off = sheet.f(wo, Normalize(new Vector3f(-0.3f, 0.2f, 0.9f)), TransportMode.Radiance)[0];
            Console.WriteLine("prism f toward the source " + onAxis + ", away from it " + off);
            EXPECT_GT(onAxis, 100 * (off + 1e-6f));
        }

        [TEST("Retro", "PrismKeepsTheEnergy")]
        public static void PrismKeepsTheEnergy()
        {
            foreach (bool metal in new bool[] { false, true })
            {
                RetroPrismBxDF sheet = Prism(0.03f, metal, 0);
                foreach (Float cosine in new Float[] { 0.98f, 0.8f, 0.55f, 0.3f })
                {
                    Float sin = (Float)std.sqrt(1 - cosine * cosine);
                    Vector3f wo = new Vector3f(sin, 0, cosine);
                    double sum = 0;
                    int n = 40000;
                    RNG rng = new RNG(9);
                    for (int i = 0; i < n; ++i)
                    {
                        pstd.optional<BSDFSample> s = sheet.Sample_f(wo, rng.Uniform<Float>(), new Point2f(rng.Uniform<Float>(), rng.Uniform<Float>()), TransportMode.Radiance, BxDFReflTransFlags.All);
                        if ((bool)s && s.value().pdf > 0)
                        {
                            sum += s.value().f[0] * std.abs(s.value().wi.z) / s.value().pdf;
                        }
                    }
                    double albedo = sum / n;
                    Console.WriteLine("prism metal " + metal + " cos " + cosine + ": albedo " + albedo);
                    EXPECT_LT((float)albedo, 1.0f);
                    EXPECT_GT((float)albedo, 0.02f);
                }
            }
        }

        [TEST("Retro", "PrismSamplingAgrees")]
        public static void PrismSamplingAgrees()
        {
            RetroPrismBxDF sheet = Prism(0.05f, false, 8);
            Vector3f wo = Normalize(new Vector3f(0.4f, 0.2f, 0.85f));
            RNG rng = new RNG(3);
            for (int i = 0; i < 300; ++i)
            {
                pstd.optional<BSDFSample> s = sheet.Sample_f(wo, rng.Uniform<Float>(), new Point2f(rng.Uniform<Float>(), rng.Uniform<Float>()), TransportMode.Radiance, BxDFReflTransFlags.All);
                if (!s || (s.value().flags & BxDFFlags.Specular) != 0)
                {
                    continue;
                }
                Float f = sheet.f(wo, s.value().wi, TransportMode.Radiance)[0], pdf = sheet.PDF(wo, s.value().wi, TransportMode.Radiance, BxDFReflTransFlags.All);
                EXPECT_NEAR(f, s.value().f[0], 1e-3f * (f + 1e-3f));
                EXPECT_NEAR(pdf, s.value().pdf, 1e-3f * (pdf + 1e-3f));
            }
        }

        [TEST("Retro", "PrismPolarisationIsPhysical")]
        public static void PrismPolarisationIsPhysical()
        {
            RetroPrismBxDF sheet = Prism(0.03f, false, 0);
            Normal3f normal = new Normal3f(0, 0, 1);
            Vector3f tangent = new Vector3f(1, 0, 0);
            BSDF bsdf = new BSDF(normal, normal, tangent, sheet);
            Vector3f wo = Normalize(new Vector3f(0.3f, 0.1f, 0.9f));
            int polarised = 0;
            RNG rng = new RNG(4);
            for (int i = 0; i < 200; ++i)
            {
                pstd.optional<BSDFSample> s = sheet.Sample_f(bsdf, wo, rng.Uniform<Float>(), new Point2f(rng.Uniform<Float>(), rng.Uniform<Float>()), TransportMode.Radiance, BxDFReflTransFlags.All, out bool isPolarised, out PolarisedLightSystem.Attenuation matrix);
                if (!s || !isPolarised || (s.value().flags & BxDFFlags.Specular) != 0)
                {
                    continue;
                }
                ++polarised;
                MuellerMatrix m = matrix.GetMuellerMatrix();
                EXPECT_FALSE(matrix.HasNaNs());
                // The degree of polarisation that the matrix gives to unpolarised light is at most one
                Float intensity = m.m00[0];
                Float degree = (Float)std.sqrt(m.m10[0] * m.m10[0] + m.m20[0] * m.m20[0] + m.m30[0] * m.m30[0]);
                EXPECT_LE(degree, intensity * 1.001f + 1e-5f);
            }
            EXPECT_GT(polarised, 20);
        }

        [TEST("Retro", "BeadTable")]
        public static void BeadTable()
        {
            RetroBeadTable table = RetroBeadTable.Get(1.93f, 90);
            Float near = 0;
            for (int bin = 0; bin < RetroBeadTable.BinCount; ++bin)
            {
                if (RetroBeadTable.BinLowerEdge(bin) < 0.05f)
                {
                    near += 0.5f * (table.weightS[bin] + table.weightP[bin]);
                }
            }
            Console.WriteLine("glass bead n 1.93: returned " + table.total + ", within 0.05 rad " + near);
            EXPECT_LT(table.total, 0.9f);
            EXPECT_GT(table.total, 0.25f);
            EXPECT_GT(near, 0.2f * table.total);
            // A small cap returns less
            EXPECT_LT(RetroBeadTable.Get(1.93f, 15).total, table.total);
        }

        private static RetroBeadBxDF Bead(Float eta, Float coverage)
        {
            SampledWavelengths lambda = Wavelengths();
            return new RetroBeadBxDF(eta, coverage, 90, GetNamedSpectrum("metal-Al-eta").Sample(lambda), GetNamedSpectrum("metal-Al-k").Sample(lambda), new SampledSpectrum(0.6f), new SampledSpectrum(1f));
        }

        [TEST("Retro", "BeadKeepsTheEnergy")]
        public static void BeadKeepsTheEnergy()
        {
            RetroBeadBxDF sheet = Bead(1.93f, 0.65f);
            foreach (Float cosine in new Float[] { 0.98f, 0.8f, 0.5f, 0.2f })
            {
                Float sin = (Float)std.sqrt(1 - cosine * cosine);
                Vector3f wo = new Vector3f(sin, 0, cosine);
                double sum = 0;
                int n = 60000;
                RNG rng = new RNG(11);
                for (int i = 0; i < n; ++i)
                {
                    pstd.optional<BSDFSample> s = sheet.Sample_f(wo, rng.Uniform<Float>(), new Point2f(rng.Uniform<Float>(), rng.Uniform<Float>()), TransportMode.Radiance, BxDFReflTransFlags.All);
                    if ((bool)s && s.value().pdf > 0)
                    {
                        sum += s.value().f[0] * std.abs(s.value().wi.z) / s.value().pdf;
                    }
                }
                double albedo = sum / n;
                Console.WriteLine("bead cos " + cosine + ": albedo " + albedo);
                EXPECT_LT((float)albedo, 1.0f);
                EXPECT_GT((float)albedo, 0.2f);
            }
        }

        [TEST("Retro", "BeadReturnsToTheSource")]
        public static void BeadReturnsToTheSource()
        {
            RetroBeadBxDF sheet = Bead(1.93f, 0.65f);
            Vector3f wo = Normalize(new Vector3f(0.5f, 0.2f, 0.8f));
            Float retro = sheet.f(wo, wo, TransportMode.Radiance)[0];
            Float away = sheet.f(wo, Normalize(new Vector3f(-0.5f, 0.2f, 0.8f)), TransportMode.Radiance)[0];
            Console.WriteLine("bead f toward the source " + retro + ", away " + away);
            EXPECT_GT(retro, 10 * away);
        }

        [TEST("Retro", "BeadSamplingAgrees")]
        public static void BeadSamplingAgrees()
        {
            RetroBeadBxDF sheet = Bead(1.93f, 0.65f);
            Vector3f wo = Normalize(new Vector3f(0.4f, 0.2f, 0.85f));
            RNG rng = new RNG(6);
            for (int i = 0; i < 300; ++i)
            {
                pstd.optional<BSDFSample> s = sheet.Sample_f(wo, rng.Uniform<Float>(), new Point2f(rng.Uniform<Float>(), rng.Uniform<Float>()), TransportMode.Radiance, BxDFReflTransFlags.All);
                if (!s)
                {
                    continue;
                }
                Float f = sheet.f(wo, s.value().wi, TransportMode.Radiance)[0], pdf = sheet.PDF(wo, s.value().wi, TransportMode.Radiance, BxDFReflTransFlags.All);
                EXPECT_NEAR(f, s.value().f[0], 1e-3f * (f + 1e-3f));
                EXPECT_NEAR(pdf, s.value().pdf, 1e-3f * (pdf + 1e-3f));
            }
        }

        [TEST("Retro", "AllPathsAddUp")]
        public static void AllPathsAddUp()
        {
            // an ideal corner loses no light by its geometry: what enters leaves after one, two or three faces, whichever it meets
            CubeCornerGeometry corner = new CubeCornerGeometry(0, 0, 0, 0, 0, 0);
            foreach (double degrees in new double[] { 0, 10, 20, 30, 40 })
            {
                foreach (double azimuth in new double[] { 0, 60, 135 })
                {
                    double a = degrees * Math.PI / 180, b = azimuth * Math.PI / 180;
                    Vector3<double> d = new Vector3<double>(std.sin(a) * std.cos(b), std.sin(a) * std.sin(b), -std.cos(a));
                    double[] byLength = new double[4];
                    foreach (int[] path in CubeCornerGeometry.Paths)
                    {
                        if (corner.Region(path, d, out double share, out Vector3<double> exit))
                        {
                            byLength[path.Length] += share;
                        }
                    }
                    double total = byLength[1] + byLength[2] + byLength[3];
                    Console.WriteLine("angle " + degrees + " azimuth " + azimuth + ": one face " + byLength[1] + ", two " + byLength[2] + ", three " + byLength[3] + ", total " + total);
                    EXPECT_NEAR((float)total, 1f, 2e-3f);
                }
            }
        }

        [TEST("Retro", "TintAbsorbsAlongTheRay")]
        public static void TintAbsorbsAlongTheRay()
        {
            SampledWavelengths lambda = Wavelengths();
            CubeCornerGeometry corner = new CubeCornerGeometry(0, 0, 0, 3, 3, 3);
            Vector3f wo = Normalize(new Vector3f(0.3f, 0.1f, 0.9f));
            Float clear = 0, dim = 0, dimmer = 0;
            foreach (Float sigma in new Float[] { 0f, 5f, 20f })
            {
                RetroPrismBxDF sheet = new RetroPrismBxDF(corner, 1.59f, 0.03f, false, default, default, false, new SampledSpectrum(sigma), 0.06f);
                Float value = sheet.f(wo, wo, TransportMode.Radiance)[0];
                if (sigma == 0)
                {
                    clear = value;
                }
                else if (sigma == 5)
                {
                    dim = value;
                }
                else
                {
                    dimmer = value;
                }
            }
            Console.WriteLine("tinted plastic: " + clear + " , " + dim + " , " + dimmer);
            EXPECT_LT(dim, 0.9f * clear);
            EXPECT_LT(dimmer, 0.7f * dim);
            EXPECT_GT(dimmer, 0f);
        }

        [TEST("Retro", "DispersionMovesTheBeadCone")]
        public static void DispersionMovesTheBeadCone()
        {
            // the mean angle of the return depends on the index of the glass: a coloured fringe round the source
            Float[] mean = new Float[2];
            int k = 0;
            foreach (Float eta in new Float[] { 1.90f, 1.96f })
            {
                RetroBeadTable table = RetroBeadTable.Get(eta, 90);
                Float sum = 0, weight = 0;
                for (int bin = 0; bin < RetroBeadTable.BinCount; ++bin)
                {
                    Float power = 0.5f * (table.weightS[bin] + table.weightP[bin]);
                    sum += power * RetroBeadTable.BinLowerEdge(bin);
                    weight += power;
                }
                mean[k++] = sum / weight;
            }
            Console.WriteLine("mean angle of the return: n 1.90 " + mean[0] + " rad, n 1.96 " + mean[1] + " rad");
            EXPECT_GT(std.abs(mean[0] - mean[1]), 0.005f);
        }
    }
}
