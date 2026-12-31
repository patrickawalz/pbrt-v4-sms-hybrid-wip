// (not in pbrt-v4) imagepipeline/effects_luxrender.cs
//
// The tone maps of LuxRender 0.8 (lux/tonemaps), ported from their sources: linear, autolinear, maxwhite, nonlinear, reinhard, contrast
// and falsecolors. LuxRender maps the XYZ image; the maps of it that only scale by a function of the luminance Y scale the RGB of the
// image by the same factor (the luminance is that of the colour space of the pixels), and falsecolors builds XYZ from its own colour
// system and converts it to the colour space of the pixels. The film passes 100 as the maximum display luminance.

using System;
using System.Threading.Tasks;

namespace pbrt
{
    internal static class LuxRenderHelpers
    {
        public const float MaxDisplayY = 100.0f;

        public static float[] Luminances(PipelineImage image, PipelineContext context)
        {
            RGB v = context.ColorSpace.LuminanceVector();
            int pixelCount = image.Width * image.Height;
            float[] y = new float[pixelCount];
            for (int i = 0; i < pixelCount; ++i)
            {
                y[i] = v.r * image.Pixels[i * 3] + v.g * image.Pixels[i * 3 + 1] + v.b * image.Pixels[i * 3 + 2];
            }
            return y;
        }

        public static PipelineImage Scale(PipelineImage image, Func<int, float> factor)
        {
            PipelineImage result = image.Clone();
            int pixelCount = image.Width * image.Height;
            Parallel.For(0, pixelCount, delegate (int i)
            {
                float f = factor(i);
                result.Pixels[i * 3] *= f;
                result.Pixels[i * 3 + 1] *= f;
                result.Pixels[i * 3 + 2] *= f;
            });
            return result;
        }
    }

    public abstract class LuxRenderEffect : ImageEffect
    {
        public override string Source { get { return "LuxRender"; } }
        public override EffectSpace Space { get { return EffectSpace.XYZ; } }
    }

    // "linear": exposure / fstop^2 * sensitivity * 0.65 / 10 * (118 / 255)^gamma
    public sealed class LuxRenderLinearEffect : LuxRenderEffect
    {
        public override string Name { get { return "linear"; } }
        public override EffectParameter[] Parameters
        {
            get
            {
                return new EffectParameter[]
                {
                    new EffectParameter("sensitivity", EffectParameterKind.Float, 100, 1, 1e6),
                    new EffectParameter("exposure", EffectParameterKind.Float, 1.0 / 1000.0, 1e-6, 1e4),
                    new EffectParameter("fstop", EffectParameterKind.Float, 2.8, 0.1, 128),
                    new EffectParameter("gamma", EffectParameterKind.Float, 2.2, 0.1, 10)
                };
            }
        }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            float factor = LuxLinearToneMapEffect.GetScale(values.Float("sensitivity"), values.Float("exposure"), values.Float("fstop"), values.Float("gamma"));
            return LuxRenderHelpers.Scale(image, delegate (int i) { return factor; });
        }
    }

    // "autolinear": the mean luminance (of the pixels with luminance) goes to 1.25 (118 / 255)^gamma, the gamma of the film
    public sealed class LuxRenderAutoLinearEffect : LuxRenderEffect
    {
        public override string Name { get { return "autolinear"; } }
        public override EffectParameter[] Parameters { get { return new EffectParameter[0]; } }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            float[] y = LuxRenderHelpers.Luminances(image, context);
            float sum = 0;
            int count = 0;
            for (int i = 0; i < y.Length; ++i)
            {
                if (y[i] <= 0)
                {
                    continue;
                }
                sum += y[i];
                ++count;
            }
            sum = sum / Math.Max(1, count);
            if (sum <= 0)
            {
                return image.Clone();
            }
            float factor = 1.25f / sum * (float)Math.Pow(118.0 / 255.0, context.Gamma);
            return LuxRenderHelpers.Scale(image, delegate (int i) { return factor; });
        }
    }

    // "maxwhite": the largest luminance goes to 1
    public sealed class LuxRenderMaxWhiteEffect : LuxRenderEffect
    {
        public override string Name { get { return "maxwhite"; } }
        public override EffectParameter[] Parameters { get { return new EffectParameter[0]; } }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            float[] y = LuxRenderHelpers.Luminances(image, context);
            float maxY = 0;
            for (int i = 0; i < y.Length; ++i)
            {
                maxY = Math.Max(maxY, y[i]);
            }
            float s = 1.0f / maxY;
            return LuxRenderHelpers.Scale(image, delegate (int i) { return s; });
        }
    }

    // "nonlinear": (1 + Y / maxY^2) / (1 + Y), with maxY the world adaptation luminance when it is not given
    public sealed class LuxRenderNonLinearEffect : LuxRenderEffect
    {
        public override string Name { get { return "nonlinear"; } }
        public override EffectParameter[] Parameters
        {
            get { return new EffectParameter[] { new EffectParameter("maxY", EffectParameterKind.Float, 0, 0, 1e9) }; }
        }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            float maxY = values.Float("maxY");
            float[] y = LuxRenderHelpers.Luminances(image, context);
            float invY2;
            if (maxY <= 0)
            {
                float Ywa = 0;
                int count = 0;
                for (int i = 0; i < y.Length; ++i)
                {
                    if (y[i] <= 0)
                    {
                        continue;
                    }
                    Ywa += (float)Math.Log(y[i]);
                    ++count;
                }
                Ywa = (float)Math.Exp(Ywa / Math.Max(1, count));
                invY2 = 1.0f / (Ywa * Ywa);
            }
            else
            {
                invY2 = 1.0f / (maxY * maxY);
            }
            return LuxRenderHelpers.Scale(image, delegate (int i) { return (1.0f + y[i] * invY2) / (1.0f + y[i]); });
        }
    }

    // "reinhard" (equation 4 of Reinhard et al., with Indigo's parameters)
    public sealed class LuxRenderReinhardEffect : LuxRenderEffect
    {
        public override string Name { get { return "reinhard"; } }
        public override EffectParameter[] Parameters
        {
            get
            {
                return new EffectParameter[]
                {
                    new EffectParameter("prescale", EffectParameterKind.Float, 1, 1e-4, 1e4),
                    new EffectParameter("postscale", EffectParameterKind.Float, 1, 1e-4, 1e4),
                    new EffectParameter("burn", EffectParameterKind.Float, 7, 0, 1e4)
                };
            }
        }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            const float a = 0.1f;
            float prescaleParameter = values.Float("prescale");
            float postscaleParameter = values.Float("postscale");
            float burn = values.Float("burn");
            float[] y = LuxRenderHelpers.Luminances(image, context);
            float Ywa = 0;
            int count = 0;
            for (int i = 0; i < y.Length; ++i)
            {
                if (y[i] > 0)
                {
                    Ywa += (float)Math.Log(Math.Max(y[i], 1e-6f));
                    ++count;
                }
            }
            Ywa = count > 0 ? (float)Math.Exp(Ywa / count) : 1.0f;
            float invB2 = burn > 0 ? 1.0f / (burn * burn) : 1e5f;
            float scale = a / Ywa;
            float preScale = scale / prescaleParameter;
            float postScale = scale * postscaleParameter;
            return LuxRenderHelpers.Scale(image, delegate (int i)
            {
                float ys = y[i] * preScale;
                return postScale * (1.0f + ys * invB2) / (1.0f + ys);
            });
        }
    }

    // "contrast": the contrast preserving factor of Ward et al., with the display adaptation luminance `ywa`
    public sealed class LuxRenderContrastEffect : LuxRenderEffect
    {
        public override string Name { get { return "contrast"; } }
        public override EffectParameter[] Parameters
        {
            get { return new EffectParameter[] { new EffectParameter("ywa", EffectParameterKind.Float, 50, 1e-3, 1e6) }; }
        }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            float displayAdaptationY = values.Float("ywa");
            float[] y = LuxRenderHelpers.Luminances(image, context);
            float Ywa = 0;
            int count = 0;
            for (int i = 0; i < y.Length; ++i)
            {
                if (y[i] <= 0)
                {
                    continue;
                }
                Ywa += (float)Math.Log(y[i]);
                ++count;
            }
            Ywa = (float)Math.Exp(Ywa / Math.Max(1, count));
            float s = (float)Math.Pow((1.219f + Math.Pow(displayAdaptationY, 0.4f)) / (1.219f + Math.Pow(Ywa, 0.4f)), 2.5f) / LuxRenderHelpers.MaxDisplayY;
            return LuxRenderHelpers.Scale(image, delegate (int i) { return s; });
        }
    }

    // "falsecolors": the luminance, scaled, as a colour of one of the scales
    public sealed class LuxRenderFalseColorsEffect : LuxRenderEffect
    {
        public static readonly string[] Methods = new string[] { "linear", "log", "log3" };
        public static readonly string[] Scales = new string[] { "std", "lmk", "red", "white", "yellow", "speos" };

        public override string Name { get { return "falsecolors"; } }
        public override EffectParameter[] Parameters
        {
            get
            {
                return new EffectParameter[]
                {
                    new EffectParameter("min", EffectParameterKind.Float, 0, 0, 1e9),
                    new EffectParameter("max", EffectParameterKind.Float, 1, 0, 1e9),
                    new EffectParameter("method", EffectParameterKind.Choice, 0, 0, 2, Methods),
                    new EffectParameter("colorscale", EffectParameterKind.Choice, 0, 0, 5, Scales)
                };
            }
        }

        private static float[] Scale255(float r, float g, float b)
        {
            return new float[] { r / 255.0f, g / 255.0f, b / 255.0f };
        }

        private static float[] Std(float falseValue)
        {
            int value = (int)(Math.Min(Math.Max(falseValue, 0.0f), 1.0f) * 1023);
            int i = value / 128;
            int v = value % 128;
            if (value == 0)
            {
                return Scale255(0, 0, 128);
            }
            switch (i)
            {
                case 0: return Scale255(0, 0, 128 + v);
                case 1: return Scale255(0, v, 255);
                case 2: return Scale255(0, 127 + v, 255);
                case 3: return Scale255(v, 255, 255 - v);
                case 4: return Scale255(127 + v, 255, 127 - v);
                case 5: return Scale255(255, 255 - v, 0);
                case 6: return Scale255(255, 128 - v, 0);
                case 7: return Scale255(255 - v, 0, 0);
                default: return Scale255(0, 0, 0);
            }
        }

        private static float[] Lmk(float falseValue)
        {
            int value = (int)(Math.Min(Math.Max(falseValue, 0.0f), 1.0f) * 1279);
            int i = value / 256;
            int v = value % 256;
            if (value == 0)
            {
                return Scale255(0, 0, 0);
            }
            switch (i)
            {
                case 0: return Scale255(0, 0, v);
                case 1: return Scale255(0, v, 255 - v);
                case 2: return Scale255(v, 255 - v, 0);
                case 3: return Scale255(255, v, 0);
                case 4: return Scale255(255, 255, v);
                default: return Scale255(0, 0, 0);
            }
        }

        private static float[] Speos(float falseValue)
        {
            int value = (int)(Math.Min(Math.Max(falseValue, 0.0f), 1.0f) * 1535);
            int i = value / 256;
            int v = value % 256;
            if (value == 0)
            {
                return Scale255(0, 0, 0);
            }
            switch (i)
            {
                case 0: return Scale255(0, 0, v);
                case 1: return Scale255(0, v, 255);
                case 2: return Scale255(0, 255, 255 - v);
                case 3: return Scale255(v, 255, 0);
                case 4: return Scale255(255, 255 - v, 0);
                case 5: return Scale255(255, v, v);
                default: return Scale255(0, 0, 0);
            }
        }

        private static float[] ValueToRGB(int colorScale, float value)
        {
            float v = Math.Min(Math.Max(value, 0.0f), 1.0f);
            switch (colorScale)
            {
                case 0: return Std(value);
                case 1: return Lmk(value);
                case 2: return v == 0 ? new float[] { 0, 0, 0 } : new float[] { v, 0, 0 };
                case 3: return v == 0 ? new float[] { 0, 0, 0 } : new float[] { v, v, v };
                case 4: return v == 0 ? new float[] { 0, 0, 0 } : new float[] { v, 0.287245165f * v, 0 };
                case 5: return Speos(value);
                default: return new float[] { value, value, value };
            }
        }

        private static float ValueScale(int method, float value)
        {
            switch (method)
            {
                case 1: return (float)Math.Log10(1.0f + 9.0f * value);
                case 2: return (float)Math.Pow(Math.Log10(1.0f + 9.0f * value), 1.0f / 3.0f);
                default: return value;
            }
        }

        // The XYZ of an RGB of the colour system that LuxRender makes (0.64, 0.33, 0.21, 0.71, 0.15, 0.06, white 0.3127, 0.3290), as
        // for any set of primaries: the columns are the chromaticities of the primaries scaled so that their sum is the white
        private static double[,] AdobeXYZFromRGB()
        {
            double[] xs = new double[] { 0.64, 0.21, 0.15 };
            double[] ys = new double[] { 0.33, 0.71, 0.06 };
            double xw = 0.3127;
            double yw = 0.3290;
            double[,] p = new double[3, 3];
            for (int c = 0; c < 3; ++c)
            {
                p[0, c] = xs[c] / ys[c];
                p[1, c] = 1;
                p[2, c] = (1 - xs[c] - ys[c]) / ys[c];
            }
            double[] w = new double[] { xw / yw, 1, (1 - xw - yw) / yw };
            // Solve p * s = w by Cramer's rule
            double det = Det(p);
            double[] s = new double[3];
            for (int c = 0; c < 3; ++c)
            {
                double[,] m = (double[,])p.Clone();
                for (int r = 0; r < 3; ++r)
                {
                    m[r, c] = w[r];
                }
                s[c] = Det(m) / det;
            }
            double[,] result = new double[3, 3];
            for (int r = 0; r < 3; ++r)
            {
                for (int c = 0; c < 3; ++c)
                {
                    result[r, c] = p[r, c] * s[c];
                }
            }
            return result;
        }

        private static double Det(double[,] m)
        {
            return m[0, 0] * (m[1, 1] * m[2, 2] - m[1, 2] * m[2, 1]) - m[0, 1] * (m[1, 0] * m[2, 2] - m[1, 2] * m[2, 0]) +
                   m[0, 2] * (m[1, 0] * m[2, 1] - m[1, 1] * m[2, 0]);
        }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            float minY = values.Float("min");
            float maxY = values.Float("max");
            int method = values.Integer("method");
            int colorScale = values.Integer("colorscale");
            float[] y = LuxRenderHelpers.Luminances(image, context);
            double[,] xyzFromRgb = AdobeXYZFromRGB();
            PipelineImage result = image.Clone();
            for (int i = 0; i < y.Length; ++i)
            {
                float luminance = Math.Min(Math.Max(y[i], minY), maxY);
                luminance = (luminance - minY) / (maxY - minY);
                float[] c = ValueToRGB(colorScale, ValueScale(method, luminance));
                double X = xyzFromRgb[0, 0] * c[0] + xyzFromRgb[0, 1] * c[1] + xyzFromRgb[0, 2] * c[2];
                double Y = xyzFromRgb[1, 0] * c[0] + xyzFromRgb[1, 1] * c[1] + xyzFromRgb[1, 2] * c[2];
                double Z = xyzFromRgb[2, 0] * c[0] + xyzFromRgb[2, 1] * c[1] + xyzFromRgb[2, 2] * c[2];
                RGB rgb = context.ColorSpace.ToRGB(new XYZ((Float)X, (Float)Y, (Float)Z));
                result.Pixels[i * 3] = rgb.r;
                result.Pixels[i * 3 + 1] = rgb.g;
                result.Pixels[i * 3 + 2] = rgb.b;
            }
            return result;
        }
    }
}
