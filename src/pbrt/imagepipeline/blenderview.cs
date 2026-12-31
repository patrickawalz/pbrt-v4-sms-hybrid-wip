// (not in pbrt-v4) imagepipeline/blenderview.cs
//
// The view transforms of Blender: Standard, Filmic, AgX, AgX False Color and Khronos PBR Neutral, with Blender's looks. Blender does not
// compute them with formulas: its OpenColorIO configuration (release/datafiles/colormanagement/config.ocio) chains matrices, a log
// allocation and the lookup tables of data/colormanagement. The chains here are those of the configuration, taken for pixels that
// are linear with Rec.709 primaries (the configuration's "Linear Rec.709"), and the tables are applied as OpenColorIO applies them.
//
// The pixels come out as linear light of the display (what Blender's display transform leaves before the sRGB encoding of an sRGB
// display), so that the gamma or output encoding of the pipeline finishes the job: the Filmic table output is sRGB encoded in the
// configuration and is decoded here, the AgX output is Rec.1886 encoded and is decoded with the exponent 2.4, and Khronos PBR
// Neutral is linear.
//
// Exposure is Blender's: the pixels are scaled by 2^exposure before the view transform.

using System;
using System.Threading.Tasks;

namespace pbrt
{
    public static class BlenderColor
    {
        // The matrices of the configuration, taken from XYZ with the white of D65
        public static readonly double[,] RGBFromXYZRec709 = new double[,]
        {
            { 3.2409699, -1.5373832, -0.4986108 },
            { -0.9692436, 1.8759675, 0.0415551 },
            { 0.0556301, -0.2039770, 1.0569715 }
        };
        public static readonly double[,] EGamutFromXYZ = new double[,]
        {
            { 1.5250528, -0.3159135, -0.1226583 },
            { -0.5091526, 1.3333274, 0.1382844 },
            { 0.0957153, 0.0508974, 0.7879558 }
        };
        public static readonly double[,] Rec2020FromXYZ = new double[,]
        {
            { 1.7166512, -0.3556708, -0.2533663 },
            { -0.6666844, 1.6164812, 0.0157685 },
            { 0.0176399, -0.0427706, 0.9421031 }
        };
        // Rec.2020 to the AgX primaries (the rotation and inset of the configuration's AgX Log)
        public static readonly double[,] AgXInset = new double[,]
        {
            { 0.856627153315983, 0.0951212405381588, 0.0482516061458583 },
            { 0.137318972929847, 0.761241990602591, 0.101439036467562 },
            { 0.11189821299995, 0.0767994186031903, 0.811302368396859 }
        };
        // The row that the configuration's grey matrices use for every output channel
        public static readonly double[] AgXLuma = new double[] { 0.2589235355689848, 0.6104985346066525, 0.13057792982436284 };

        public const double AgXLogMinimum = -12.47393;
        public const double AgXLogMaximum = 12.5260688117;
        public const double FilmicLogMinimum = -12.473931188;
        public const double FilmicLogMaximum = 12.526068812;
        public const double FilmicLogDisplayMaximum = 4.026068812;

        public static readonly double[,] XYZFromRGBRec709 = Invert(RGBFromXYZRec709);
        public static readonly double[,] XYZFromEGamut = Invert(EGamutFromXYZ);
        public static readonly double[,] XYZFromRec2020 = Invert(Rec2020FromXYZ);
        public static readonly double[,] AgXInsetInverse = Invert(AgXInset);

        public static double[,] Invert(double[,] m)
        {
            double a = m[0, 0], b = m[0, 1], c = m[0, 2];
            double d = m[1, 0], e = m[1, 1], f = m[1, 2];
            double g = m[2, 0], h = m[2, 1], i = m[2, 2];
            double det = a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g);
            double[,] r = new double[3, 3];
            r[0, 0] = (e * i - f * h) / det;
            r[0, 1] = (c * h - b * i) / det;
            r[0, 2] = (b * f - c * e) / det;
            r[1, 0] = (f * g - d * i) / det;
            r[1, 1] = (a * i - c * g) / det;
            r[1, 2] = (c * d - a * f) / det;
            r[2, 0] = (d * h - e * g) / det;
            r[2, 1] = (b * g - a * h) / det;
            r[2, 2] = (a * e - b * d) / det;
            return r;
        }

        public static void Multiply(double[,] m, double[] v)
        {
            double x = m[0, 0] * v[0] + m[0, 1] * v[1] + m[0, 2] * v[2];
            double y = m[1, 0] * v[0] + m[1, 1] * v[1] + m[1, 2] * v[2];
            double z = m[2, 0] * v[0] + m[2, 1] * v[1] + m[2, 2] * v[2];
            v[0] = x;
            v[1] = y;
            v[2] = z;
        }

        // OpenColorIO's lg2 allocation: log2 (the argument kept above the smallest float), then the fit of [minimum, maximum] to [0, 1]
        public static void Lg2(double[] v, double minimum, double maximum)
        {
            for (int c = 0; c < 3; ++c)
            {
                double x = Math.Max(v[c], 1.17549435e-38);
                v[c] = (Math.Log(x, 2.0) - minimum) / (maximum - minimum);
            }
        }

        public static void Lg2Inverse(double[] v, double minimum, double maximum)
        {
            for (int c = 0; c < 3; ++c)
            {
                v[c] = Math.Pow(2.0, v[c] * (maximum - minimum) + minimum);
            }
        }

        public static double SRGBDecode(double v)
        {
            if (v <= 0.04045)
            {
                return v / 12.92;
            }
            return Math.Pow((v + 0.055) / 1.055, 2.4);
        }

        public static double PowerDecode(double v, double exponent)
        {
            return v > 0 ? Math.Pow(v, exponent) : 0.0;
        }
    }

    public sealed class BlenderViewTransformEffect : ImageEffect
    {
        public static readonly string[] Views = new string[] { "Standard", "Filmic", "AgX", "AgX False Color", "Khronos PBR Neutral" };

        public static readonly string[] Looks = new string[]
        {
            "None",
            "Very High Contrast", "High Contrast", "Medium High Contrast", "Medium Contrast", "Medium Low Contrast", "Low Contrast", "Very Low Contrast",
            "AgX - Punchy", "AgX - Greyscale", "AgX - Very High Contrast", "AgX - High Contrast", "AgX - Medium High Contrast", "AgX - Base Contrast",
            "AgX - Medium Low Contrast", "AgX - Low Contrast", "AgX - Very Low Contrast",
            "False Color - Punchy", "False Color - Greyscale", "False Color - Very High Contrast", "False Color - High Contrast",
            "False Color - Medium High Contrast", "False Color - Base Contrast", "False Color - Medium Low Contrast", "False Color - Low Contrast",
            "False Color - Very Low Contrast"
        };

        // The 1D table of each Filmic look (Medium Contrast has none: its transform does nothing)
        private static string FilmicLookTable(string look)
        {
            switch (look)
            {
                case "Very High Contrast": return "filmic_to_1.20_1-00.spi1d";
                case "High Contrast": return "filmic_to_0.99_1-0075.spi1d";
                case "Medium High Contrast": return "filmic_to_0-85_1-011.spi1d";
                case "Medium Low Contrast": return "filmic_to_0-60_1-04.spi1d";
                case "Low Contrast": return "filmic_to_0-48_1-09.spi1d";
                case "Very Low Contrast": return "filmic_to_0-35_1-30.spi1d";
                default: return null;
            }
        }

        public override string Source { get { return "Blender"; } }
        public override string Name { get { return "view transform"; } }
        public override EffectSpace Space { get { return EffectSpace.LinearRGB; } }
        public override EffectParameter[] Parameters
        {
            get
            {
                return new EffectParameter[]
                {
                    new EffectParameter("view", EffectParameterKind.Choice, 2, 0, Views.Length - 1, Views),
                    new EffectParameter("look", EffectParameterKind.Choice, 0, 0, Looks.Length - 1, Looks),
                    new EffectParameter("exposure", EffectParameterKind.Float, 0, -20, 20)
                };
            }
        }

        // The pixel, linear with Rec.709 primaries, through the AgX Log colour space of the configuration (and back)
        private static void ToAgXLog(double[] v)
        {
            BlenderColor.Multiply(BlenderColor.XYZFromRGBRec709, v);
            BlenderColor.Multiply(BlenderColor.EGamutFromXYZ, v);
            BlenderColor.Lg2(v, BlenderColor.AgXLogMinimum, BlenderColor.AgXLogMaximum);
            ColorManagementData.Table3D("luminance_compensation_bt2020.cube").Apply(v);
            BlenderColor.Lg2Inverse(v, BlenderColor.AgXLogMinimum, BlenderColor.AgXLogMaximum);
            BlenderColor.Multiply(BlenderColor.XYZFromEGamut, v);
            BlenderColor.Multiply(BlenderColor.Rec2020FromXYZ, v);
            BlenderColor.Multiply(BlenderColor.AgXInset, v);
            BlenderColor.Lg2(v, BlenderColor.AgXLogMinimum, BlenderColor.AgXLogMaximum);
        }

        private static void FromAgXLog(double[] v)
        {
            BlenderColor.Lg2Inverse(v, BlenderColor.AgXLogMinimum, BlenderColor.AgXLogMaximum);
            BlenderColor.Multiply(BlenderColor.AgXInsetInverse, v);
            BlenderColor.Multiply(BlenderColor.XYZFromRec2020, v);
            BlenderColor.Multiply(BlenderColor.RGBFromXYZRec709, v);
        }

        // The shadows of OpenColorIO's grading tone for one channel value (0.01 at least) of a shadows setting below 1
        private static double ShadowsCurve(double t, double value, double pivot, double start)
        {
            double x0 = pivot;
            double x2 = Math.Max(start, pivot + 0.01);
            double y0 = x0;
            double y2 = x2;
            double x1 = x0 + (x2 - x0) * 0.5;
            double m0 = Math.Max(0.01, value);
            double m2 = 1.0;
            double y1 = (0.5 / (x2 - x0)) * ((2.0 * y0 + m0 * (x1 - x0)) * (x2 - x1) + (2.0 * y2 - m2 * (x2 - x1)) * (x1 - x0));
            double tL = (t - x0) / (x1 - x0);
            double tR = (t - x1) / (x2 - x1);
            double fL = y0 * (1.0 - tL * tL) + y1 * tL * tL + m0 * (1.0 - tL) * tL * (x1 - x0);
            double fR = y1 * (1.0 - tR) * (1.0 - tR) + y2 * (2.0 - tR) * tR + m2 * (tR - 1.0) * tR * (x2 - x1);
            double result = t < x1 ? fL : fR;
            if (t < x0)
            {
                result = (t - x0) * m0 + y0;
            }
            if (t >= x2)
            {
                result = (t - x2) * m2 + y2;
            }
            return result;
        }

        // The grading primary of the contrast looks, in the log style: contrast about the pivot 0.4, then the saturation
        private static void LogContrast(double[] v, double contrast, double saturation)
        {
            const double pivot = 0.4;
            for (int c = 0; c < 3; ++c)
            {
                v[c] = (v[c] - pivot) * contrast + pivot;
            }
            if (saturation != 1.0)
            {
                double luma = 0.2126 * v[0] + 0.7152 * v[1] + 0.0722 * v[2];
                for (int c = 0; c < 3; ++c)
                {
                    v[c] = luma + saturation * (v[c] - luma);
                }
            }
        }

        // The looks of AgX and False Color (their names after the prefix), applied to the AgX Log values
        private static bool ApplyAgXLook(string name, double[] v)
        {
            switch (name)
            {
                case "Punchy":
                    {
                        // the grading tone shadows: per channel 0.2, then the master 0.35 on every channel, pivot 0.1, start 0.4;
                        // then the ASC CDL power 1.0912 (no clamp: a negative value is kept)
                        for (int c = 0; c < 3; ++c)
                        {
                            v[c] = ShadowsCurve(v[c], 0.2, 0.1, 0.4);
                        }
                        for (int c = 0; c < 3; ++c)
                        {
                            v[c] = ShadowsCurve(v[c], 0.35, 0.1, 0.4);
                        }
                        for (int c = 0; c < 3; ++c)
                        {
                            if (v[c] >= 0)
                            {
                                v[c] = Math.Pow(v[c], 1.0912);
                            }
                        }
                        return true;
                    }
                case "Greyscale":
                    {
                        BlenderColor.Lg2Inverse(v, BlenderColor.AgXLogMinimum, BlenderColor.AgXLogMaximum);
                        double grey = BlenderColor.AgXLuma[0] * v[0] + BlenderColor.AgXLuma[1] * v[1] + BlenderColor.AgXLuma[2] * v[2];
                        v[0] = grey;
                        v[1] = grey;
                        v[2] = grey;
                        BlenderColor.Lg2(v, BlenderColor.AgXLogMinimum, BlenderColor.AgXLogMaximum);
                        return true;
                    }
                case "Very High Contrast":
                    LogContrast(v, 1.57, 0.9);
                    return true;
                case "High Contrast":
                    LogContrast(v, 1.4, 0.95);
                    return true;
                case "Medium High Contrast":
                    LogContrast(v, 1.2, 1.0);
                    return true;
                case "Medium Low Contrast":
                    LogContrast(v, 0.9, 1.05);
                    return true;
                case "Low Contrast":
                    LogContrast(v, 0.8, 1.1);
                    return true;
                case "Very Low Contrast":
                    LogContrast(v, 0.7, 1.15);
                    return true;
                default:
                    // Base Contrast does nothing; Blender leaves a look whose transform does nothing out altogether
                    return false;
            }
        }

        private static void FilmicLog(double[] v)
        {
            BlenderColor.Lg2(v, BlenderColor.FilmicLogMinimum, BlenderColor.FilmicLogMaximum);
            ColorManagementData.Table3D("filmic_desat_33.cube").Apply(v);
            for (int c = 0; c < 3; ++c)
            {
                v[c] = v[c] / 0.66;
            }
        }

        // The view transform of the configuration for one pixel linear with Rec.709 primaries; the result is linear Rec.709
        public static void ViewTransform(double[] v, int view, string look)
        {
            switch (view)
            {
                case 0:
                    return;
                case 1:
                    {
                        string table = FilmicLookTable(look);
                        FilmicLog(v);
                        if (table != null)
                        {
                            // the look: its table, then the inverse of the base table; the colour space comes back to the scene with the log
                            // range of the configuration's to_scene_reference, and the view then starts again from the scene
                            ColorLookup1D lookTable = ColorManagementData.Table1D(table);
                            ColorLookup1D baseTable = ColorManagementData.Table1D("filmic_to_0-70_1-03.spi1d");
                            lookTable.Apply(v);
                            baseTable.ApplyInverse(v);
                            BlenderColor.Lg2Inverse(v, BlenderColor.FilmicLogMinimum, BlenderColor.FilmicLogDisplayMaximum);
                            FilmicLog(v);
                        }
                        ColorManagementData.Table1D("filmic_to_0-70_1-03.spi1d").Apply(v);
                        for (int c = 0; c < 3; ++c)
                        {
                            v[c] = BlenderColor.SRGBDecode(v[c]);
                        }
                        return;
                    }
                case 2:
                case 3:
                    {
                        if (look != null && look.Length > 0)
                        {
                            // the pixel goes through the AgX Log colour space and the look, and is back in the scene space after it
                            ApplyAgXLookPath(v, look, view == 3 ? "False Color - " : "AgX - ");
                        }
                        BlenderColor.Multiply(BlenderColor.XYZFromRGBRec709, v);
                        BlenderColor.Multiply(BlenderColor.EGamutFromXYZ, v);
                        BlenderColor.Lg2(v, BlenderColor.AgXLogMinimum, BlenderColor.AgXLogMaximum);
                        if (view == 2)
                        {
                            ColorManagementData.Table3D("AgX_Base_sRGB.cube").Apply(v);
                            for (int c = 0; c < 3; ++c)
                            {
                                v[c] = BlenderColor.PowerDecode(v[c], 2.4);
                            }
                        }
                        else
                        {
                            ColorManagementData.Table3D("AgX_Base_Rec2020.cube").Apply(v);
                            for (int c = 0; c < 3; ++c)
                            {
                                v[c] = BlenderColor.PowerDecode(v[c], 2.4);
                            }
                            double grey = BlenderColor.AgXLuma[0] * v[0] + BlenderColor.AgXLuma[1] * v[1] + BlenderColor.AgXLuma[2] * v[2];
                            grey = grey > 0 ? Math.Pow(grey, 1.0 / 2.5) : grey;
                            v[0] = grey;
                            v[1] = grey;
                            v[2] = grey;
                            ColorManagementData.Table1D("AgX_False_Color.spi1d").Apply(v);
                            for (int c = 0; c < 3; ++c)
                            {
                                v[c] = BlenderColor.PowerDecode(v[c], 2.4);
                            }
                        }
                        return;
                    }
                case 4:
                    {
                        BlenderColor.Lg2(v, -9.0, 10.0);
                        ColorManagementData.Table3D("pbrNeutral.cube").Apply(v);
                        return;
                    }
                default:
                    throw new ArgumentException("view");
            }
        }

        // The pixel (still linear with Rec.709 primaries) through the AgX Log colour space, the look in it, and back to the scene
        private static bool ApplyAgXLookPath(double[] v, string look, string prefix)
        {
            if (!look.StartsWith(prefix, StringComparison.Ordinal))
            {
                return false;
            }
            string name = look.Substring(prefix.Length);
            if (name == "Base Contrast")
            {
                return false;
            }
            ToAgXLog(v);
            ApplyAgXLook(name, v);
            FromAgXLog(v);
            return true;
        }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            int view = values.Integer("view");
            string look = Looks[values.Integer("look")];
            if (look == "None")
            {
                look = null;
            }
            else if (view == 1)
            {
                // the Filmic looks have no prefix; the others belong to the other views
                if (look.Contains(" - "))
                {
                    look = null;
                }
            }
            else if (view != 2 && view != 3)
            {
                look = null;
            }
            double scale = Math.Pow(2.0, values.Float("exposure"));
            RGBColorSpace colorSpace = context.ColorSpace;
            double[,] rec709FromXYZ = BlenderColor.RGBFromXYZRec709;
            double[,] xyzFromRec709 = BlenderColor.XYZFromRGBRec709;
            PipelineImage result = image.Clone();
            int pixelCount = image.Width * image.Height;
            // the tables are read before the threads start
            ViewTransform(new double[] { 0.18, 0.18, 0.18 }, view, look);
            Parallel.For(0, pixelCount, delegate (int i)
            {
                XYZ xyz = colorSpace.ToXYZ(new RGB(image.Pixels[i * 3], image.Pixels[i * 3 + 1], image.Pixels[i * 3 + 2]));
                double[] v = new double[] { xyz.X, xyz.Y, xyz.Z };
                BlenderColor.Multiply(rec709FromXYZ, v);
                v[0] *= scale;
                v[1] *= scale;
                v[2] *= scale;
                ViewTransform(v, view, look);
                BlenderColor.Multiply(xyzFromRec709, v);
                RGB rgb = colorSpace.ToRGB(new XYZ((Float)v[0], (Float)v[1], (Float)v[2]));
                result.Pixels[i * 3] = rgb.r;
                result.Pixels[i * 3 + 1] = rgb.g;
                result.Pixels[i * 3 + 2] = rgb.b;
            });
            return result;
        }
    }
}
