// (not in pbrt-v4) Tests of the drops and the ice crystals of mie_medium.cs and ice_halo.cs.

using System;
using testing;
using static pbrt.pbrt;

namespace pbrt
{
    public static unsafe class MieMediumTests
    {
        static MieSpecies Water(double reff, double veff, int radii, double lambda)
        {
            double minimum = reff * Math.Max(0.15, 1 - 5 * Math.Sqrt(veff)), maximum = reff * Math.Min(6.0, 1 + 7 * Math.Sqrt(veff));
            return new MieSpecies(WaterData.Wavelength, WaterData.Real, WaterData.Imaginary, MieSpecies.LogarithmicRadii(minimum, maximum, radii),
                                  MieSpecies.GammaWeights(minimum, maximum, reff, veff, radii), 1.0, lambda, 10, 1, MieSpecies.FineAngles());
        }

        // The angle of the largest value of P11 between two angles (degrees)
        static double Peak(MieSpecies species, int wavelength, double from, double to)
        {
            double best = -1, where = 0;
            for (int j = 0; j < species.Angles.Length; ++j)
            {
                double degrees = species.Angles[j] * 180 / Math.PI;
                if (degrees >= from && degrees <= to && species.P11[wavelength][j] > best)
                {
                    best = species.P11[wavelength][j];
                    where = degrees;
                }
            }
            return where;
        }

        // Drops a fifth of a millimetre across make the primary bow near 138 degrees and the secondary near 129, and the glory of small drops is a peak of the
        // backscatter at 180 degrees
        [TEST("MieMedium", "Bows")]
        public static void Bows()
        {
            MieSpecies rain = Water(100, 0.02, 60, 550);
            double primary = Peak(rain, 0, 130, 145), secondary = Peak(rain, 0, 122, 133);
            Console.WriteLine("[MieMedium] primary " + primary.ToString("F2") + ", secondary " + secondary.ToString("F2"));
            // (the maximum of the Airy pattern is on the bright side of the angle of geometrical optics: 137.7 and 129.6 degrees)
            EXPECT_TRUE(primary > 137.7 && primary < 140.5);
            EXPECT_TRUE(secondary > 125.0 && secondary < 129.6);
            // the red bow is at the larger angle from the antisolar point, so at a smaller scattering angle than the blue one
            MieSpecies red = Water(100, 0.02, 60, 650), blue = Water(100, 0.02, 60, 450);
            EXPECT_TRUE(Peak(red, 0, 130, 145) < Peak(blue, 0, 130, 145));
            MieSpecies fog = Water(8, 0.02, 80, 550);
            int last = fog.Angles.Length - 1;
            EXPECT_TRUE(fog.P11[0][last] > fog.P11[0][last - 10 * 3]);
        }

        // The table is normalised, and the file of the cache gives it back
        [TEST("MieMedium", "CacheRoundTrip")]
        public static void CacheRoundTrip()
        {
            MieSpecies rain = Water(20, 0.05, 40, 550);
            double integral = 0;
            for (int j = 1; j < rain.Angles.Length; ++j)
            {
                integral += 0.5 * (rain.P11[0][j] * Math.Sin(rain.Angles[j]) + rain.P11[0][j - 1] * Math.Sin(rain.Angles[j - 1])) * (rain.Angles[j] - rain.Angles[j - 1]) * 2 * Math.PI;
            }
            EXPECT_NEAR(integral, 1.0, 0.01);
            string key = "test " + Guid.NewGuid();
            MieSpecies first = MieSpecies.Cached(key, () => rain);
            MieSpecies second = MieSpecies.Cached(key, () => { throw new Exception("computed again"); });
            EXPECT_EQ(first.Angles.Length, second.Angles.Length);
            for (int j = 0; j < second.Angles.Length; j += 7)
            {
                EXPECT_NEAR(second.P11[0][j], rain.P11[0][j], 1e-12 + 1e-12 * rain.P11[0][j]);
                EXPECT_NEAR(second.P34[0][j], rain.P34[0][j], 1e-12 + 1e-12 * Math.Abs(rain.P34[0][j]));
            }
        }

        // The halo of random hexagonal columns: the 22 degree halo with its red edge inside, and the 46 degree halo
        [TEST("MieMedium", "Halo")]
        public static void Halo()
        {
            MieSpecies ice = IceHalo.Build(1.0, 0.2, 400000, 150);
            // 360, 510, 660, 810
            double red = Peak(ice, 2, 15, 30), blue = Peak(ice, 1, 15, 30);
            double outer = Peak(ice, 2, 40, 55);
            Console.WriteLine("[MieMedium] 22 halo red " + red.ToString("F2") + ", blue " + blue.ToString("F2") + ", outer " + outer.ToString("F2"));
            EXPECT_NEAR(red, 21.8, 0.7);
            EXPECT_TRUE(red < blue + 1e-9);
            EXPECT_NEAR(outer, 45.7, 1.5);
            // no light between the halos inside the 22 degrees but the diffraction wing of the forward peak, and the polarisation of the halo is small but there
            int inside = 0, atHalo = 0;
            for (int j = 0; j < ice.Angles.Length; ++j)
            {
                double degrees = ice.Angles[j] * 180 / Math.PI;
                if (Math.Abs(degrees - 15) < 0.1) { inside = j; }
                if (Math.Abs(degrees - 21.9) < 0.1) { atHalo = j; }
            }
            EXPECT_TRUE(ice.P11[2][atHalo] > 20 * ice.P11[2][inside]);
        }

        // The plates make the sun dogs: the light of the sun that they scatter into the horizon at the height of the sun is far above that out of it
        [TEST("MieMedium", "SunDogs")]
        public static void SunDogs()
        {
            IceHalo.OrientedSetup setup = new IceHalo.OrientedSetup(0, 0.866, 0.5, "plate", 1.0);
            IceHalo.OrientedTable table = IceHalo.OrientedTable.Build(setup, 0.3, 0.5, 400000, 100);
            // the sunlight travels along (0, -0.866, -0.5); the scattered light that reaches an observer who sees the parhelion at 25 degrees of azimuth from the sun and the height of the sun
            double azimuth = (-90 + 25) * Math.PI / 180;
            double onCircle = table.Value(table.p11, 550, Math.Cos(azimuth) * 0.866, Math.Sin(azimuth) * 0.866, -0.5);
            double offCircle = table.Value(table.p11, 550, Math.Cos(azimuth) * 0.5, Math.Sin(azimuth) * 0.5, -0.866);
            Console.WriteLine("[MieMedium] on the circle " + onCircle.ToString("G4") + ", off it " + offCircle.ToString("G4"));
            EXPECT_TRUE(onCircle > 30 * offCircle);
            // normalised: the integral over the sphere is one
            double sum = 0;
            int n = 120;
            for (int a = 0; a < n; ++a)
            {
                double polar = (a + 0.5) * Math.PI / n;
                for (int b = 0; b < 2 * n; ++b)
                {
                    double az = (b + 0.5) * Math.PI / n - Math.PI;
                    double dir = -Math.PI / 2 + az;
                    sum += table.Value(table.p11, 550, Math.Sin(polar) * Math.Cos(dir), Math.Sin(polar) * Math.Sin(dir), Math.Cos(polar)) * Math.Sin(polar) * (Math.PI / n) * (Math.PI / n);
                }
            }
            EXPECT_NEAR(sum, 1.0, 0.1);
        }

        static string Scene(string integrator, string options, string medium)
        {
            return "LookAt 0 -6 1  0 0 0  0 0 1\nCamera \"perspective\" \"float fov\" 30\nSampler \"independent\"\n" +
                   "Integrator \"" + integrator + "\" \"string passorder\" \"scatter\" \"integer maxdepth\" 6 " + options + "\n" +
                   "Film \"rgb\" \"float iso\" 100 \"integer xresolution\" 16 \"integer yresolution\" 12 \"string filename\" \"out.exr\"\nWorldBegin\n" +
                   "MakeNamedMedium \"drops\" \"string type\" \"homogeneous\" " + medium + "\n" +
                   "LightSource \"infinite\" \"rgb L\" [0.1 0.12 0.2]\nLightSource \"distant\" \"point3 from\" [3 4 2] \"point3 to\" [0 0 0] \"rgb L\" [3 3 3]\n" +
                   "AttributeBegin\n  MediumInterface \"drops\" \"\"\n  Material \"interface\"\n  Shape \"sphere\" \"float radius\" 2\nAttributeEnd\n";
        }

        // The four integrators give one image of a cloud of drops and of ice crystals, and the polarised walk too
        [TEST("MieMedium", "IntegratorsAgree")]
        public static void IntegratorsAgree()
        {
            foreach (string medium in new string[] { "\"string phase\" \"mie\" \"float reff\" 15 \"float veff\" 0.05 \"integer radii\" 60 \"float extinction\" 0.8",
                                                     "\"string phase\" \"ice\" \"integer orientations\" 40000 \"float wavelengthstep\" 50 \"float extinction\" 0.8",
                                                     "\"string phase\" \"ice\" \"string orientation\" \"plate\" \"vector3 sun\" [3 4 2] \"integer orientations\" 40000 \"integer orientedorientations\" 60000 \"float orientedstep\" 80 \"float wavelengthstep\" 80 \"float extinction\" 0.8" })
            {
                // the forward peaks of the phase functions make the mean of one image uncertain by several percent: the reference is the mean of three seeds and the tolerance 15%
                double[] expected = new double[3];
                foreach (int seed in new int[] { 9, 13, 17 })
                {
                    OslRender reference = OslRenderTools.Render("mie_ref", Scene("volpath", "", medium), 2048, seed);
                    ASSERT_TRUE(reference != null);
                    double[] part = reference.ChannelMeans();
                    for (int c = 0; c < 3; ++c)
                    {
                        expected[c] += part[c] / 3;
                    }
                }
                foreach (string integrator in new string[] { "integralvolpath", "bdpt", "integralbdpt" })
                {
                    foreach (string options in new string[] { "", "\"bool polarised\" true" })
                    {
                        OslRender render = OslRenderTools.Render("mie_" + integrator + (options.Length > 0 ? "p" : ""), Scene(integrator, options, medium), 2048, 11);
                        ASSERT_TRUE(render != null);
                        double[] mean = render.ChannelMeans();
                        for (int c = 0; c < 3; ++c)
                        {
                            Console.WriteLine("[MieMedium] " + integrator + " " + options + " channel " + c + ": ratio " + (mean[c] / expected[c]).ToString("F4"));
                            EXPECT_NEAR(mean[c] / expected[c], 1.0, 0.15);
                        }
                    }
                }
            }
        }
    }
}
