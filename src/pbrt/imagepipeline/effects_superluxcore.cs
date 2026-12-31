// (not in pbrt-v4) imagepipeline/effects_superluxcore.cs
//
// Image pipeline plugins of SuperLuxCore (src/slg/film/imagepipeline/plugins), ported from their CPU versions: the tone maps (linear,
// autolinear, luxlinear, reinhard02), gamma correction, vignetting, bloom and the 3x3 Gaussian blur.

using System;
using System.Threading.Tasks;

namespace pbrt
{
    public sealed class LinearToneMapEffect : ImageEffect
    {
        public override string Source { get { return "SuperLuxCore"; } }
        public override string Name { get { return "TONEMAP_LINEAR"; } }
        public override EffectSpace Space { get { return EffectSpace.LinearRGB; } }
        public override EffectParameter[] Parameters
        {
            get { return new EffectParameter[] { new EffectParameter("scale", EffectParameterKind.Float, 1, 0, 1e6) }; }
        }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            return EffectHelpers.ScaleWhereSampled(image, values.Float("scale"));
        }
    }

    public sealed class AutoLinearToneMapEffect : ImageEffect
    {
        public override string Source { get { return "SuperLuxCore"; } }
        public override string Name { get { return "TONEMAP_AUTOLINEAR"; } }
        public override EffectSpace Space { get { return EffectSpace.LinearRGB; } }
        public override EffectParameter[] Parameters
        {
            get { return new EffectParameter[0]; }
        }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            int pixelCount = image.Width * image.Height;
            float luminanceSum = 0;
            for (int i = 0; i < pixelCount; ++i)
            {
                if (image.Has(i))
                {
                    float y = image.Luminance(i);
                    if (y <= 0 || float.IsInfinity(y))
                    {
                        continue;
                    }
                    luminanceSum += y;
                }
            }
            luminanceSum /= pixelCount;
            if (luminanceSum <= 0)
            {
                return image.Clone();
            }
            // Exposure, f-stop and sensitivity cancel out: the constants collected
            float scale = 1.25f / luminanceSum * (float)Math.Pow(118.0 / 255.0, context.Gamma);
            return EffectHelpers.ScaleWhereSampled(image, scale);
        }
    }

    public sealed class LuxLinearToneMapEffect : ImageEffect
    {
        public override string Source { get { return "SuperLuxCore"; } }
        public override string Name { get { return "TONEMAP_LUXLINEAR"; } }
        public override EffectSpace Space { get { return EffectSpace.LinearRGB; } }
        public override EffectParameter[] Parameters
        {
            get
            {
                return new EffectParameter[]
                {
                    new EffectParameter("sensitivity", EffectParameterKind.Float, 100, 1, 1e6),
                    new EffectParameter("exposure", EffectParameterKind.Float, 1.0 / 1000.0, 1e-6, 1e4),
                    new EffectParameter("fstop", EffectParameterKind.Float, 2.8, 0.1, 128)
                };
            }
        }

        // exposure / (fstop * fstop) * sensitivity * .65 / 10 * (118 / 255)^gamma
        public static float GetScale(float sensitivity, float exposure, float fstop, float gamma)
        {
            return exposure / (fstop * fstop) * sensitivity * 0.65f / 10.0f * (float)Math.Pow(118.0 / 255.0, gamma);
        }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            float scale = GetScale(values.Float("sensitivity"), values.Float("exposure"), values.Float("fstop"), context.Gamma);
            return EffectHelpers.ScaleWhereSampled(image, scale);
        }
    }

    public sealed class Reinhard02ToneMapEffect : ImageEffect
    {
        public override string Source { get { return "SuperLuxCore"; } }
        public override string Name { get { return "TONEMAP_REINHARD02"; } }
        public override EffectSpace Space { get { return EffectSpace.LinearRGB; } }
        public override EffectParameter[] Parameters
        {
            get
            {
                return new EffectParameter[]
                {
                    new EffectParameter("prescale", EffectParameterKind.Float, 1, 1e-4, 1e4),
                    new EffectParameter("postscale", EffectParameterKind.Float, 1.2, 1e-4, 1e4),
                    new EffectParameter("burn", EffectParameterKind.Float, 3.75, 0, 1e4)
                };
            }
        }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            float preScale = values.Float("prescale");
            float postScale = values.Float("postscale");
            float burn = values.Float("burn");
            const float alpha = 0.1f;
            int pixelCount = image.Width * image.Height;
            float logSum = 0;
            for (int i = 0; i < pixelCount; ++i)
            {
                if (image.Has(i) && !EffectHelpers.IsInfinite(image, i))
                {
                    logSum += (float)Math.Log(Math.Max(image.Luminance(i), 1e-6f));
                }
            }
            float Ywa = 0;
            if (pixelCount > 0)
            {
                Ywa = (float)Math.Exp(logSum / pixelCount);
            }
            // Avoid division by zero
            if (Ywa == 0)
            {
                Ywa = 1;
            }
            float invB2 = burn > 0 ? 1.0f / (burn * burn) : 1e5f;
            float scale = alpha / Ywa;
            float preS = scale / preScale;
            float postS = scale * postScale;
            PipelineImage result = image.Clone();
            Parallel.For(0, pixelCount, delegate (int i)
            {
                if (image.Has(i))
                {
                    float ys = image.Luminance(i) * preS;
                    float factor = postS * (1.0f + ys * invB2) / (1.0f + ys);
                    result.Pixels[i * 3] *= factor;
                    result.Pixels[i * 3 + 1] *= factor;
                    result.Pixels[i * 3 + 2] *= factor;
                }
            });
            return result;
        }
    }

    public sealed class GammaCorrectionEffect : ImageEffect
    {
        public override string Source { get { return "SuperLuxCore"; } }
        public override string Name { get { return "GAMMA_CORRECTION"; } }
        public override EffectSpace Space { get { return EffectSpace.DisplayRGB; } }
        public override EffectParameter[] Parameters
        {
            get
            {
                return new EffectParameter[]
                {
                    new EffectParameter("gamma", EffectParameterKind.Float, 2.2, 0.1, 10),
                    new EffectParameter("tablesize", EffectParameterKind.Integer, 16384, 16, 1048576)
                };
            }
        }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            float gamma = values.Float("gamma");
            int tableSize = values.Integer("tablesize");
            // The table of the plugin: x ^ (1 / gamma) at the start of each of the tableSize steps of [0, 1], looked up by the floor of the value
            float[] table = new float[tableSize];
            float x = 0;
            float dx = 1.0f / tableSize;
            for (int i = 0; i < tableSize; ++i, x += dx)
            {
                table[i] = (float)Math.Pow(Math.Min(Math.Max(x, 0), 1), 1.0f / gamma);
            }
            PipelineImage result = image.Clone();
            int pixelCount = image.Width * image.Height;
            Parallel.For(0, pixelCount, delegate (int i)
            {
                if (image.Has(i))
                {
                    for (int c = 0; c < 3; ++c)
                    {
                        float v = Math.Min(Math.Max(image.Pixels[i * 3 + c], 0), 1);
                        int index = Math.Min(Math.Max((int)Math.Floor(tableSize * v), 0), tableSize - 1);
                        result.Pixels[i * 3 + c] = table[index];
                    }
                }
            });
            return result;
        }
    }

    public sealed class VignettingEffect : ImageEffect
    {
        public override string Source { get { return "SuperLuxCore"; } }
        public override string Name { get { return "VIGNETTING"; } }
        public override EffectSpace Space { get { return EffectSpace.LinearRGB; } }
        public override EffectParameter[] Parameters
        {
            get { return new EffectParameter[] { new EffectParameter("scale", EffectParameterKind.Float, 0.4, 0, 1) }; }
        }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            float scale = values.Float("scale");
            int width = image.Width;
            int height = image.Height;
            float invWidth = 1.0f / width;
            float invHeight = 1.0f / height;
            PipelineImage result = image.Clone();
            for (int y = 0; y < height; ++y)
            {
                for (int x = 0; x < width; ++x)
                {
                    int index = x + y * width;
                    if (image.Has(index))
                    {
                        float nx = x * invWidth;
                        float ny = y * invHeight;
                        float xOffset = (nx - 0.5f) * 2.0f;
                        float yOffset = (ny - 0.5f) * 2.0f;
                        float tOffset = (float)Math.Sqrt(xOffset * xOffset + yOffset * yOffset);
                        float invOffset = 1.0f - Math.Abs(tOffset) * 1.42f;
                        float vWeight = (1.0f - invOffset) * (1.0f - scale) + invOffset * 1.0f;
                        result.Pixels[index * 3] *= vWeight;
                        result.Pixels[index * 3 + 1] *= vWeight;
                        result.Pixels[index * 3 + 2] *= vWeight;
                    }
                }
            }
            return result;
        }
    }

    public sealed class BloomEffect : ImageEffect
    {
        public override string Source { get { return "SuperLuxCore"; } }
        public override string Name { get { return "BLOOM"; } }
        public override EffectSpace Space { get { return EffectSpace.LinearRGB; } }
        public override EffectParameter[] Parameters
        {
            get
            {
                return new EffectParameter[]
                {
                    new EffectParameter("radius", EffectParameterKind.Float, 0.07, 0, 1),
                    new EffectParameter("weight", EffectParameterKind.Float, 0.25, 0, 1)
                };
            }
        }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            float radius = values.Float("radius");
            float weight = values.Float("weight");
            int width = image.Width;
            int height = image.Height;
            int bloomSupport = (int)(radius * Math.Max(width, height));
            int bloomWidth = bloomSupport / 2;
            int bloomFilterSize = 2 * bloomWidth * bloomWidth + 1;
            float[] bloomFilter = new float[bloomFilterSize];
            for (int i = 0; i < bloomWidth * bloomWidth; ++i)
            {
                const float z0 = 3.8317f;
                float dist = z0 * (float)Math.Sqrt(i) / bloomWidth;
                if (dist == 0)
                {
                    bloomFilter[i] = 1;
                }
                else if (dist >= z0)
                {
                    bloomFilter[i] = 0;
                }
                else
                {
                    // The Airy disc approximated by a Gaussian
                    const float sigma2 = 1.698022698724f;
                    bloomFilter[i] = (float)Math.Exp(-dist * dist / sigma2);
                }
            }
            float[] tmp = new float[width * height * 3];
            float[] bloom = new float[width * height * 3];
            Parallel.For(0, height, delegate (int y)
            {
                for (int x = 0; x < width; ++x)
                {
                    if (!image.Has(x + y * width))
                    {
                        continue;
                    }
                    int x0 = Math.Max(x, bloomWidth) - bloomWidth;
                    int x1 = Math.Min(x + bloomWidth, width - 1);
                    float sumWeight = 0;
                    float r = 0, g = 0, b = 0;
                    for (int bx = x0; bx <= x1; ++bx)
                    {
                        if (image.Has(bx + y * width))
                        {
                            int dist2 = (x - bx) * (x - bx);
                            float wt = bloomFilter[dist2];
                            if (wt == 0)
                            {
                                continue;
                            }
                            int offset = (bx + y * width) * 3;
                            sumWeight += wt;
                            r += wt * image.Pixels[offset];
                            g += wt * image.Pixels[offset + 1];
                            b += wt * image.Pixels[offset + 2];
                        }
                    }
                    if (sumWeight > 0)
                    {
                        r /= sumWeight;
                        g /= sumWeight;
                        b /= sumWeight;
                    }
                    int o = (x + y * width) * 3;
                    tmp[o] = r;
                    tmp[o + 1] = g;
                    tmp[o + 2] = b;
                }
            });
            Parallel.For(0, width, delegate (int x)
            {
                for (int y = 0; y < height; ++y)
                {
                    if (!image.Has(x + y * width))
                    {
                        continue;
                    }
                    int y0 = Math.Max(y, bloomWidth) - bloomWidth;
                    int y1 = Math.Min(y + bloomWidth, height - 1);
                    float sumWeight = 0;
                    float r = 0, g = 0, b = 0;
                    for (int by = y0; by <= y1; ++by)
                    {
                        if (image.Has(x + by * width))
                        {
                            int dist2 = (y - by) * (y - by);
                            float wt = bloomFilter[dist2];
                            if (wt == 0)
                            {
                                continue;
                            }
                            int offset = (x + by * width) * 3;
                            sumWeight += wt;
                            r += wt * tmp[offset];
                            g += wt * tmp[offset + 1];
                            b += wt * tmp[offset + 2];
                        }
                    }
                    if (sumWeight > 0)
                    {
                        r /= sumWeight;
                        g /= sumWeight;
                        b /= sumWeight;
                    }
                    int o = (x + y * width) * 3;
                    bloom[o] = r;
                    bloom[o + 1] = g;
                    bloom[o + 2] = b;
                }
            });
            PipelineImage result = image.Clone();
            for (int i = 0; i < width * height; ++i)
            {
                if (image.Has(i))
                {
                    for (int c = 0; c < 3; ++c)
                    {
                        // Lerp(weight, pixel, bloom)
                        result.Pixels[i * 3 + c] = (1.0f - weight) * image.Pixels[i * 3 + c] + weight * bloom[i * 3 + c];
                    }
                }
            }
            return result;
        }
    }

    public sealed class GaussianBlur3x3Effect : ImageEffect
    {
        public override string Source { get { return "SuperLuxCore"; } }
        public override string Name { get { return "GAUSSIANFILTER_3x3"; } }
        public override EffectSpace Space { get { return EffectSpace.LinearRGB; } }
        public override EffectParameter[] Parameters
        {
            get { return new EffectParameter[] { new EffectParameter("weight", EffectParameterKind.Float, 0.15, 0, 1) }; }
        }

        // One pass along `count` samples that are `stride` floats apart (the edges renormalise the two kernel weights that remain)
        private static void BlurLine(float[] source, float[] destination, int start, int count, int stride, float aF, float bF, float cF)
        {
            for (int c = 0; c < 3; ++c)
            {
                float a;
                float b = source[start + c];
                float cc = count > 1 ? source[start + stride + c] : b;
                float leftTotal = bF + cF;
                destination[start + c] = bF / leftTotal * b + cF / leftTotal * cc;
                float totalF = aF + bF + cF;
                float aK = aF / totalF;
                float bK = bF / totalF;
                float cK = cF / totalF;
                for (int i = 1; i < count - 1; ++i)
                {
                    a = b;
                    b = cc;
                    cc = source[start + (i + 1) * stride + c];
                    destination[start + i * stride + c] = aK * a + bK * b + cK * cc;
                }
                float rightTotal = aF + bF;
                a = b;
                b = cc;
                destination[start + (count - 1) * stride + c] = aF / rightTotal * a + bF / rightTotal * b;
            }
        }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            float weight = values.Float("weight");
            int width = image.Width;
            int height = image.Height;
            PipelineImage result = image.Clone();
            float[] tmp = new float[width * height * 3];
            for (int pass = 0; pass < 3; ++pass)
            {
                Parallel.For(0, height, delegate (int y)
                {
                    BlurLine(result.Pixels, tmp, y * width * 3, width, 3, weight, 1.0f, weight);
                });
                Parallel.For(0, width, delegate (int x)
                {
                    BlurLine(tmp, result.Pixels, x * 3, height, width * 3, weight, 1.0f, weight);
                });
            }
            return result;
        }
    }

    internal static class EffectHelpers
    {
        public static bool IsInfinite(PipelineImage image, int pixel)
        {
            return float.IsInfinity(image.Pixels[pixel * 3]) || float.IsInfinity(image.Pixels[pixel * 3 + 1]) ||
                   float.IsInfinity(image.Pixels[pixel * 3 + 2]);
        }

        public static PipelineImage ScaleWhereSampled(PipelineImage image, float scale)
        {
            PipelineImage result = image.Clone();
            int pixelCount = image.Width * image.Height;
            Parallel.For(0, pixelCount, delegate (int i)
            {
                if (image.Has(i))
                {
                    result.Pixels[i * 3] *= scale;
                    result.Pixels[i * 3 + 1] *= scale;
                    result.Pixels[i * 3 + 2] *= scale;
                }
            });
            return result;
        }
    }
}
