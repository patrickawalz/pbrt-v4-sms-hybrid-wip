// (not in pbrt-v4) imagepipeline/effects_cameraresponse.cs
//
// The camera response functions of SuperLuxCore (CameraResponsePlugin, slg/film/imagepipeline/plugins/cameraresponse.cpp) and of
// LuxRender (core/cameraresponse.cpp). The two are the same code and the same 50 film presets (checked: the 288 curves of
// cameraresponsefunctions.h are identical), so one class does both. The presets are compiled into the library (embeddedcolordata.cs, made
// from the header by a script, values kept to 9 digits, which is exact for floats), a name that is not a preset is read as a file of
// the format of the Columbia DoRF database (dorfCurves.txt), as LoadFile does.
//
// Where they differ: SuperLuxCore throws when the name is neither a preset nor a readable file with a red curve, LuxRender (fleximage)
// leaves the image alone ("Camera Response Function will not be applied"). LuxRender applies it after the tonemap and the conversion
// to RGB, SuperLuxCore wherever the plugin is in the pipeline.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace pbrt
{
    public sealed class CameraResponseCurves
    {
        public bool Color;
        public float[] RedI = new float[0];
        public float[] RedB = new float[0];
        public float[] GreenI = new float[0];
        public float[] GreenB = new float[0];
        public float[] BlueI = new float[0];
        public float[] BlueB = new float[0];

        private static Dictionary<string, CameraResponseCurves> cache = new Dictionary<string, CameraResponseCurves>();
        private static string[] presetNames;

        public static string[] PresetNames
        {
            get
            {
                if (presetNames == null)
                {
                    List<string> names = new List<string>();
                    foreach (string line in EmbeddedColorData.Lines("cameraresponse.txt"))
                    {
                        if (line.StartsWith("preset "))
                        {
                            names.Add(line.Split(' ')[1]);
                        }
                    }
                    presetNames = names.ToArray();
                }
                return presetNames;
            }
        }

        // CameraResponsePlugin(name) with the gamma compensation. Returns null when the name is neither a preset nor a usable file
        public static CameraResponseCurves Get(string name)
        {
            string key = name;
            if (!LoadsAsPreset(name) && File.Exists(name))
            {
                key = name + "|" + File.GetLastWriteTimeUtc(name).Ticks.ToString(CultureInfo.InvariantCulture);
            }
            lock (cache)
            {
                CameraResponseCurves curves;
                if (cache.TryGetValue(key, out curves))
                {
                    return curves;
                }
                curves = Create(name);
                cache[key] = curves;
                return curves;
            }
        }

        private static bool LoadsAsPreset(string name)
        {
            return Array.IndexOf(PresetNames, name) >= 0;
        }

        private static CameraResponseCurves Create(string name)
        {
            CameraResponseCurves curves = new CameraResponseCurves();
            if (!curves.LoadPreset(name))
            {
                if (!curves.LoadFile(name))
                {
                    return null;
                }
            }

            // Compensate for built-in gamma. Use Y for gamma estimation
            List<float> inputs = new List<float>();
            inputs.AddRange(curves.RedI);
            inputs.AddRange(curves.GreenI);
            inputs.AddRange(curves.BlueI);
            inputs.Sort();
            List<float> unique = new List<float>();
            for (int i = 0; i < inputs.Count; ++i)
            {
                if (i == 0 || inputs[i] != inputs[i - 1])
                {
                    unique.Add(inputs[i]);
                }
            }
            float[] yi = unique.ToArray();
            float[] yb = new float[yi.Length];
            for (int i = 0; i < yi.Length; ++i)
            {
                float[] rgb = new float[] { yi[i], yi[i], yi[i] };
                curves.Map(rgb, 0);
                yb[i] = 0.212671f * rgb[0] + 0.715160f * rgb[1] + 0.072169f * rgb[2];
            }
            float sourceGamma = EstimateGamma(yi, yb);
            AdjustGamma(curves.RedB, 1.0f / sourceGamma);
            AdjustGamma(curves.GreenB, 1.0f / sourceGamma);
            AdjustGamma(curves.BlueB, 1.0f / sourceGamma);
            return curves;
        }

        // Estimates gamma in y = x^gamma using Gauss-Newton iterations
        private static float EstimateGamma(float[] x, float[] y)
        {
            int n = x.Length;
            double gamma = 1.0;
            int iteration = 0;
            double lastSsr = 1e30;
            while (iteration < 100)
            {
                double ssr = 0;
                double jtr = 0.0;
                double jtj = 0.0;
                for (int i = 0; i < n; i++)
                {
                    // log() doesn't behave nice near zero
                    if (x[i] < 1e-12)
                    {
                        continue;
                    }
                    double lx = std.log((double)(x[i]));
                    double xg = std.exp(gamma * lx);
                    double r = y[i] - xg;
                    ssr += r * r;
                    double j = lx * xg;
                    jtr += j * r;
                    jtj += j * j;
                }
                if (std.abs(ssr - lastSsr) < 1e-6)
                {
                    break;
                }
                double delta = jtr / jtj;
                if (std.abs(delta) < 1e-9)
                {
                    break;
                }
                gamma = gamma + delta;
                lastSsr = ssr;
                iteration++;
            }
            return (float)gamma;
        }

        private static void AdjustGamma(float[] to, float gamma)
        {
            for (int i = 0; i < to.Length; i++)
            {
                to[i] = (float)std.pow(to[i], gamma);
            }
        }

        // Map on the three floats at rgb[offset]
        public void Map(float[] rgb, int offset)
        {
            if (Color)
            {
                rgb[offset] = ApplyCrf(rgb[offset], RedI, RedB);
                rgb[offset + 1] = ApplyCrf(rgb[offset + 1], GreenI, GreenB);
                rgb[offset + 2] = ApplyCrf(rgb[offset + 2], BlueI, BlueB);
            }
            else
            {
                float y = 0.212671f * rgb[offset] + 0.715160f * rgb[offset + 1] + 0.072169f * rgb[offset + 2];
                float mapped = ApplyCrf(y, RedI, RedB);
                rgb[offset] = mapped;
                rgb[offset + 1] = mapped;
                rgb[offset + 2] = mapped;
            }
        }

        private static float ApplyCrf(float point, float[] from, float[] to)
        {
            if (point <= from[0])
            {
                return to[0];
            }
            if (point >= from[from.Length - 1])
            {
                return to[to.Length - 1];
            }
            // std::upper_bound: the first element greater than point
            int low = 0;
            int high = from.Length;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (from[middle] > point)
                {
                    high = middle;
                }
                else
                {
                    low = middle + 1;
                }
            }
            int index = low;
            float x1 = from[index - 1];
            float x2 = from[index];
            float y1 = to[index - 1];
            float y2 = to[index];
            float t = (point - x1) / (x2 - x1);
            return (1 - t) * y1 + t * y2;
        }

        private bool LoadPreset(string name)
        {
            bool inPreset = false;
            bool found = false;
            foreach (string line in EmbeddedColorData.Lines("cameraresponse.txt"))
            {
                if (line.StartsWith("preset "))
                {
                    if (found)
                    {
                        break;
                    }
                    string[] header = line.Split(' ');
                    if (header[1] == name)
                    {
                        inPreset = true;
                        found = true;
                        Color = header[2] == "color";
                    }
                    else
                    {
                        inPreset = false;
                    }
                }
                else if (inPreset)
                {
                    string[] fields = line.Split(' ');
                    float[] values = new float[fields.Length - 2];
                    for (int i = 0; i < values.Length; ++i)
                    {
                        values[i] = float.Parse(fields[i + 2], CultureInfo.InvariantCulture);
                    }
                    bool isInput = fields[1] == "I";
                    if (fields[0] == "red")
                    {
                        if (isInput) { RedI = values; } else { RedB = values; }
                    }
                    else if (fields[0] == "green")
                    {
                        if (isInput) { GreenI = values; } else { GreenB = values; }
                    }
                    else
                    {
                        if (isInput) { BlueI = values; } else { BlueB = values; }
                    }
                }
            }
            return found;
        }

        // The format of dorfCurves.txt: "<name>[Red|Green|Blue] graph ...", then "I = ..." and "B = ..." lines
        private bool LoadFile(string name)
        {
            if (!File.Exists(name))
            {
                return false;
            }
            string data = File.ReadAllText(name);
            Regex functionExpression = new Regex("(?<funcname>\\S+)\\s+graph.+\\s+I\\s*=\\s*(?<I>.+$)\\s+B\\s*=\\s*(?<B>.+$)", RegexOptions.Multiline);
            Regex channelExpression = new Regex("^(?<name>.*)(?<channel>Red|Green|Blue)$");
            Regex floatExpression = new Regex("-?\\d*\\.?\\d+(?:[eE][-+]?\\d+)?");

            bool red = false;
            bool green = false;
            bool blue = false;
            string responseName = "";
            Color = false;

            foreach (Match match in functionExpression.Matches(data))
            {
                string functionName = match.Groups["funcname"].Value;
                string baseName = functionName;
                string channel = "Red";
                Match channelMatch = channelExpression.Match(functionName);
                if (channelMatch.Success)
                {
                    baseName = channelMatch.Groups["name"].Value;
                    channel = channelMatch.Groups["channel"].Value;
                }
                if (responseName == "")
                {
                    responseName = baseName;
                }
                else if (responseName != baseName)
                {
                    throw new InvalidDataException("Expected Camera Response Function name '" + responseName + "' but found '" + baseName + "'");
                }

                List<float> inputs = new List<float>();
                foreach (Match number in floatExpression.Matches(match.Groups["I"].Value))
                {
                    inputs.Add(float.Parse(number.Value, CultureInfo.InvariantCulture));
                }
                List<float> outputs = new List<float>();
                foreach (Match number in floatExpression.Matches(match.Groups["B"].Value))
                {
                    outputs.Add(float.Parse(number.Value, CultureInfo.InvariantCulture));
                }

                bool alreadySpecified = channel == "Red" ? red : (channel == "Green" ? green : blue);
                if (alreadySpecified)
                {
                    continue;
                }
                bool consistent = inputs.Count == outputs.Count && inputs.Count > 0;
                if (!consistent)
                {
                    inputs.Clear();
                    outputs.Clear();
                }
                if (channel == "Red")
                {
                    RedI = inputs.ToArray();
                    RedB = outputs.ToArray();
                    red = consistent;
                }
                else if (channel == "Green")
                {
                    GreenI = inputs.ToArray();
                    GreenB = outputs.ToArray();
                    green = consistent;
                }
                else
                {
                    BlueI = inputs.ToArray();
                    BlueB = outputs.ToArray();
                    blue = consistent;
                }
                Color = red && green && blue;
                if (Color)
                {
                    break;
                }
            }

            // Need at least red for either monochrome or color
            return red;
        }
    }

    internal static class CameraResponseApply
    {
        public static PipelineImage Run(PipelineImage image, CameraResponseCurves curves)
        {
            PipelineImage result = image.Clone();
            for (int i = 0; i < image.Width * image.Height; ++i)
            {
                if (image.Has(i))
                {
                    curves.Map(result.Pixels, i * 3);
                }
            }
            return result;
        }
    }

    public sealed class CameraResponseEffect : ImageEffect
    {
        public override string Source { get { return "SuperLuxCore"; } }
        public override string Name { get { return "CAMERA_RESPONSE"; } }
        public override EffectSpace Space { get { return EffectSpace.LinearRGB; } }
        public override EffectParameter[] Parameters
        {
            get
            {
                EffectParameter response = new EffectParameter("name", EffectParameterKind.Text, 0, 0, 0, CameraResponseCurves.PresetNames);
                response.DefaultText = "Advantix_100CD";
                return new EffectParameter[] { response };
            }
        }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            string name = values.Text("name");
            CameraResponseCurves curves = CameraResponseCurves.Get(name);
            if (curves == null)
            {
                throw new FileNotFoundException("Unable to open Camera Response Function file: " + name);
            }
            return CameraResponseApply.Run(image, curves);
        }
    }

    public sealed class LuxRenderCameraResponseEffect : ImageEffect
    {
        public override string Source { get { return "LuxRender"; } }
        public override string Name { get { return "camera response"; } }
        public override EffectSpace Space { get { return EffectSpace.LinearRGB; } }
        public override EffectParameter[] Parameters
        {
            get
            {
                EffectParameter response = new EffectParameter("cameraresponse", EffectParameterKind.Text, 0, 0, 0, CameraResponseCurves.PresetNames);
                response.DefaultText = "";
                return new EffectParameter[] { response };
            }
        }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            string name = values.Text("cameraresponse");
            if (name == "")
            {
                return image.Clone();
            }
            CameraResponseCurves curves = CameraResponseCurves.Get(name);
            if (curves == null)
            {
                // fleximage: "Camera Response Function will not be applied"
                return image.Clone();
            }
            return CameraResponseApply.Run(image, curves);
        }
    }
}
