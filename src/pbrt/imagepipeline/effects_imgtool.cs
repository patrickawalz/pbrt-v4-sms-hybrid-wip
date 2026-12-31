// (not in pbrt-v4) imagepipeline/effects_imgtool.cs
//
// The image operations of imgtool (src/pbrt/cmd/imgtool.cs, the convert and bloom commands) as effects of the image pipeline, with the
// same arithmetic: clamp, colour space, black and white, despike, scale, gamma, the Reinhard tone map, preserve colours, the ACES filmic
// curve, crop, repeat pixels, flip and bloom. The imgtool programs keep their own code, as it works on files and their metadata.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace pbrt
{
    public abstract class ImgtoolEffect : ImageEffect
    {
        public override string Source { get { return "imgtool"; } }
        public override EffectSpace Space { get { return EffectSpace.LinearRGB; } }

        // The change of every pixel of the image (all pixels, as imgtool does)
        protected static PipelineImage PerPixel(PipelineImage image, Action<float[], int> change)
        {
            PipelineImage result = image.Clone();
            int pixelCount = image.Width * image.Height;
            Parallel.For(0, pixelCount, delegate (int i)
            {
                change(result.Pixels, i * 3);
            });
            return result;
        }
    }

    // --clamp <value>: components are rescaled so that the largest does not exceed the value
    public sealed class ImgtoolClampEffect : ImgtoolEffect
    {
        public override string Name { get { return "clamp"; } }
        public override EffectParameter[] Parameters
        {
            get { return new EffectParameter[] { new EffectParameter("value", EffectParameterKind.Float, 1, 1e-6, 1e9) }; }
        }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            float clamp = values.Float("value");
            return PerPixel(image, delegate (float[] p, int o)
            {
                float maxValue = Math.Max(p[o], Math.Max(p[o + 1], p[o + 2]));
                if (maxValue > clamp)
                {
                    float scale = clamp / maxValue;
                    p[o] *= scale;
                    p[o + 1] *= scale;
                    p[o + 2] *= scale;
                }
            });
        }
    }

    // --colorspace <name>: the pixels in the colour space of the image to the one named (ACES2065-1, Rec2020, DCI-P3, sRGB)
    public sealed class ImgtoolColorSpaceEffect : ImgtoolEffect
    {
        public static readonly string[] Names = new string[] { "sRGB", "Rec2020", "DCI-P3", "ACES2065-1" };

        public override string Name { get { return "colorspace"; } }
        public override EffectParameter[] Parameters
        {
            get { return new EffectParameter[] { new EffectParameter("destination", EffectParameterKind.Choice, 0, 0, Names.Length - 1, Names) }; }
        }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            RGBColorSpace destination = RGBColorSpace.GetNamed(Names[values.Integer("destination")]);
            SquareMatrix3 m = pbrt.ConvertRGBColorSpace(context.ColorSpace, destination);
            context.ColorSpace = destination;
            return PerPixel(image, delegate (float[] p, int o)
            {
                RGB rgb = m * new RGB(p[o], p[o + 1], p[o + 2]);
                p[o] = rgb.r;
                p[o + 1] = rgb.g;
                p[o + 2] = rgb.b;
            });
        }
    }

    // --bw: the average of the channels in each
    public sealed class ImgtoolBlackAndWhiteEffect : ImgtoolEffect
    {
        public override string Name { get { return "bw"; } }
        public override EffectParameter[] Parameters { get { return new EffectParameter[0]; } }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            return PerPixel(image, delegate (float[] p, int o)
            {
                float sum = (p[o] + p[o + 1] + p[o + 2]) / 3;
                p[o] = sum;
                p[o + 1] = sum;
                p[o + 2] = sum;
            });
        }
    }

    // --despike <v>: a pixel whose average channel is not below v is replaced by the median (by average) of the pixels around it
    public sealed class ImgtoolDespikeEffect : ImgtoolEffect
    {
        public override string Name { get { return "despike"; } }
        public override EffectParameter[] Parameters
        {
            get { return new EffectParameter[] { new EffectParameter("limit", EffectParameterKind.Float, 100, 0, 1e9) }; }
        }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            float limit = values.Float("limit");
            int width = image.Width;
            int height = image.Height;
            PipelineImage result = image.Clone();
            List<float[]> neighbors = new List<float[]>(9);
            for (int y = 0; y < height; ++y)
            {
                for (int x = 0; x < width; ++x)
                {
                    int o = (x + y * width) * 3;
                    if ((image.Pixels[o] + image.Pixels[o + 1] + image.Pixels[o + 2]) / 3 < limit)
                    {
                        continue;
                    }
                    neighbors.Clear();
                    for (int dy = -1; dy <= 1; ++dy)
                    {
                        if (y + dy < 0 || y + dy >= height)
                        {
                            continue;
                        }
                        for (int dx = -1; dx <= 1; ++dx)
                        {
                            // (imgtool tests x + dx > width, one column too far: that read is of the next row)
                            if (x + dx < 0 || x + dx >= width)
                            {
                                continue;
                            }
                            int n = (x + dx + (y + dy) * width) * 3;
                            neighbors.Add(new float[] { image.Pixels[n], image.Pixels[n + 1], image.Pixels[n + 2] });
                        }
                    }
                    List<float[]> sorted = neighbors.OrderBy((float[] a) => (a[0] + a[1] + a[2]) / 3).ToList();
                    float[] median = sorted[sorted.Count / 2];
                    result.Pixels[o] = median[0];
                    result.Pixels[o + 1] = median[1];
                    result.Pixels[o + 2] = median[2];
                }
            }
            return result;
        }
    }

    public sealed class ImgtoolScaleEffect : ImgtoolEffect
    {
        public override string Name { get { return "scale"; } }
        public override EffectParameter[] Parameters
        {
            get { return new EffectParameter[] { new EffectParameter("scale", EffectParameterKind.Float, 1, -1e6, 1e6) }; }
        }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            float scale = values.Float("scale");
            return PerPixel(image, delegate (float[] p, int o)
            {
                p[o] *= scale;
                p[o + 1] *= scale;
                p[o + 2] *= scale;
            });
        }
    }

    // --gamma <v>: max(0, value) ^ v
    public sealed class ImgtoolGammaEffect : ImgtoolEffect
    {
        public override string Name { get { return "gamma"; } }
        public override EffectParameter[] Parameters
        {
            get { return new EffectParameter[] { new EffectParameter("exponent", EffectParameterKind.Float, 1, 0.01, 100) }; }
        }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            float exponent = values.Float("exponent");
            return PerPixel(image, delegate (float[] p, int o)
            {
                for (int c = 0; c < 3; ++c)
                {
                    p[o + c] = (float)Math.Pow(Math.Max(0.0f, p[o + c]), exponent);
                }
            });
        }
    }

    // --tonemap and --maxluminance: Reinhard et al.'s photographic operator, on the average of the channels
    public sealed class ImgtoolTonemapEffect : ImgtoolEffect
    {
        public override string Name { get { return "tonemap"; } }
        public override EffectParameter[] Parameters
        {
            get { return new EffectParameter[] { new EffectParameter("maxluminance", EffectParameterKind.Float, 1, 1e-6, 1e9) }; }
        }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            float maxY = values.Float("maxluminance");
            return PerPixel(image, delegate (float[] p, int o)
            {
                float lum = (p[o] + p[o + 1] + p[o + 2]) / 3;
                float scale = (1 + lum / (maxY * maxY)) / (1 + lum);
                p[o] *= scale;
                p[o + 1] *= scale;
                p[o + 2] *= scale;
            });
        }
    }

    // --preservecolors: colours out of the gamut are divided by their largest component
    public sealed class ImgtoolPreserveColorsEffect : ImgtoolEffect
    {
        public override string Name { get { return "preservecolors"; } }
        public override EffectParameter[] Parameters { get { return new EffectParameter[0]; } }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            return PerPixel(image, delegate (float[] p, int o)
            {
                float m = Math.Max(p[o], Math.Max(p[o + 1], p[o + 2]));
                if (m > 1)
                {
                    p[o] /= m;
                    p[o + 1] /= m;
                    p[o + 2] /= m;
                }
            });
        }
    }

    // --acesfilmic: Krzysztof Narkowicz's fit of the ACES filmic curve
    public sealed class ImgtoolAcesFilmicEffect : ImgtoolEffect
    {
        public override string Name { get { return "acesfilmic"; } }
        public override EffectParameter[] Parameters { get { return new EffectParameter[0]; } }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            return PerPixel(image, delegate (float[] p, int o)
            {
                for (int c = 0; c < 3; ++c)
                {
                    float x = p[o + c];
                    if (x <= 0)
                    {
                        p[o + c] = 0;
                        continue;
                    }
                    const float a = 2.51f;
                    const float b = 0.03f;
                    const float cc = 2.43f;
                    const float d = 0.59f;
                    const float e = 0.14f;
                    p[o + c] = Math.Min(Math.Max((x * (a * x + b)) / (x * (cc * x + d) + e), 0.0f), 1.0f);
                }
            });
        }
    }

    // --crop x0,x1,y0,y1 (the pixels from x0 to x1 and y0 to y1, both ends included, as imgtool takes them)
    public sealed class ImgtoolCropEffect : ImgtoolEffect
    {
        public override string Name { get { return "crop"; } }
        public override EffectParameter[] Parameters
        {
            get
            {
                return new EffectParameter[]
                {
                    new EffectParameter("x0", EffectParameterKind.Integer, 0, 0, 1e6),
                    new EffectParameter("x1", EffectParameterKind.Integer, 0, 0, 1e6),
                    new EffectParameter("y0", EffectParameterKind.Integer, 0, 0, 1e6),
                    new EffectParameter("y1", EffectParameterKind.Integer, 0, 0, 1e6)
                };
            }
        }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            int x0 = Math.Min(Math.Max(values.Integer("x0"), 0), image.Width - 1);
            int x1 = Math.Min(Math.Max(values.Integer("x1"), x0), image.Width - 1);
            int y0 = Math.Min(Math.Max(values.Integer("y0"), 0), image.Height - 1);
            int y1 = Math.Min(Math.Max(values.Integer("y1"), y0), image.Height - 1);
            PipelineImage result = new PipelineImage(x1 - x0 + 1, y1 - y0 + 1);
            for (int y = y0; y <= y1; ++y)
            {
                Array.Copy(image.Pixels, (x0 + y * image.Width) * 3, result.Pixels, (y - y0) * result.Width * 3, result.Width * 3);
            }
            return result;
        }
    }

    // --repeatpix <n>
    public sealed class ImgtoolRepeatPixelsEffect : ImgtoolEffect
    {
        public override string Name { get { return "repeatpix"; } }
        public override EffectParameter[] Parameters
        {
            get { return new EffectParameter[] { new EffectParameter("count", EffectParameterKind.Integer, 2, 1, 16) }; }
        }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            int repeat = values.Integer("count");
            PipelineImage result = new PipelineImage(image.Width * repeat, image.Height * repeat);
            for (int y = 0; y < result.Height; ++y)
            {
                for (int x = 0; x < result.Width; ++x)
                {
                    Array.Copy(image.Pixels, (x / repeat + y / repeat * image.Width) * 3, result.Pixels, (x + y * result.Width) * 3, 3);
                }
            }
            return result;
        }
    }

    // --flipy
    public sealed class ImgtoolFlipYEffect : ImgtoolEffect
    {
        public override string Name { get { return "flipy"; } }
        public override EffectParameter[] Parameters { get { return new EffectParameter[0]; } }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            PipelineImage result = image.Clone();
            int row = image.Width * 3;
            for (int y = 0; y < image.Height; ++y)
            {
                Array.Copy(image.Pixels, y * row, result.Pixels, (image.Height - 1 - y) * row, row);
            }
            return result;
        }
    }

    // The bloom command: the pixels above `level` (in any channel) are blurred `iterations` times by a Gaussian of half width width / 2 and
    // sigma half width / 2, and the sum of the blurred images, scaled by scale / iterations, is added to the image
    public sealed class ImgtoolBloomEffect : ImgtoolEffect
    {
        public override string Name { get { return "bloom"; } }
        public override EffectParameter[] Parameters
        {
            get
            {
                return new EffectParameter[]
                {
                    new EffectParameter("level", EffectParameterKind.Float, 1, 0, 1e9),
                    new EffectParameter("width", EffectParameterKind.Integer, 15, 1, 999),
                    new EffectParameter("scale", EffectParameterKind.Float, 0.3, 0, 1e3),
                    new EffectParameter("iterations", EffectParameterKind.Integer, 5, 1, 64)
                };
            }
        }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            float level = values.Float("level");
            int width = values.Integer("width");
            float scale = values.Float("scale");
            int iterations = values.Integer("iterations");
            string[] names = new string[] { "R", "G", "B" };
            Image thresholded = new Image(PixelFormat.Float, new Point2i(image.Width, image.Height), names);
            int survivors = 0;
            for (int y = 0; y < image.Height; ++y)
            {
                for (int x = 0; x < image.Width; ++x)
                {
                    int o = (x + y * image.Width) * 3;
                    bool over = image.Pixels[o] > level || image.Pixels[o + 1] > level || image.Pixels[o + 2] > level;
                    if (over)
                    {
                        ++survivors;
                    }
                    for (int c = 0; c < 3; ++c)
                    {
                        thresholded.SetChannel(new Point2i(x, y), c, over ? image.Pixels[o + c] : 0);
                    }
                }
            }
            // imgtool stops with a warning when no pixel is above the threshold: here the image is unchanged
            if (survivors == 0)
            {
                return image.Clone();
            }
            if (width % 2 == 0)
            {
                ++width;
            }
            int radius = width / 2;
            Float sigma = (Float)(radius / 2.0);
            List<Image> blurred = new List<Image>();
            blurred.Add(thresholded);
            for (int iteration = 0; iteration < iterations; ++iteration)
            {
                blurred.Add(blurred[blurred.Count - 1].GaussianFilter(thresholded.AllChannelsDesc(), radius, sigma));
            }
            PipelineImage result = image.Clone();
            for (int y = 0; y < image.Height; ++y)
            {
                for (int x = 0; x < image.Width; ++x)
                {
                    for (int c = 0; c < 3; ++c)
                    {
                        float blurredSum = 0;
                        for (int j = 1; j < blurred.Count; ++j)
                        {
                            blurredSum += blurred[j].GetChannel(new Point2i(x, y), c);
                        }
                        result.Pixels[(x + y * image.Width) * 3 + c] += (scale / iterations) * blurredSum;
                    }
                }
            }
            return result;
        }
    }
}
