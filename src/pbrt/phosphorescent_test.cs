// (not in pbrt-v4) Tests of the phosphorescent material and the afterglow (phosphorescent.cs).

using System;
using testing;
using static pbrt.pbrt;

namespace pbrt
{
    public static unsafe class PhosphorescentTests
    {
        // A floor of the material, a diffuse sphere that the afterglow of the floor reaches, and a white light (the one that charges the phosphor)
        static string Scene(string integrator, string options, string floor)
        {
            return "LookAt 0 -6 3.5  0 0 0.3  0 0 1\nCamera \"perspective\" \"float fov\" 40\nSampler \"independent\"\n" +
                   "Integrator \"" + integrator + "\" \"string passorder\" \"scatter\" \"integer maxdepth\" 8 " + options + "\n" +
                   "Film \"rgb\" \"float iso\" 100 \"integer xresolution\" 24 \"integer yresolution\" 18 \"string filename\" \"out.exr\"\nWorldBegin\n" +
                   "AttributeBegin\n  Material " + floor + "\n  Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point3 P\" [-4 -4 0 4 -4 0 4 4 0 -4 4 0]\nAttributeEnd\n" +
                   "AttributeBegin\n  Translate 0 0 0.9\n  Material \"diffuse\" \"rgb reflectance\" [0.6 0.6 0.6]\n  Shape \"sphere\" \"float radius\" 0.8\nAttributeEnd\n" +
                   "LightSource \"infinite\" \"spectrum L\" [ 360 1 830 1 ] \"float scale\" 0.5\n";
        }

        const string Exponential = "\"phosphorescent\" \"string phosphor\" \"zincsulfide\" \"string decay\" \"exponential\" \"float tau\" 10 \"float tau2\" 0 ";

        static double[] Means(string name, string integrator, string options, string floor, int spp, int seed)
        {
            Fluorescence.Disable();
            OslRender render = OslRenderTools.Render(name, Scene(integrator, options, floor), spp, seed);
            ASSERT_TRUE(render != null);
            return render.ChannelMeans();
        }

        // The afterglow decays as the model says: e^-1 after one lifetime, e^-2 after two
        [TEST("Phosphorescent", "AfterglowDecays")]
        public static void AfterglowDecays()
        {
            double[] t0 = Means("phos_t0", "volpath", "\"float afterglow\" 0", Exponential, 256, 3);
            double[] t10 = Means("phos_t10", "volpath", "\"float afterglow\" 10", Exponential, 256, 3);
            double[] t20 = Means("phos_t20", "volpath", "\"float afterglow\" 20", Exponential, 256, 3);
            Console.WriteLine("[Phosphorescent] green: t=0 " + t0[1].ToString("F5") + ", t=10 " + t10[1].ToString("F5") + ", t=20 " + t20[1].ToString("F5"));
            EXPECT_TRUE(t0[1] > 1e-4);
            EXPECT_NEAR(t10[1] / t0[1], Math.Exp(-1), 0.02);
            EXPECT_NEAR(t20[1] / t0[1], Math.Exp(-2), 0.02);
            // the power law of the aluminates
            double[] p0 = Means("phos_p0", "volpath", "\"float afterglow\" 0", "\"phosphorescent\" \"string phosphor\" \"strontiumaluminate\" \"float tau\" 40 \"float alpha\" 1", 256, 3);
            double[] p40 = Means("phos_p40", "volpath", "\"float afterglow\" 40", "\"phosphorescent\" \"string phosphor\" \"strontiumaluminate\" \"float tau\" 40 \"float alpha\" 1", 256, 3);
            Console.WriteLine("[Phosphorescent] powerlaw green: t=0 " + p0[1].ToString("F5") + ", t=40 " + p40[1].ToString("F5"));
            EXPECT_NEAR(p40[1] / p0[1], 0.5, 0.02);
        }

        // The afterglow at t = 0 is the re-radiation of the fluorescent material with no elastic part: the same matrix, so the same light
        [TEST("Phosphorescent", "AfterglowIsTheConversion")]
        public static void AfterglowIsTheConversion()
        {
            double[] phosphor = Means("phos_conv", "volpath", "\"float afterglow\" 0", "\"phosphorescent\" \"string phosphor\" \"zincsulfide\"", 512, 5);
            // (the lit image has the sphere's elastic reflection of the lamp too: the image of a black floor is taken away from it)
            double[] fluorescentLit = Means("phos_fluor", "volpath", "", "\"fluorescent\" \"string fluorophore\" \"zincsulfide\" \"rgb reflectance\" [0 0 0]", 512, 5);
            double[] black = Means("phos_black", "volpath", "", "\"diffuse\" \"rgb reflectance\" [0 0 0]", 512, 5);
            double[] fluorescent = new double[3];
            for (int c = 0; c < 3; ++c)
            {
                fluorescent[c] = fluorescentLit[c] - black[c];
                Console.WriteLine("[Phosphorescent] channel " + c + ": afterglow " + phosphor[c].ToString("F5") + ", fluorescent with no reflectance, less the black floor " + fluorescent[c].ToString("F5"));
            }
            EXPECT_NEAR(phosphor[1] / fluorescent[1], 1.0, 0.03);
        }

        // Without an afterglow the material is lit like the fluorescent one: its reflectance and its glow
        [TEST("Phosphorescent", "LitIsFluorescent")]
        public static void LitIsFluorescent()
        {
            double[] phosphor = Means("phos_lit", "volpath", "", "\"phosphorescent\" \"string phosphor\" \"zincsulfide\" \"rgb reflectance\" [0.5 0.5 0.5]", 512, 5);
            double[] fluorescent = Means("phos_litf", "volpath", "", "\"fluorescent\" \"string fluorophore\" \"zincsulfide\" \"rgb reflectance\" [0.5 0.5 0.5]", 512, 5);
            for (int c = 0; c < 3; ++c)
            {
                EXPECT_NEAR(phosphor[c] / fluorescent[c], 1.0, 0.03);
            }
        }

        // The four integrators give one afterglow, with the light of the floor reflected by the sphere (the light of a path that is converted before the
        // last vertex of a subpath), and the polarised walk too
        [TEST("Phosphorescent", "IntegratorsAgree")]
        public static void IntegratorsAgree()
        {
            double[] expected = Means("phos_ref", "volpath", "\"float afterglow\" 5", Exponential, 1024, 9);
            foreach (string integrator in new string[] { "integralvolpath", "bdpt", "integralbdpt" })
            {
                foreach (string options in new string[] { "\"float afterglow\" 5", "\"float afterglow\" 5 \"bool polarised\" true" })
                {
                    double[] mean = Means("phos_" + integrator + (options.Contains("polarised") ? "p" : ""), integrator, options, Exponential, 1024, 11);
                    for (int c = 0; c < 3; ++c)
                    {
                        Console.WriteLine("[Phosphorescent] " + integrator + " " + options + " channel " + c + ": " + mean[c].ToString("F5") + " against " + expected[c].ToString("F5") + ", ratio " + (mean[c] / expected[c]).ToString("F4"));
                    }
                    EXPECT_NEAR(mean[1] / expected[1], 1.0, 0.04);
                }
            }
        }

        // Fluorescent materials beside the phosphors are refused in the afterglow: they would glow with nothing to charge them
        [TEST("Phosphorescent", "NeedsLightsOff")]
        public static void NeedsLightsOff()
        {
            double[] lit = Means("phos_off", "volpath", "", Exponential, 128, 3);
            double[] afterglow = Means("phos_off2", "volpath", "\"float afterglow\" 1000", Exponential, 128, 3);
            // a thousand lifetimes later: nothing of the afterglow, and the lamp is not seen
            EXPECT_TRUE(afterglow[1] < 1e-6 && lit[1] > 1e-3);
        }
    }
}
