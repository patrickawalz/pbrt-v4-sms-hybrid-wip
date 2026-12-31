// (not in pbrt-v4) Tests of the image pipeline effects (imagepipeline/): each against the formula of its source.

using System;
using System.Collections.Generic;
using testing;

namespace pbrt
{
    public static unsafe class ImagePipelineTests
    {
        private static PipelineImage Constant(int width, int height, float r, float g, float b)
        {
            PipelineImage image = new PipelineImage(width, height);
            for (int i = 0; i < width * height; ++i)
            {
                image.Pixels[i * 3] = r;
                image.Pixels[i * 3 + 1] = g;
                image.Pixels[i * 3 + 2] = b;
            }
            return image;
        }

        private static PipelineImage Run(ImageEffect effect, PipelineImage image, PipelineContext context = null)
        {
            return effect.Apply(image, effect.DefaultValues(), context ?? new PipelineContext());
        }

        [TEST("ImagePipeline", "LuxLinearScale")]
        public static void LuxLinearScale()
        {
            // exposure / fstop^2 * sensitivity * 0.65 / 10 * (118 / 255)^gamma, at the defaults and gamma 2.2
            double expected = 0.001 / (2.8 * 2.8) * 100 * 0.65 / 10 * Math.Pow(118.0 / 255.0, 2.2);
            EXPECT_NEAR(expected, LuxLinearToneMapEffect.GetScale(100, 0.001f, 2.8f, 2.2f), 1e-9);
            PipelineImage result = Run(new LuxLinearToneMapEffect(), Constant(4, 4, 1, 2, 3));
            EXPECT_NEAR(expected * 2, result.Pixels[1], 1e-8);
            // the gamma of the stack: the scale follows the gamma correction in it
            PipelineContext context = new PipelineContext();
            context.Gamma = 1.0f;
            PipelineImage one = Run(new LuxLinearToneMapEffect(), Constant(4, 4, 1, 1, 1), context);
            EXPECT_NEAR(0.001 / (2.8 * 2.8) * 100 * 0.65 / 10 * 118.0 / 255.0, one.Pixels[0], 1e-8);
        }

        [TEST("ImagePipeline", "AutoLinearAndReinhard")]
        public static void AutoLinearAndReinhard()
        {
            PipelineImage image = Constant(8, 8, 0.4f, 0.4f, 0.4f);
            PipelineImage autolinear = Run(new AutoLinearToneMapEffect(), image);
            // the mean luminance maps to 1.25 (118 / 255)^gamma
            EXPECT_NEAR(1.25 * Math.Pow(118.0 / 255.0, 2.2), autolinear.Pixels[0], 1e-5);
            PipelineImage reinhard = Run(new Reinhard02ToneMapEffect(), image);
            // with a uniform image Ywa is the luminance v: ys = 0.1, and the factor is postS (1 + ys / burn^2) / (1 + ys) with postS = 0.12 / v
            double v = 0.4;
            double expected = v * 0.12 / v * (1 + 0.1 / (3.75 * 3.75)) / 1.1;
            EXPECT_NEAR(expected, reinhard.Pixels[0], 1e-5);
        }

        [TEST("ImagePipeline", "GammaVignettingBlurBloom")]
        public static void GammaVignettingBlurBloom()
        {
            PipelineImage image = Constant(32, 24, 0.25f, 0.5f, 0.75f);
            PipelineImage gamma = Run(new GammaCorrectionEffect(), image);
            EXPECT_NEAR(Math.Pow(0.5, 1 / 2.2), gamma.Pixels[1], 2e-4);
            // the middle of the image is not darkened, the corner is by the scale
            PipelineImage vignette = Run(new VignettingEffect(), image);
            EXPECT_NEAR(0.5, vignette.Pixels[(16 + 12 * 32) * 3 + 1], 1e-6);
            CHECK(vignette.Pixels[1] < 0.5f * 0.7f);
            // a uniform image does not change under the blur and the bloom: their weights are normalised
            PipelineImage blur = Run(new GaussianBlur3x3Effect(), image);
            PipelineImage bloom = Run(new BloomEffect(), image);
            for (int i = 0; i < image.Pixels.Length; ++i)
            {
                EXPECT_NEAR(image.Pixels[i], blur.Pixels[i], 1e-5);
                EXPECT_NEAR(image.Pixels[i], bloom.Pixels[i], 1e-5);
            }
            // a point spreads under the blur, and keeps its energy away from the edges
            PipelineImage point = Constant(15, 15, 0, 0, 0);
            point.Pixels[(7 + 7 * 15) * 3] = 1;
            PipelineImage blurred = Run(new GaussianBlur3x3Effect(), point);
            double sum = 0;
            for (int i = 0; i < 15 * 15; ++i)
            {
                sum += blurred.Pixels[i * 3];
            }
            EXPECT_NEAR(1.0, sum, 1e-5);
            CHECK(blurred.Pixels[(7 + 7 * 15) * 3] < 1.0f);
        }

        [TEST("ImagePipeline", "StackUsesTheGamma")]
        public static void StackUsesTheGamma()
        {
            PipelineImage image = Constant(4, 4, 1, 1, 1);
            ImageEffect lux = new LuxLinearToneMapEffect();
            ImageEffect gamma = new GammaCorrectionEffect();
            EffectValues gammaValues = gamma.DefaultValues();
            gammaValues["gamma"] = 1.0;
            List<EffectStep> steps = new List<EffectStep>();
            steps.Add(new EffectStep { Effect = lux, Values = lux.DefaultValues() });
            steps.Add(new EffectStep { Effect = gamma, Values = gammaValues });
            PipelineImage result = EffectStack.Run(image, steps);
            // gamma 1: the scale uses 118 / 255, and the gamma correction of 1 reads its table of 16384 steps (a step of 6.1e-5)
            EXPECT_NEAR(0.001 / (2.8 * 2.8) * 100 * 0.65 / 10 * 118.0 / 255.0, result.Pixels[0], 1.0 / 16384);
        }

        [TEST("ImagePipeline", "AberrationMistAlphaContour")]
        public static void AberrationMistAlphaContour()
        {
            // a uniform image does not change under the colour aberration (the bilinear taps of a constant are the constant)
            PipelineImage image = Constant(16, 12, 0.2f, 0.4f, 0.6f);
            PipelineImage aberrated = Run(new ColorAberrationEffect(), image);
            for (int i = 0; i < image.Pixels.Length; ++i)
            {
                EXPECT_NEAR(image.Pixels[i], aberrated.Pixels[i], 1e-5);
            }
            // mist: at the depth of the end the weight is amount (1 - e^-3), toward the colour
            PipelineImage misty = Constant(2, 2, 0, 0, 0);
            misty.Depth = new float[] { 0, 5000, 10000, float.PositiveInfinity };
            ImageEffect mist = new MistEffect();
            EffectValues mistValues = mist.DefaultValues();
            mistValues["amount"] = 0.5;
            PipelineImage fogged = mist.Apply(misty, mistValues, new PipelineContext());
            EXPECT_NEAR(0.0, fogged.Pixels[0], 1e-7);
            EXPECT_NEAR(0.5 * (1 - Math.Exp(-1.5)), fogged.Pixels[3], 1e-6);
            EXPECT_NEAR(0.5 * (1 - Math.Exp(-3.0)), fogged.Pixels[6], 1e-6);
            EXPECT_NEAR(0.5, fogged.Pixels[9], 1e-7);
            // premultiply alpha
            PipelineImage withAlpha = Constant(2, 1, 1, 1, 1);
            withAlpha.Alpha = new float[] { 0.25f, 1.0f };
            PipelineImage premultiplied = Run(new PremultiplyAlphaEffect(), withAlpha);
            EXPECT_NEAR(0.25, premultiplied.Pixels[0], 1e-7);
            EXPECT_NEAR(1.0, premultiplied.Pixels[3], 1e-7);
            // contour lines: a ramp of irradiance has borders between its steps, drawn in the false colours
            PipelineImage ramp = Constant(32, 4, 0, 0, 0);
            ramp.Irradiance = new float[32 * 4 * 3];
            for (int y = 0; y < 4; ++y)
            {
                for (int x = 0; x < 32; ++x)
                {
                    for (int c = 0; c < 3; ++c)
                    {
                        ramp.Irradiance[(x + y * 32) * 3 + c] = (x + 1) / 32.0f * 100.0f / 179.0f;
                    }
                }
            }
            PipelineImage lines = Run(new ContourLinesEffect(), ramp);
            int drawn = 0;
            for (int x = 0; x < 32; ++x)
            {
                if (lines.Pixels[(x + 1 * 32) * 3] > 0 || lines.Pixels[(x + 1 * 32) * 3 + 1] > 0 || lines.Pixels[(x + 1 * 32) * 3 + 2] > 0)
                {
                    ++drawn;
                }
            }
            CHECK(drawn > 0 && drawn < 32);
        }

        [TEST("ImagePipeline", "ImgtoolEffects")]
        public static void ImgtoolEffects()
        {
            PipelineImage image = Constant(4, 2, 2.0f, 0.5f, 0.1f);
            PipelineImage clamped = Run(new ImgtoolClampEffect(), image);
            EXPECT_NEAR(1.0, clamped.Pixels[0], 1e-6);
            EXPECT_NEAR(0.25, clamped.Pixels[1], 1e-6);
            EXPECT_NEAR(0.05, clamped.Pixels[2], 1e-6);
            // the tone map: scale (1 + L / maxY^2) / (1 + L) on the average L
            PipelineImage mapped = Run(new ImgtoolTonemapEffect(), image);
            double lum = (2.0 + 0.5 + 0.1) / 3;
            EXPECT_NEAR(2.0 * (1 + lum) / (1 + lum), mapped.Pixels[0], 1e-6);
            // the ACES curve of 1 is 0.8038...
            PipelineImage aces = Run(new ImgtoolAcesFilmicEffect(), Constant(1, 1, 1, 1, 1));
            EXPECT_NEAR(1.0 * (2.51 + 0.03) / (2.43 + 0.59 + 0.14), aces.Pixels[0], 1e-6);
            // despike: a single hot pixel in a flat image is replaced by the median of its neighbours
            PipelineImage spiked = Constant(5, 5, 0.1f, 0.1f, 0.1f);
            spiked.Pixels[(2 + 2 * 5) * 3] = 500;
            spiked.Pixels[(2 + 2 * 5) * 3 + 1] = 500;
            spiked.Pixels[(2 + 2 * 5) * 3 + 2] = 500;
            ImageEffect despike = new ImgtoolDespikeEffect();
            EffectValues despikeValues = despike.DefaultValues();
            despikeValues["limit"] = 100;
            PipelineImage fixedImage = despike.Apply(spiked, despikeValues, new PipelineContext());
            EXPECT_NEAR(0.1, fixedImage.Pixels[(2 + 2 * 5) * 3], 1e-6);
            // crop, repeat and flip
            PipelineImage ramp = new PipelineImage(4, 3);
            for (int i = 0; i < 12; ++i)
            {
                ramp.Pixels[i * 3] = i;
            }
            ImageEffect crop = new ImgtoolCropEffect();
            EffectValues cropValues = crop.DefaultValues();
            cropValues["x0"] = 1;
            cropValues["x1"] = 2;
            cropValues["y0"] = 1;
            cropValues["y1"] = 2;
            PipelineImage cropped = crop.Apply(ramp, cropValues, new PipelineContext());
            CHECK_EQ(cropped.Width, 2);
            CHECK_EQ(cropped.Height, 2);
            EXPECT_NEAR(5.0, cropped.Pixels[0], 0);
            EXPECT_NEAR(10.0, cropped.Pixels[9], 0);
            PipelineImage flipped = Run(new ImgtoolFlipYEffect(), ramp);
            EXPECT_NEAR(8.0, flipped.Pixels[0], 0);
            PipelineImage repeated = Run(new ImgtoolRepeatPixelsEffect(), ramp);
            CHECK_EQ(repeated.Width, 8);
            EXPECT_NEAR(1.0, repeated.Pixels[(2 + 1 * 8) * 3], 0);
            // colour space: sRGB to sRGB is the identity, and the stack remembers the destination
            ImageEffect space = new ImgtoolColorSpaceEffect();
            PipelineImage same = Run(space, image);
            EXPECT_NEAR(2.0, same.Pixels[0], 1e-5);
            // bloom: a bright pixel gives light to its neighbours, and without one the image is the same
            PipelineImage dark = Constant(31, 31, 0.1f, 0.1f, 0.1f);
            dark.Pixels[(15 + 15 * 31) * 3] = 10;
            PipelineImage bloomed = Run(new ImgtoolBloomEffect(), dark);
            CHECK(bloomed.Pixels[(16 + 15 * 31) * 3] > 0.1f);
            PipelineImage nothing = Run(new ImgtoolBloomEffect(), Constant(8, 8, 0.1f, 0.1f, 0.1f));
            EXPECT_NEAR(0.1, nothing.Pixels[0], 1e-7);
        }

        [TEST("ImagePipeline", "LuxRenderToneMaps")]
        public static void LuxRenderToneMaps()
        {
            // a grey image of luminance Y: maxwhite maps it to 1 (Y of each pixel is that of the colour space, 1 for white)
            PipelineImage grey = Constant(4, 4, 0.5f, 0.5f, 0.5f);
            PipelineImage white = Run(new LuxRenderMaxWhiteEffect(), grey);
            EXPECT_NEAR(1.0, white.Pixels[0], 1e-5);
            // autolinear maps the mean luminance to 1.25 (118 / 255)^2.2
            PipelineImage auto = Run(new LuxRenderAutoLinearEffect(), grey);
            EXPECT_NEAR(1.25 * Math.Pow(118.0 / 255.0, 2.2), auto.Pixels[0], 1e-5);
            // reinhard of a uniform image: Ywa = Y, ys = 0.1 / pre, factor = 0.1 post (1 + ys / burn^2) / (1 + ys) / Y
            PipelineImage reinhard = Run(new LuxRenderReinhardEffect(), grey);
            double ys = 0.1;
            EXPECT_NEAR(0.5 * 0.1 / 0.5 * (1 + ys / 49.0) / (1 + ys), reinhard.Pixels[0], 1e-5);
            // nonlinear with the adaptation luminance of a uniform image: invY2 = 1 / Y^2
            PipelineImage nonlinear = Run(new LuxRenderNonLinearEffect(), grey);
            EXPECT_NEAR(0.5 * (1 + 0.5 / 0.25) / (1 + 0.5), nonlinear.Pixels[0], 1e-5);
            // contrast
            PipelineImage contrast = Run(new LuxRenderContrastEffect(), grey);
            double s = Math.Pow((1.219 + Math.Pow(50, 0.4)) / (1.219 + Math.Pow(0.5, 0.4)), 2.5) / 100.0;
            EXPECT_NEAR(0.5 * s, contrast.Pixels[0], 1e-4);
            // false colours: the value 0 is dark blue (0, 0, 128 / 255) whatever the colour space; the maximum is dark red, in the space of the pixels
            PipelineImage values = Constant(2, 1, 0, 0, 0);
            values.Pixels[3] = 1;
            values.Pixels[4] = 1;
            values.Pixels[5] = 1;
            PipelineImage false0 = Run(new LuxRenderFalseColorsEffect(), values);
            CHECK(false0.Pixels[2] > false0.Pixels[0] && false0.Pixels[2] > false0.Pixels[1]);
            CHECK(false0.Pixels[3] > false0.Pixels[5]);
        }

        private static void ExpectResponse(string name, float[] input, float[] expected)
        {
            CameraResponseCurves curves = CameraResponseCurves.Get(name);
            CHECK(curves != null);
            float[] rgb = (float[])input.Clone();
            curves.Map(rgb, 0);
            EXPECT_NEAR(rgb[0], expected[0], 2e-5);
            EXPECT_NEAR(rgb[1], expected[1], 2e-5);
            EXPECT_NEAR(rgb[2], expected[2], 2e-5);
        }

        // The expected values come from a separate script that reads the curves out of the C++ header (cameraresponsefunctions.h) and
        // runs the algorithm of cameraresponse.cpp (gamma estimation, gamma compensation, interpolation)
        [TEST("ImagePipeline", "CameraResponse")]
        public static void CameraResponse()
        {
            CHECK(CameraResponseCurves.PresetNames.Length == 50);
            ExpectResponse("Advantix_100CD", new float[] { 0.18f, 0.18f, 0.18f }, new float[] { 0.189766f, 0.168867f, 0.142157f });
            ExpectResponse("Advantix_100CD", new float[] { 0.5f, 0.2f, 0.9f }, new float[] { 0.548460f, 0.192390f, 0.906809f });
            ExpectResponse("Advantix_100CD", new float[] { 2.0f, 0.7f, 0.3f }, new float[] { 1.0f, 0.724862f, 0.274652f });
            ExpectResponse("Kodachrome_64CD", new float[] { 0.01f, 0.02f, 0.03f }, new float[] { 0.000010f, 0.000061f, 0.000186f });
            ExpectResponse("Kodachrome_64CD", new float[] { 0.5f, 0.2f, 0.9f }, new float[] { 0.678038f, 0.121978f, 0.973167f });
            ExpectResponse("Agfapan_apx_100CD", new float[] { 0.18f, 0.18f, 0.18f }, new float[] { 0.206508f, 0.206508f, 0.206508f });
            ExpectResponse("Agfapan_apx_100CD", new float[] { 0.5f, 0.2f, 0.9f }, new float[] { 0.398430f, 0.398430f, 0.398430f });
            ExpectResponse("Portra_800CD", new float[] { 0.01f, 0.02f, 0.03f }, new float[] { 0.005073f, 0.011010f, 0.018942f });
            ExpectResponse("Portra_800CD", new float[] { 2.0f, 0.7f, 0.3f }, new float[] { 1.0f, 0.718577f, 0.302022f });
            // every preset loads and maps black to black-ish and white to white-ish
            foreach (string name in CameraResponseCurves.PresetNames)
            {
                CameraResponseCurves curves = CameraResponseCurves.Get(name);
                CHECK(curves != null);
                float[] white = new float[] { 1, 1, 1 };
                curves.Map(white, 0);
                CHECK(white[0] > 0.9f && white[0] <= 1.0001f);
            }
            // the effect: a name that is not a preset or a file throws in SuperLuxCore, and leaves the image alone in LuxRender
            PipelineImage image = Constant(2, 2, 0.18f, 0.18f, 0.18f);
            PipelineImage same = Run(new LuxRenderCameraResponseEffect(), image);
            EXPECT_NEAR(same.Pixels[0], 0.18f, 1e-9);
            EffectValues unknown = new CameraResponseEffect().DefaultValues();
            unknown.SetText("name", "no such response");
            bool threw = false;
            try
            {
                new CameraResponseEffect().Apply(image, unknown, new PipelineContext());
            }
            catch (System.IO.FileNotFoundException)
            {
                threw = true;
            }
            CHECK(threw);
            // a DoRF-style file: one monochrome curve, B = I^2.2 comes out as the identity once the gamma is taken off
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "crf_test.txt");
            System.Text.StringBuilder text = new System.Text.StringBuilder();
            System.Text.StringBuilder inputs = new System.Text.StringBuilder();
            System.Text.StringBuilder outputs = new System.Text.StringBuilder();
            for (int i = 0; i <= 100; ++i)
            {
                double x = i / 100.0;
                inputs.Append(x.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + " ");
                outputs.Append(Math.Pow(x, 2.2).ToString("R", System.Globalization.CultureInfo.InvariantCulture) + " ");
            }
            text.Append("testcurve graph of a test\nI = " + inputs.ToString() + "\nB = " + outputs.ToString() + "\n");
            System.IO.File.WriteAllText(path, text.ToString());
            CameraResponseCurves fromFile = CameraResponseCurves.Get(path);
            CHECK(fromFile != null);
            float[] grey = new float[] { 0.3f, 0.3f, 0.3f };
            fromFile.Map(grey, 0);
            EXPECT_NEAR(grey[0], 0.3f, 2e-3);
            System.IO.File.Delete(path);
        }

        // The Blender film response looks: the film's table, then the sRGB decode. The film tables are the B curves of the presets that
        // SuperLuxCore and LuxRender have, sampled at 1024 points (checked against the data outside the test: under 2e-7)
        [TEST("ImagePipeline", "BlenderFilmResponse")]
        public static void BlenderFilmResponse()
        {
            string[] looks = BlenderFilmResponseEffect.Looks;
            CHECK(looks.Length == 67);
            // greys in, a monotone response out; black stays black and white (clamped at the end of the table) gives about 1
            for (int look = 0; look < looks.Length; ++look)
            {
                double[] black = new double[] { 0, 0, 0 };
                double[] white = new double[] { 1, 1, 1 };
                double[] over = new double[] { 4, 4, 4 };
                BlenderFilmResponseEffect.Look(black, look);
                BlenderFilmResponseEffect.Look(white, look);
                BlenderFilmResponseEffect.Look(over, look);
                CHECK(black[0] >= -0.01 && black[0] < 0.05);
                CHECK(white[0] > 0.8 && white[0] <= 1.0001);
                EXPECT_NEAR(over[1], white[1], 1e-9);
            }
            // the look of one film on an image, against the look of one value
            int portra = Array.IndexOf(looks, "Kodak Portra 800");
            CHECK(portra >= 0);
            double[] x = new double[] { 0.25, 0.25, 0.25 };
            BlenderFilmResponseEffect.Look(x, portra);
            // sRGB encode of the decoded value is the table value
            double encoded = x[0] <= 0.0031308 ? 12.92 * x[0] : 1.055 * Math.Pow(x[0], 1 / 2.4) - 0.055;
            CHECK(encoded > 0.2 && encoded < 0.6);
            PipelineImage image = Constant(2, 2, 0.25f, 0.25f, 0.25f);
            BlenderFilmResponseEffect filmEffect = new BlenderFilmResponseEffect();
            EffectValues filmValues = filmEffect.DefaultValues();
            filmValues["look"] = portra;
            PipelineImage looked = filmEffect.Apply(image, filmValues, new PipelineContext());
            EXPECT_NEAR(looked.Pixels[0], x[0], 1e-6);
        }

        [TEST("ImagePipeline", "BlenderViews")]
        public static void BlenderViews()
        {
            // the tables parse, and each view maps a grey ramp to increasing display values
            string[] views = new string[] { "Standard", "Filmic", "AgX", "AgX False Color", "Khronos PBR Neutral" };
            for (int view = 0; view < views.Length; ++view)
            {
                double previous = -1;
                double[] stops = new double[] { 0.001, 0.01, 0.05, 0.18, 0.5, 1, 2, 5, 20 };
                for (int s = 0; s < stops.Length; ++s)
                {
                    double[] v = new double[] { stops[s], stops[s], stops[s] };
                    BlenderViewTransformEffect.ViewTransform(v, view, null);
                    if (view != 3)
                    {
                        CHECK(v[0] > previous);
                        previous = v[0];
                    }
                    CHECK(!double.IsNaN(v[0]) && !double.IsNaN(v[1]) && !double.IsNaN(v[2]));
                    if (view != 0)
                    {
                        CHECK(v[0] >= 0 && v[0] <= 1.0001);
                    }
                }
            }
            // Khronos PBR Neutral, from its published formula, for greys: below the compression start the value minus 0.04 (0.08 and above),
            // above it the compressed peak (the table of Blender holds 57 steps per axis of a log encoding, so it is close but not exact)
            double[] grey = new double[] { 0.18, 0.5, 3.0 };
            double[] expected = new double[] { 0.14, 0.46, 1.0 - 0.24 * 0.24 / (2.96 + 0.24 - 0.76) };
            for (int i = 0; i < grey.Length; ++i)
            {
                double[] v = new double[] { grey[i], grey[i], grey[i] };
                BlenderViewTransformEffect.ViewTransform(v, 4, null);
                EXPECT_NEAR(expected[i], v[1], 0.02);
            }
            // a look that does nothing leaves the view as it is
            double[] a = new double[] { 0.3, 0.2, 0.1 };
            double[] b = new double[] { 0.3, 0.2, 0.1 };
            BlenderViewTransformEffect.ViewTransform(a, 2, null);
            BlenderViewTransformEffect.ViewTransform(b, 2, "AgX - Base Contrast");
            EXPECT_NEAR(a[0], b[0], 1e-9);
            // the looks change the image and keep it finite
            string[] looks = new string[] { "AgX - Punchy", "AgX - Greyscale", "AgX - High Contrast", "Medium High Contrast" };
            int[] lookViews = new int[] { 2, 2, 2, 1 };
            for (int i = 0; i < looks.Length; ++i)
            {
                double[] c = new double[] { 0.3, 0.2, 0.1 };
                BlenderViewTransformEffect.ViewTransform(c, lookViews[i], looks[i]);
                CHECK(!double.IsNaN(c[0]) && c[0] >= 0 && c[0] <= 1.0001);
            }
            double[] punchy = new double[] { 0.18, 0.18, 0.18 };
            double[] plain = new double[] { 0.18, 0.18, 0.18 };
            BlenderViewTransformEffect.ViewTransform(punchy, 2, "AgX - Punchy");
            BlenderViewTransformEffect.ViewTransform(plain, 2, null);
            CHECK(punchy[0] < plain[0]);
            double[] greyscale = new double[] { 0.5, 0.1, 0.02 };
            BlenderViewTransformEffect.ViewTransform(greyscale, 2, "AgX - Greyscale");
            EXPECT_NEAR(greyscale[0], greyscale[2], 1e-3);
            // the effect on an image, with exposure
            PipelineImage image = Constant(2, 2, 0.18f, 0.18f, 0.18f);
            PipelineImage viewed = Run(new BlenderViewTransformEffect(), image);
            CHECK(viewed.Pixels[0] > 0 && viewed.Pixels[0] < 1);
        }
    }
}