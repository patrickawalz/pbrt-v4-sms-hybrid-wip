// (not in pbrt-v4) imagepipeline/effects_superluxcore2.cs
//
// More plugins of SuperLuxCore's image pipeline: colour aberration, mist, premultiply alpha and contour lines.

using System;
using System.Threading.Tasks;

namespace pbrt
{
    public sealed class ColorAberrationEffect : ImageEffect
    {
        public override string Source { get { return "SuperLuxCore"; } }
        public override string Name { get { return "COLOR_ABERRATION"; } }
        public override EffectSpace Space { get { return EffectSpace.LinearRGB; } }
        public override EffectParameter[] Parameters
        {
            get
            {
                return new EffectParameter[]
                {
                    new EffectParameter("amountx", EffectParameterKind.Float, 0.005, 0, 1),
                    new EffectParameter("amounty", EffectParameterKind.Float, 0.005, 0, 1)
                };
            }
        }

        private static void BilinearSample(float[] pixels, int width, int height, float x, float y, out float r, out float g, out float b)
        {
            int x1 = Math.Min(Math.Max((int)Math.Floor(x), 0), width - 1);
            int y1 = Math.Min(Math.Max((int)Math.Floor(y), 0), height - 1);
            int x2 = Math.Min(x1 + 1, width - 1);
            int y2 = Math.Min(y1 + 1, height - 1);
            float tx = Math.Min(Math.Max(x - x1, 0.0f), 1.0f);
            float ty = Math.Min(Math.Max(y - y1, 0.0f), 1.0f);
            float w11 = (1.0f - tx) * (1.0f - ty);
            float w21 = tx * (1.0f - ty);
            float w12 = (1.0f - tx) * ty;
            float w22 = tx * ty;
            int i11 = (y1 * width + x1) * 3;
            int i21 = (y1 * width + x2) * 3;
            int i12 = (y2 * width + x1) * 3;
            int i22 = (y2 * width + x2) * 3;
            r = w11 * pixels[i11] + w21 * pixels[i21] + w12 * pixels[i12] + w22 * pixels[i22];
            g = w11 * pixels[i11 + 1] + w21 * pixels[i21 + 1] + w12 * pixels[i12 + 1] + w22 * pixels[i22 + 1];
            b = w11 * pixels[i11 + 2] + w21 * pixels[i21 + 2] + w12 * pixels[i12 + 2] + w22 * pixels[i22 + 2];
        }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            float amountX = values.Float("amountx");
            float amountY = values.Float("amounty");
            int width = image.Width;
            int height = image.Height;
            float invWidth = 1.0f / width;
            float invHeight = 1.0f / height;
            PipelineImage result = image.Clone();
            Parallel.For(0, height, delegate (int y)
            {
                for (int x = 0; x < width; ++x)
                {
                    int index = x + y * width;
                    if (!image.Has(index))
                    {
                        continue;
                    }
                    float nx = x * invWidth;
                    float ny = y * invHeight;
                    float xOffset = nx - 0.5f;
                    float yOffset = ny - 0.5f;
                    float tOffset = (float)Math.Sqrt(xOffset * xOffset + yOffset * yOffset);
                    float rbX = (0.5f + xOffset * (1.0f + tOffset * amountX)) * width;
                    float rbY = (0.5f + yOffset * (1.0f + tOffset * amountY)) * height;
                    float gX = (0.5f + xOffset * (1.0f - tOffset * amountX)) * width;
                    float gY = (0.5f + yOffset * (1.0f - tOffset * amountY)) * height;
                    float rbR, rbG, rbB, gR, gG, gB;
                    BilinearSample(image.Pixels, width, height, rbX, rbY, out rbR, out rbG, out rbB);
                    BilinearSample(image.Pixels, width, height, gX, gY, out gR, out gG, out gB);
                    // The pixel, plus the red and blue of the first sample and the green of the second, halved
                    result.Pixels[index * 3] = (image.Pixels[index * 3] + rbR) * 0.5f;
                    result.Pixels[index * 3 + 1] = (image.Pixels[index * 3 + 1] + gG) * 0.5f;
                    result.Pixels[index * 3 + 2] = (image.Pixels[index * 3 + 2] + rbB) * 0.5f;
                }
            });
            return result;
        }
    }

    public sealed class MistEffect : ImageEffect
    {
        public override string Source { get { return "SuperLuxCore"; } }
        public override string Name { get { return "MIST"; } }
        public override EffectSpace Space { get { return EffectSpace.LinearRGB; } }
        public override EffectParameter[] Parameters
        {
            get
            {
                return new EffectParameter[]
                {
                    new EffectParameter("colorr", EffectParameterKind.Float, 1, 0, 1e4),
                    new EffectParameter("colorg", EffectParameterKind.Float, 1, 0, 1e4),
                    new EffectParameter("colorb", EffectParameterKind.Float, 1, 0, 1e4),
                    new EffectParameter("amount", EffectParameterKind.Float, 0.005, 0, 1),
                    new EffectParameter("startdistance", EffectParameterKind.Float, 0, 0, 1e9),
                    new EffectParameter("enddistance", EffectParameterKind.Float, 10000, 0, 1e9),
                    new EffectParameter("excludebackground", EffectParameterKind.Boolean, 0, 0, 1)
                };
            }
        }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            // Nothing to do without a depth channel
            if (image.Depth == null)
            {
                return image.Clone();
            }
            float[] color = new float[] { values.Float("colorr"), values.Float("colorg"), values.Float("colorb") };
            float amount = values.Float("amount");
            float start = values.Float("startdistance");
            // The end is at least start + 0.1, as SuperLuxCore reads it
            float end = Math.Max(values.Float("enddistance"), start + 0.1f);
            bool excludeBackground = values.Boolean("excludebackground");
            float rangeInverse = 1.0f / (end - start);
            PipelineImage result = image.Clone();
            int pixelCount = image.Width * image.Height;
            for (int i = 0; i < pixelCount; ++i)
            {
                if (!image.Has(i))
                {
                    continue;
                }
                float depth = image.Depth[i];
                if (depth <= start)
                {
                    continue;
                }
                float weight;
                if (float.IsInfinity(depth))
                {
                    if (excludeBackground)
                    {
                        continue;
                    }
                    weight = amount;
                }
                else
                {
                    weight = (1.0f - (float)Math.Exp(-3.0f * (depth - start) * rangeInverse)) * amount;
                }
                for (int c = 0; c < 3; ++c)
                {
                    // Lerp(weight, pixel, color)
                    result.Pixels[i * 3 + c] = (1.0f - weight) * image.Pixels[i * 3 + c] + weight * color[c];
                }
            }
            return result;
        }
    }

    public sealed class PremultiplyAlphaEffect : ImageEffect
    {
        public override string Source { get { return "SuperLuxCore"; } }
        public override string Name { get { return "PREMULTIPLY_ALPHA"; } }
        public override EffectSpace Space { get { return EffectSpace.LinearRGB; } }
        public override EffectParameter[] Parameters
        {
            get { return new EffectParameter[0]; }
        }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            if (image.Alpha == null)
            {
                return image.Clone();
            }
            PipelineImage result = image.Clone();
            int pixelCount = image.Width * image.Height;
            for (int i = 0; i < pixelCount; ++i)
            {
                if (image.Has(i))
                {
                    result.Pixels[i * 3] *= image.Alpha[i];
                    result.Pixels[i * 3 + 1] *= image.Alpha[i];
                    result.Pixels[i * 3 + 2] *= image.Alpha[i];
                }
            }
            return result;
        }
    }

    public sealed class ContourLinesEffect : ImageEffect
    {
        public override string Source { get { return "SuperLuxCore"; } }
        public override string Name { get { return "CONTOUR_LINES"; } }
        public override EffectSpace Space { get { return EffectSpace.LinearRGB; } }
        public override EffectParameter[] Parameters
        {
            get
            {
                return new EffectParameter[]
                {
                    new EffectParameter("scale", EffectParameterKind.Float, 179, 0, 1e9),
                    new EffectParameter("range", EffectParameterKind.Float, 100, 0, 1e9),
                    new EffectParameter("steps", EffectParameterKind.Integer, 8, 2, 1024),
                    new EffectParameter("zerogridsize", EffectParameterKind.Integer, 8, -1, 4096)
                };
            }
        }

        private static readonly float[][] FalseColors = new float[][]
        {
            new float[] { 0.5f, 0.0f, 0.5f },
            new float[] { 0.0f, 0.0f, 0.5f },
            new float[] { 0.0f, 0.75f, 0.0f },
            new float[] { 1.0f, 1.0f, 0.0f },
            new float[] { 1.0f, 0.0f, 0.0f }
        };

        private static float[] FalseColor(float v)
        {
            if (v <= 0)
            {
                return FalseColors[0];
            }
            if (v >= 1)
            {
                return FalseColors[FalseColors.Length - 1];
            }
            int index = (int)Math.Floor(v * (FalseColors.Length - 1));
            float vAtoB = v * (FalseColors.Length - 1) - index;
            float[] a = FalseColors[index];
            float[] b = FalseColors[index + 1];
            return new float[] { (1 - vAtoB) * a[0] + vAtoB * b[0], (1 - vAtoB) * a[1] + vAtoB * b[1], (1 - vAtoB) * a[2] + vAtoB * b[2] };
        }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            // Nothing to do without the irradiance channel
            if (image.Irradiance == null)
            {
                return image.Clone();
            }
            float scale = values.Float("scale");
            float range = Math.Max(values.Float("range"), 0);
            int steps = Math.Max(values.Integer("steps"), 2);
            int zeroGridSize = values.Integer("zerogridsize");
            int width = image.Width;
            int height = image.Height;
            PipelineImage result = image.Clone();
            // The step of a pixel: -1 where the irradiance is zero, `defaultValue` outside of the image or where there are no samples
            Func<int, int, int, float[], int> getStep = delegate (int x, int y, int defaultValue, float[] normalized)
            {
                if (x < 0 || x >= width || y < 0 || y >= height || !image.Has(x + y * width))
                {
                    return defaultValue;
                }
                int p = (x + y * width) * 3;
                float l = scale * (0.212671f * image.Irradiance[p] + 0.715160f * image.Irradiance[p + 1] + 0.072169f * image.Irradiance[p + 2]);
                if (l == 0)
                {
                    return -1;
                }
                float normVal = Math.Min(Math.Max(l / range, 0.0f), 1.0f);
                if (normalized != null)
                {
                    normalized[0] = normVal;
                }
                return (int)Math.Floor((steps - 1) * normVal);
            };
            float[] normalizedValue = new float[1];
            for (int s = 0; s < steps; ++s)
            {
                for (int y = 0; y < height; ++y)
                {
                    for (int x = 0; x < width; ++x)
                    {
                        int pixelIndex = x + y * width;
                        if (!image.Has(pixelIndex))
                        {
                            continue;
                        }
                        int myStep = getStep(x, y, 0, normalizedValue);
                        if (myStep == -1)
                        {
                            // No irradiance information available or black
                            if (zeroGridSize == 0 || (zeroGridSize > 0 && (x % zeroGridSize == 0 || y % zeroGridSize == 0)))
                            {
                                result.Pixels[pixelIndex * 3] = 0;
                                result.Pixels[pixelIndex * 3 + 1] = 0;
                                result.Pixels[pixelIndex * 3 + 2] = 0;
                            }
                        }
                        else
                        {
                            bool isBorder = getStep(x - 1, y, myStep, null) != myStep || getStep(x + 1, y, myStep, null) != myStep ||
                                            getStep(x, y - 1, myStep, null) != myStep || getStep(x, y + 1, myStep, null) != myStep;
                            if (isBorder)
                            {
                                float[] c = FalseColor(normalizedValue[0]);
                                result.Pixels[pixelIndex * 3] = c[0];
                                result.Pixels[pixelIndex * 3 + 1] = c[1];
                                result.Pixels[pixelIndex * 3 + 2] = c[2];
                            }
                        }
                    }
                }
            }
            return result;
        }
    }
}
