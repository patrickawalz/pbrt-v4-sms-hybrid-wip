// (not in pbrt-v4) Tests of the pleochroic medium (pleochroic.cs).

using System;
using testing;
using static pbrt.pbrt;

namespace pbrt
{
    public static unsafe class PleochroicTests
    {
        static PleochroicData Make(Float x, Float y, Float z)
        {
            PleochroicData data = new PleochroicData();
            Float[] values = { x, y, z };
            for (int i = 0; i < 3; ++i)
            {
                data.absorption[i] = new DenselySampledSpectrum(new ConstantSpectrum(values[i]));
            }
            data.axes[0] = new Vector3f(1, 0, 0);
            data.axes[1] = new Vector3f(0, 1, 0);
            data.axes[2] = new Vector3f(0, 0, 1);
            return data;
        }

        // Along an axis the two modes are the absorptions of the other two axes; across the diagonal of x and y they are that of z and the mean of the two
        [TEST("Pleochroic", "Modes")]
        public static void Modes()
        {
            PleochroicData data = Make(1, 3, 7);
            SampledWavelengths lambda = SampledWavelengths.SampleVisible(0.5f);
            SampledSpectrum larger, smaller;
            data.Modes(new Vector3f(0, 0, 1), lambda, out larger, out smaller);
            EXPECT_NEAR(larger[0], 3.0, 1e-4);
            EXPECT_NEAR(smaller[0], 1.0, 1e-4);
            data.Modes(new Vector3f(1, 0, 0), lambda, out larger, out smaller);
            EXPECT_NEAR(larger[0], 7.0, 1e-4);
            EXPECT_NEAR(smaller[0], 3.0, 1e-4);
            Float r = 1 / (Float)Math.Sqrt(2.0);
            data.Modes(new Vector3f(r, r, 0), lambda, out larger, out smaller);
            EXPECT_NEAR(larger[0], 7.0, 1e-4);
            EXPECT_NEAR(smaller[0], 2.0, 1e-4);
            // a uniaxial crystal (x = y): along the axis both modes are the ordinary one
            PleochroicData uniaxial = Make(2, 2, 5);
            uniaxial.Modes(new Vector3f(0, 0, 1), lambda, out larger, out smaller);
            EXPECT_NEAR(larger[0], 2.0, 1e-4);
            EXPECT_NEAR(smaller[0], 2.0, 1e-4);
        }

        // The modes of the lines are an even split, so that the transmittance of the walk is the mean of the two exponentials
        [TEST("Pleochroic", "ModeSplit")]
        public static void ModeSplit()
        {
            Random random = new Random(5);
            int upper = 0, flips = 0, count = 200000;
            for (int i = 0; i < count; ++i)
            {
                double z = 2 * random.NextDouble() - 1, phi = 2 * Math.PI * random.NextDouble(), s = Math.Sqrt(1 - z * z);
                Vector3f d = new Vector3f((Float)(s * Math.Cos(phi)), (Float)(s * Math.Sin(phi)), (Float)z);
                Point3f p = new Point3f((Float)(random.NextDouble() * 4 - 2), (Float)(random.NextDouble() * 4 - 2), (Float)(random.NextDouble() * 4 - 2));
                if (PleochroicData.UpperMode(p, d))
                {
                    ++upper;
                }
                // a point further along the same line is on the same line: the same mode
                Point3f q = new Point3f(p.x + 0.7f * d.x, p.y + 0.7f * d.y, p.z + 0.7f * d.z);
                if (i < 20000 && PleochroicData.UpperMode(p, d) != PleochroicData.UpperMode(q, d))
                {
                    ++flips;
                }
            }
            // (a line is one mode but for a rounding step of the quantum, which the larger majorant makes harmless)
            EXPECT_TRUE(flips < 40);
            EXPECT_NEAR((double)upper / count, 0.5, 0.01);
        }

        static string Scene(string integrator, string options)
        {
            return "LookAt 0 -6 1  0 0 0  0 0 1\nCamera \"perspective\" \"float fov\" 30\nSampler \"independent\"\n" +
                   "Integrator \"" + integrator + "\" \"string passorder\" \"scatter\" \"integer maxdepth\" 8 " + options + "\n" +
                   "Film \"rgb\" \"float iso\" 100 \"integer xresolution\" 16 \"integer yresolution\" 12 \"string filename\" \"out.exr\"\nWorldBegin\n" +
                   "MakeNamedMedium \"gem\" \"string type\" \"homogeneous\" \"string pleochroic\" \"true\" \"rgb sigma_a_x\" [0.2 1.5 1.5] \"rgb sigma_a_y\" [1.5 0.2 1.5] \"rgb sigma_a_z\" [1.5 1.5 0.2] \"rgb sigma_s\" [0.3 0.3 0.3] \"vector3 axis_x\" [1 1 0] \"vector3 axis_z\" [0 0 1]\n" +
                   "LightSource \"infinite\" \"rgb L\" [0.2 0.2 0.2]\nLightSource \"distant\" \"point3 from\" [3 4 2] \"point3 to\" [0 0 0] \"rgb L\" [3 3 3]\n" +
                   "AttributeBegin\n  MediumInterface \"gem\" \"\"\n  Material \"interface\"\n  Shape \"sphere\" \"float radius\" 1.5\nAttributeEnd\n";
        }

        // The four integrators give one image of a scattering pleochroic medium, and the polarised walk too
        [TEST("Pleochroic", "IntegratorsAgree")]
        public static void IntegratorsAgree()
        {
            OslRender reference = OslRenderTools.Render("pleo_ref", Scene("volpath", ""), 512, 9);
            ASSERT_TRUE(reference != null);
            double[] expected = reference.ChannelMeans();
            foreach (string integrator in new string[] { "integralvolpath", "bdpt", "integralbdpt" })
            {
                foreach (string options in new string[] { "", "\"bool polarised\" true" })
                {
                    OslRender render = OslRenderTools.Render("pleo_" + integrator + (options.Length > 0 ? "p" : ""), Scene(integrator, options), 512, 11);
                    ASSERT_TRUE(render != null);
                    double[] mean = render.ChannelMeans();
                    for (int c = 0; c < 3; ++c)
                    {
                        Console.WriteLine("[Pleochroic] " + integrator + " " + options + " channel " + c + ": ratio " + (mean[c] / expected[c]).ToString("F4"));
                        EXPECT_NEAR(mean[c] / expected[c], 1.0, 0.06);
                    }
                }
            }
        }
    }
}
