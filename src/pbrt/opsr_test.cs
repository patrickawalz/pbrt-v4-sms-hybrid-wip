// (not in pbrt-v4) Tests of optimised path space regularisation (opsr.cs).

using System;
using testing;
using static pbrt.pbrt;

namespace pbrt
{
    public static unsafe class OpsrTests
    {
        static OpsrSettings Settings(string strength)
        {
            OpsrSettings settings = new OpsrSettings();
            settings.strength = strength;
            if (strength == "low")
            {
                settings.tables = new float[][] { OpsrTables.Low2d, OpsrTables.Low3d, OpsrTables.Low4d, OpsrTables.Low5d };
            }
            else
            {
                settings.tables = new float[][] { OpsrTables.Moderate2d, OpsrTables.Moderate3d, OpsrTables.Moderate4d, OpsrTables.Moderate5d };
            }
            return settings;
        }

        // 4^2 + 4^3 + 4^4 + 4^5 = 1360 attenuation factors for each strength, the number of the paper
        [TEST("Opsr", "TablesHaveTheLearntSizes")]
        public static void TablesHaveTheLearntSizes()
        {
            EXPECT_EQ(OpsrTables.Low2d.Length + OpsrTables.Low3d.Length + OpsrTables.Low4d.Length + OpsrTables.Low5d.Length, 1360);
            EXPECT_EQ(OpsrTables.Moderate5d.Length, 1024);
            EXPECT_EQ(OpsrTables.Strong4d.Length, 256);
            EXPECT_EQ(OpsrTables.Aggressive3d.Length, 64);
            EXPECT_EQ(OpsrTables.Aggressive2d.Length, 16);
            foreach (float[] table in new float[][] { OpsrTables.Low5d, OpsrTables.Moderate5d, OpsrTables.Strong5d, OpsrTables.Aggressive5d })
            {
                foreach (float factor in table)
                {
                    EXPECT_TRUE(factor >= 0 && factor <= 1);
                }
            }
        }

        // min(floor((2^sqrt(alpha) - 1)(Q + 1)), Q - 1) with Q = 4: the levels of the paper (Section 4.4)
        [TEST("Opsr", "RoughnessLevels")]
        public static void RoughnessLevels()
        {
            EXPECT_EQ(Opsr.RoughnessToBin(new Vector2f(0, 0)), 0);
            EXPECT_EQ(Opsr.RoughnessToBin(new Vector2f(0.03f, 0.03f)), 0);
            EXPECT_EQ(Opsr.RoughnessToBin(new Vector2f(0.1f, 0.1f)), 1);
            EXPECT_EQ(Opsr.RoughnessToBin(new Vector2f(0.3f, 0.3f)), 2);
            EXPECT_EQ(Opsr.RoughnessToBin(new Vector2f(1, 1)), 3);
            EXPECT_EQ(Opsr.RoughnessToBin(new Vector2f(5, 5)), 3);
            // the smaller of the two roughnesses of an anisotropic vertex
            EXPECT_EQ(Opsr.RoughnessToBin(new Vector2f(1, 0.03f)), 0);
        }

        // Equation 11 with the factor of the table: 1 - (1 - alpha_last) * product of (1 - gamma alpha_i)
        [TEST("Opsr", "AccumulatedRoughnessIsEquation11")]
        public static void AccumulatedRoughnessIsEquation11()
        {
            Opsr.settings = Settings("moderate");
            OpsrPath path = OpsrPath.Begin();
            path.Append(new Vector2f(1, 1));
            // one vertex: the direct illumination keeps its own roughness
            Vector2f direct = path.Accumulated();
            EXPECT_NEAR(direct.x, 1.0, 1e-6);
            path = OpsrPath.Begin();
            path.Append(new Vector2f(1, 1));
            path.Append(new Vector2f(0.03f, 0.03f));
            // the path type of a diffuse vertex and a polished one: level 3 and level 0, the index 3 of the 2 vertex table
            double gamma = OpsrTables.Moderate2d[3];
            Vector2f accumulated = path.Accumulated();
            double expected = 1 - (1 - 0.03) * (1 - gamma * 1);
            Console.WriteLine("[Opsr] diffuse then polished: gamma " + gamma.ToString("F5") + ", accumulated " + accumulated.x.ToString("F5") + ", expected " + expected.ToString("F5"));
            EXPECT_NEAR(accumulated.x, expected, 1e-5);
            EXPECT_NEAR(accumulated.y, expected, 1e-5);
            // three vertices
            path = OpsrPath.Begin();
            path.Append(new Vector2f(1, 1));
            path.Append(new Vector2f(0.1f, 0.1f));
            path.Append(new Vector2f(0.03f, 0.03f));
            int index = 3 + 4 * 1 + 16 * 0;
            double gamma3 = OpsrTables.Moderate3d[index];
            double expected3 = 1 - (1 - 0.03) * (1 - gamma3 * 1) * (1 - gamma3 * 0.1);
            EXPECT_NEAR(path.Accumulated().x, expected3, 1e-5);
            Opsr.Disable();
        }

        // A path of more than five vertices: the first five become one virtual vertex, then the recursion goes on (Equation 14)
        [TEST("Opsr", "LongPathRecursion")]
        public static void LongPathRecursion()
        {
            Opsr.settings = Settings("moderate");
            Random random = new Random(3);
            for (int length = 2; length <= 14; ++length)
            {
                for (int trial = 0; trial < 20; ++trial)
                {
                    float[] roughness = new float[length];
                    OpsrPath path = OpsrPath.Begin();
                    for (int i = 0; i < length; ++i)
                    {
                        roughness[i] = (float)random.NextDouble();
                        path.Append(new Vector2f(roughness[i], roughness[i]));
                    }
                    Vector2f accumulated = path.Accumulated();
                    // never less than the roughness of the last vertex, never more than one
                    EXPECT_TRUE(accumulated.x >= roughness[length - 1] - 1e-6f && accumulated.x <= 1 + 1e-6f);
                    // the same by the equations written out
                    double expected = Oracle(roughness, Opsr.settings);
                    EXPECT_NEAR(accumulated.x, expected, 1e-5);
                }
            }
            Opsr.Disable();
        }

        // The recursion of path_opsr_learnt.cpp again, over arrays
        static double Oracle(float[] r, OpsrSettings settings)
        {
            int n = r.Length;
            if (n == 1)
            {
                return r[0];
            }
            Func<int, int, double, bool, double> factor = (size, start, virtualValue, useVirtual) =>
            {
                int length = Math.Min(size, 5);
                int index = 0, weight = 1;
                for (int i = start; i < start + length; ++i)
                {
                    double value = (i == start && useVirtual) ? virtualValue : r[i];
                    int bin = (int)Math.Min(Math.Floor((Math.Pow(2, Math.Sqrt(value)) - 1) * 5), 3);
                    index += weight * bin;
                    weight *= 4;
                }
                return settings.tables[length - 2][index];
            };
            int processed = 0;
            double attenuation = factor(n, 0, 0, false);
            double virtualRoughness = r[0];
            while (true)
            {
                double accumulated = 1;
                if (n - processed <= 5)
                {
                    accumulated *= 1 - attenuation * virtualRoughness;
                    for (int i = processed + 1; i < n - 1; ++i)
                    {
                        accumulated *= 1 - attenuation * r[i];
                    }
                    accumulated *= 1 - r[n - 1];
                    return 1 - accumulated;
                }
                int last = processed + 4;
                for (int i = processed; i < last; ++i)
                {
                    accumulated *= 1 - attenuation * r[i];
                }
                accumulated *= 1 - r[last];
                processed += 4;
                virtualRoughness = 1 - accumulated;
                attenuation = factor(n - processed, last, virtualRoughness, true);
            }
        }

        // The roughened BxDF is a copy: the BxDF of the path keeps its own distribution; a delta lobe and a diffuse BxDF are not roughened
        [TEST("Opsr", "RoughenedBxDFIsACopy")]
        public static void RoughenedBxDFIsACopy()
        {
            SampledSpectrum eta = new SampledSpectrum(0.2f), k = new SampledSpectrum(3.0f);
            ConductorBxDF polished = new ConductorBxDF(new TrowbridgeReitzDistribution(0.03f, 0.03f), eta, k);
            BxDF wider = polished.OpsrRoughened(new Vector2f(0.3f, 0.3f), default);
            EXPECT_TRUE(!ReferenceEquals(wider, polished));
            EXPECT_NEAR(polished.Distribution().AlphaX(), 0.03, 1e-6);
            EXPECT_NEAR(((ConductorBxDF)wider).Distribution().AlphaX(), 0.3, 1e-6);
            EXPECT_NEAR(polished.OpsrRoughness(0).x, 0.03, 1e-6);
            ConductorBxDF mirror = new ConductorBxDF(new TrowbridgeReitzDistribution(0, 0), eta, k);
            EXPECT_TRUE(ReferenceEquals(mirror.OpsrRoughened(new Vector2f(0.3f, 0.3f), default), mirror));
            DiffuseBxDF diffuse = new DiffuseBxDF(new SampledSpectrum(0.5f));
            EXPECT_NEAR(diffuse.OpsrRoughness(0).x, 1.0, 1e-6);
            EXPECT_TRUE(ReferenceEquals(diffuse.OpsrRoughened(new Vector2f(1, 1), default), diffuse));
            // the lobe is wider: the same pair of directions off the mirror direction has more of it
            Vector3f wo = Normalize(new Vector3f(0.3f, 0, 1));
            Vector3f wi = Normalize(new Vector3f(-0.9f, 0.3f, 1));
            Float narrow = polished.f(wo, wi, TransportMode.Radiance)[0];
            Float broad = wider.f(wo, wi, TransportMode.Radiance)[0];
            Console.WriteLine("[Opsr] f off the mirror direction: alpha 0.03 " + narrow + ", alpha 0.3 " + broad);
            EXPECT_TRUE(broad > 10 * narrow);
        }

        // A coated diffuse BxDF has two layers: the roughness of the path is accumulated for each, the coat is roughened and the diffuse layer is not
        [TEST("Opsr", "LayeredBxDFHasTwoLayers")]
        public static void LayeredBxDFHasTwoLayers()
        {
            DielectricBxDF coat = new DielectricBxDF(1.5f, new TrowbridgeReitzDistribution(0.05f, 0.05f));
            DiffuseBxDF base_ = new DiffuseBxDF(new SampledSpectrum(0.5f));
            CoatedDiffuseBxDF coated = new CoatedDiffuseBxDF(coat, base_, 0.01f, new SampledSpectrum(0f), 0f, 10, 1);
            EXPECT_EQ(coated.OpsrLayers(), 2);
            EXPECT_NEAR(coated.OpsrRoughness(0).x, 0.05, 1e-6);
            EXPECT_NEAR(coated.OpsrRoughness(1).x, 1.0, 1e-6);
            BxDF roughened = coated.OpsrRoughened(new Vector2f(0.4f, 0.4f), new Vector2f(1, 1));
            EXPECT_TRUE(!ReferenceEquals(roughened, coated));
            EXPECT_NEAR(coat.Distribution().AlphaX(), 0.05, 1e-6);
        }

        const string Surfaces = "AttributeBegin\n  Material MATERIAL\n  Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point3 P\" [-6 -6 0 6 -6 0 6 6 0 -6 6 0]\nAttributeEnd\n" +
                                "AttributeBegin\n  Material SPHERE\n  Translate 0 0 0.9\n  Shape \"sphere\" \"float radius\" 0.9\nAttributeEnd\n" +
                                "AttributeBegin\n  Translate -2.6 -1.2 3.2\n  AreaLightSource \"diffuse\" \"blackbody L\" 5500 \"float power\" 300\n  Shape \"sphere\" \"float radius\" 0.08\nAttributeEnd\n";

        const string Diffuse = "\"diffuse\" \"rgb reflectance\" [0.6 0.6 0.6]";
        const string Polished = "\"conductor\" \"spectrum eta\" \"metal-Ag-eta\" \"spectrum k\" \"metal-Ag-k\" \"float roughness\" 0.03 \"bool remaproughness\" false";

        static string Scene(string integrator, string options, string sphere)
        {
            return "LookAt 0.6 -6.2 3.4  0.4 0 0.6  0 0 1\nCamera \"perspective\" \"float fov\" 36\nSampler \"independent\"\n" +
                   "Integrator \"" + integrator + "\" \"string passorder\" \"scatter\" \"integer maxdepth\" 8 " + options + "\n" +
                   "Film \"rgb\" \"float iso\" 40 \"integer xresolution\" 48 \"integer yresolution\" 36 \"string filename\" \"out.exr\"\nWorldBegin\n" +
                   Surfaces.Replace("MATERIAL", Diffuse).Replace("SPHERE", sphere);
        }

        // Where every vertex is diffuse the roughness of the path is the roughness of the vertex: nothing is roughened and the image is the
        // unregularised one, from every integrator that has it, polarised or not
        [TEST("Opsr", "DiffuseSceneIsUnchanged")]
        public static void DiffuseSceneIsUnchanged()
        {
            foreach (string integrator in new string[] { "volpath", "integralvolpath" })
            {
                foreach (string polarised in new string[] { "", "\"bool polarised\" true" })
                {
                    OslRender plain = OslRenderTools.Render("opsr_plain_" + integrator + polarised.Length, Scene(integrator, polarised, Diffuse), 64, 5);
                    OslRender regularised = OslRenderTools.Render("opsr_diffuse_" + integrator + polarised.Length, Scene(integrator, polarised + " \"string opsr\" \"strong\"", Diffuse), 64, 5);
                    ASSERT_TRUE(plain != null && regularised != null);
                    Console.WriteLine("[Opsr] diffuse only, " + integrator + " " + polarised + ": mean abs difference " + OslRender.MeanAbsDiff(plain, regularised));
                    EXPECT_NEAR(OslRender.MeanAbsDiff(plain, regularised), 0.0, 1e-7);
                }
            }
        }

        // The bias of the regularisation is small and the estimate stays near the unregularised one, for the two strengths and both integrators;
        // the polarised and the unpolarised paths agree with each other
        [TEST("Opsr", "RegularisedMeanStaysNear")]
        public static void RegularisedMeanStaysNear()
        {
            OslRender reference = OslRenderTools.Render("opsr_ref", Scene("volpath", "", Polished), 1024, 9);
            ASSERT_TRUE(reference != null);
            double[] expected = reference.ChannelMeans();
            foreach (string integrator in new string[] { "volpath", "integralvolpath" })
            {
                foreach (string strength in new string[] { "low", "moderate" })
                {
                    foreach (string polarised in new string[] { "", "\"bool polarised\" true" })
                    {
                        OslRender render = OslRenderTools.Render("opsr_" + integrator + strength + polarised.Length,
                                                                 Scene(integrator, polarised + " \"string opsr\" \"" + strength + "\"", Polished), 1024, 11);
                        ASSERT_TRUE(render != null);
                        double[] means = render.ChannelMeans();
                        for (int c = 0; c < 3; ++c)
                        {
                            double ratio = means[c] / expected[c];
                            Console.WriteLine("[Opsr] " + integrator + " " + strength + " " + polarised + " channel " + c + ": ratio to the unregularised mean " + ratio.ToString("F4"));
                            EXPECT_NEAR(ratio, 1.0, strength == "low" ? 0.03 : 0.08);
                        }
                    }
                }
            }
        }

        // "opsrall" regularises every vertex with its own function for the path too: a different estimate of nearly the same image
        [TEST("Opsr", "RegulariseAllStaysNear")]
        public static void RegulariseAllStaysNear()
        {
            OslRender reference = OslRenderTools.Render("opsr_all_ref", Scene("integralvolpath", "", Polished), 1024, 9);
            OslRender all = OslRenderTools.Render("opsr_all", Scene("integralvolpath", "\"string opsr\" \"low\" \"bool opsrall\" true", Polished), 1024, 11);
            ASSERT_TRUE(reference != null && all != null);
            double[] a = reference.ChannelMeans(), b = all.ChannelMeans();
            for (int c = 0; c < 3; ++c)
            {
                Console.WriteLine("[Opsr] opsrall channel " + c + ": ratio " + (b[c] / a[c]).ToString("F4"));
                EXPECT_NEAR(b[c] / a[c], 1.0, 0.06);
            }
        }

        // The bandwidth that shrinks with the number of the sample (Section 4.2): the roughening goes to nothing
        [TEST("Opsr", "ConsistentBandwidthShrinks")]
        public static void ConsistentBandwidthShrinks()
        {
            OpsrSettings settings = Settings("moderate");
            settings.consistentLambda = 0.4f;
            Opsr.settings = settings;
            Vector2f own = new Vector2f(0.03f, 0.03f), accumulated = new Vector2f(0.4f, 0.4f);
            Opsr.sampleNumber = 1;
            EXPECT_NEAR(Opsr.Consistent(accumulated, own).x, 0.4, 1e-6);
            Opsr.sampleNumber = 1000;
            Float later = Opsr.Consistent(accumulated, own).x;
            Opsr.sampleNumber = 1000000;
            Float latest = Opsr.Consistent(accumulated, own).x;
            EXPECT_TRUE(later < 0.4f && later > latest && latest > 0.03f);
            EXPECT_NEAR(later, 0.03 + (0.4 - 0.03) * Math.Pow(1000, -0.4), 1e-5);
            Opsr.Disable();
            Opsr.sampleNumber = 0;
        }
    }
}
