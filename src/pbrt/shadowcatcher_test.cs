// (not in pbrt-v4) shadowcatcher_test.cs: the shadow catcher and holdout flags of a material (shadowcatcher.cs): alpha 0 and no colour where the
// light is seen, the shadow where it is not, the same from the path tracers and the bidirectional ones, the infinite lights only, and the holdout.

using System;
using System.IO;
using System.Globalization;
using testing;

namespace pbrt
{
    using static pbrt;

    public static unsafe class ShadowCatcherTests
    {
        private const int Size = 40;

        // A floor seen from above with a sphere over it and the sun at a slant: its shadow is a disc of the floor, the rest of the floor is lit
        private static string Scene(string integrator, string floorMaterial, string sphereMaterial, string lights, string integratorSettings)
        {
            return "LookAt 0 0 9  0 0 0  0 1 0\n" +
                   "Camera \"perspective\" \"float fov\" 40\n" +
                   "Film \"rgb\" \"integer xresolution\" " + Size + " \"integer yresolution\" " + Size + " \"string filename\" \"out.exr\" \"string aovs\" [\"alpha\"]\n" +
                   "Sampler \"independent\" \"integer pixelsamples\" 16\n" +
                   "Integrator \"" + integrator + "\" \"integer maxdepth\" 5 " + integratorSettings + "\n" +
                   "WorldBegin\n" +
                   lights +
                   "AttributeBegin\n" + floorMaterial + "\n" +
                   "Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point3 P\" [-9 -9 0  9 -9 0  9 9 0  -9 9 0] \"normal N\" [0 0 1 0 0 1 0 0 1 0 0 1]\nAttributeEnd\n" +
                   "AttributeBegin\n" + sphereMaterial + "\nTranslate 0 0 1.8\nShape \"sphere\" \"float radius\" 0.7\nAttributeEnd\n";
        }

        private const string Sun = "LightSource \"distant\" \"point3 from\" [1 0 2] \"point3 to\" [0 0 0] \"rgb L\" [4 4 4]\n";
        private const string Sky = "LightSource \"infinite\" \"rgb L\" [0.5 0.5 0.5]\n";
        private const string Diffuse = "Material \"diffuse\" \"rgb reflectance\" [0.5 0.5 0.5]";
        private const string DiffuseCatcher = "Material \"diffuse\" \"rgb reflectance\" [0.5 0.5 0.5] \"bool shadowcatcher\" true";
        private const string Ball = "Material \"diffuse\" \"rgb reflectance\" [0.8 0.3 0.2]";

        private sealed class Render
        {
            public float[] rgb;
            public float[] alpha;
        }

        private static Render Run(string name, string text, int spp, int seed)
        {
            OslRender r = OslRenderTools.Render(name, text, spp, seed);
            if (r == null)
            {
                return null;
            }
            Render result = new Render();
            result.rgb = r.rgb;
            string exr = Path.Combine(OslTestShaders.Directory(), name + "_" + spp + "_" + seed + ".exr");
            Image image = Image.Read(exr).image;
            ImageChannelDesc desc = image.GetChannelDesc(new string[] { "A" });
            EXPECT_TRUE((bool)desc);
            result.alpha = new float[Size * Size];
            for (int y = 0; y < Size; ++y)
            {
                for (int x = 0; x < Size; ++x)
                {
                    result.alpha[y * Size + x] = image.GetChannels(new Point2i(x, y), desc)[0];
                }
            }
            return result;
        }

        private static double CornerAlpha(Render r)
        {
            // The corners of the image are floor that is far from the sphere and its shadow
            double sum = 0;
            for (int y = 0; y < 6; ++y)
            {
                for (int x = 0; x < 6; ++x)
                {
                    sum += r.alpha[y * Size + x] + r.alpha[(Size - 1 - y) * Size + x] + r.alpha[y * Size + Size - 1 - x] + r.alpha[(Size - 1 - y) * Size + Size - 1 - x];
                }
            }
            return sum / (4 * 36);
        }

        private static double CornerColour(Render r)
        {
            double sum = 0;
            for (int y = 0; y < 6; ++y)
            {
                for (int x = 0; x < 6; ++x)
                {
                    foreach (int p in new int[] { y * Size + x, (Size - 1 - y) * Size + x, y * Size + Size - 1 - x, (Size - 1 - y) * Size + Size - 1 - x })
                    {
                        sum += r.rgb[3 * p] + r.rgb[3 * p + 1] + r.rgb[3 * p + 2];
                    }
                }
            }
            return sum / (4 * 36 * 3);
        }

        private static int ShadowedPixels(Render r)
        {
            int count = 0;
            for (int i = 0; i < r.alpha.Length; ++i)
            {
                if (r.alpha[i] > 0.5f)
                {
                    ++count;
                }
            }
            return count;
        }

        // Without a catcher the picture is opaque
        [TEST("ShadowCatcher", "AnOrdinaryFloorIsOpaque")]
        public static void AnOrdinaryFloorIsOpaque()
        {
            Render r = Run("catcher_control", Scene("volpath", Diffuse, Ball, Sun + Sky, ""), 16, 3);
            if (r == null)
            {
                return;
            }
            for (int i = 0; i < r.alpha.Length; ++i)
            {
                EXPECT_NEAR(r.alpha[i], 1f, 1e-3f);
            }
        }

        // Where the sun is seen the catcher is transparent and has no colour, where the sphere hides it the floor is opaque
        [TEST("ShadowCatcher", "TransparentWhereTheLightIsSeen")]
        public static void TransparentWhereTheLightIsSeen()
        {
            string[] integrators = { "volpath", "integralvolpath", "bdpt", "integralbdpt" };
            foreach (string integrator in integrators)
            {
                Render r = Run("catcher_sun_" + integrator, Scene(integrator, DiffuseCatcher, Ball, Sun, ""), 16, 3);
                if (r == null)
                {
                    continue;
                }
                EXPECT_NEAR(CornerAlpha(r), 0.0, 0.01);
                EXPECT_NEAR(CornerColour(r), 0.0, 0.01);
                // (the shadow of the sphere, and the sphere itself)
                EXPECT_GT(ShadowedPixels(r), 60);
                EXPECT_LT(ShadowedPixels(r), Size * Size / 3);
            }
        }

        // The same picture from the four integrators, polarised or not
        [TEST("ShadowCatcher", "TheIntegratorsAgree")]
        public static void TheIntegratorsAgree()
        {
            string[] integrators = { "volpath", "integralvolpath", "bdpt", "integralbdpt" };
            string[] settings = { "", "\"bool polarised\" true" };
            Render reference = null;
            foreach (string setting in settings)
            {
                foreach (string integrator in integrators)
                {
                    string label = "catcher_agree_" + integrator + (setting.Length > 0 ? "_pol" : "");
                    string pick = "";
                    Render r = Run(label, Scene(integrator, DiffuseCatcher, Ball, Sun + Sky, pick + setting), 64, 5);
                    if (r == null)
                    {
                        continue;
                    }
                    if (reference == null)
                    {
                        reference = r;
                        continue;
                    }
                    // (every pixel, the sphere included)
                    double alphaDiff = 0;
                    double colourDiff = 0;
                    double alphaMean = 0;
                    int n = 0;
                    for (int y = 0; y < Size; ++y)
                    {
                        for (int x = 0; x < Size; ++x)
                        {
                            float dx = (x - Size / 2 + 0.5f) / Size;
                            float dy = (y - Size / 2 + 0.5f) / Size;
                            int p = y * Size + x;
                            alphaDiff += r.alpha[p] - reference.alpha[p];
                            alphaMean += reference.alpha[p];
                            colourDiff += (r.rgb[3 * p] + r.rgb[3 * p + 1] + r.rgb[3 * p + 2]) / 3 - (reference.rgb[3 * p] + reference.rgb[3 * p + 1] + reference.rgb[3 * p + 2]) / 3;
                            ++n;
                        }
                    }
                    EXPECT_NEAR(alphaDiff / n, 0.0, 0.01 + 0.05 * alphaMean / n);
                    EXPECT_NEAR(colourDiff / n, 0.0, 0.01 + 0.05 * alphaMean / n);
                }
            }
        }

        // A catcher that catches only the shadows of the infinite lights lets the sun through
        [TEST("ShadowCatcher", "OnlyTheInfiniteLights")]
        public static void OnlyTheInfiniteLights()
        {
            string only = "Material \"diffuse\" \"rgb reflectance\" [0.5 0.5 0.5] \"bool shadowcatcher\" true \"bool shadowcatcheronlyinfinitelights\" true";
            foreach (string integrator in new string[] { "volpath", "bdpt" })
            {
                // (the sun is not an infinite light: the shadow of the sphere is not caught, and the infinite sky makes the shadow only where it is blocked)
                Render sunOnly = Run("catcher_only_sun_" + integrator, Scene(integrator, only, Ball, Sun, ""), 16, 3);
                Render everything = Run("catcher_all_sun_" + integrator, Scene(integrator, DiffuseCatcher, Ball, Sun, ""), 16, 3);
                if (sunOnly == null || everything == null)
                {
                    continue;
                }
                EXPECT_LT(ShadowedPixels(sunOnly) + 15, ShadowedPixels(everything));
            }
        }

        // A holdout surface is transparent whatever the light does
        [TEST("ShadowCatcher", "HoldoutIsTransparent")]
        public static void HoldoutIsTransparent()
        {
            string holdoutBall = "Material \"diffuse\" \"rgb reflectance\" [0.8 0.3 0.2] \"bool holdout\" true";
            foreach (string integrator in new string[] { "volpath", "integralvolpath", "bdpt", "integralbdpt" })
            {
                Render r = Run("catcher_holdout_" + integrator, Scene(integrator, Diffuse, holdoutBall, Sun + Sky, ""), 16, 3);
                if (r == null)
                {
                    continue;
                }
                int centre = (Size / 2) * Size + Size / 2;
                EXPECT_NEAR(r.alpha[centre], 0f, 0.01f);
                EXPECT_NEAR(r.rgb[3 * centre], 0f, 0.01f);
                // (the floor is still opaque)
                EXPECT_NEAR(CornerAlpha(r), 1.0, 0.01);
            }
        }

        // The image of the film that the viewer takes (with the layers of the light groups) has the standard channel A with the alpha layer
        [TEST("ShadowCatcher", "TheImageOfTheViewerHasAlpha")]
        public static void TheImageOfTheViewerHasAlpha()
        {
            Point2i resolution = new Point2i(4, 4);
            FilmBaseParameters p = new FilmBaseParameters(resolution, new Bounds2i(new Point2i(0, 0), resolution), new BoxFilter(), 35,
                                                          PixelSensor.CreateDefault(), "catcher_alpha_test.exr");
            RGBFilm film = new RGBFilm(p, RGBColorSpace.sRGB, Infinity, false);
            ParsedParameter aovs = new ParsedParameter(null);
            aovs.type = "string";
            aovs.name = "aovs";
            aovs.strings.push_back("alpha");
            System.Collections.Generic.List<ParsedParameter> list = new System.Collections.Generic.List<ParsedParameter>();
            list.Add(aovs);
            film.aovBuffer = AovBuffer.Create(new ParameterDictionary(list, RGBColorSpace.sRGB), "catcher_alpha_test.exr", film.PixelBounds(), null);
            Image layered = film.GetImage(new ImageMetadata(), 1f, LightLayers.Scene);
            EXPECT_TRUE((bool)layered.GetChannelDesc(new string[] { "A" }));
            EXPECT_TRUE((bool)layered.GetChannelDesc(new string[] { "alpha.A" }));
            Image single = film.GetImage(new ImageMetadata(), 1f);
            EXPECT_TRUE((bool)single.GetChannelDesc(new string[] { "A" }));
        }

        // A render that is watched (the render session of the viewer) of a scene with a catcher gets past its first passes
        [TEST("ShadowCatcher", "AProgressiveSessionRenders")]
        public static void AProgressiveSessionRenders()
        {
            foreach (string integrator in new string[] { "integralvolpath", "volpath", "bdpt", "integralbdpt" })
            {
                string filename = Path.Combine(Path.GetTempPath(), "magi_catcher_session_" + integrator + ".exr");
                File.Delete(filename);
                LightLayers.Scene.Reset();
                BasicScene basicScene = new BasicScene();
                BasicSceneBuilder builder = new BasicSceneBuilder(basicScene);
                string text = Scene(integrator, DiffuseCatcher, Ball, Sun + Sky, "\"string passorder\" \"scatter\"").Replace("\"out.exr\"", "\"" + filename.Replace("\\", "/") + "\"");
                ParseString(builder, text);
                RenderSession session = new RenderSession();
                session.HaltSpp = 100000;
                session.DevelopInterval = 0.05;
                RenderSession.Next = session;
                System.Threading.Thread render = new System.Threading.Thread(() => RenderCPU(basicScene));
                render.Start();
                DateTime start = DateTime.UtcNow;
                while (session.Passes < 3 && (DateTime.UtcNow - start).TotalSeconds < 60)
                {
                    System.Threading.Thread.Sleep(50);
                }
                EXPECT_TRUE(session.Passes >= 3);
                session.Stop();
                render.Join(30000);
            }
        }
    }
}
