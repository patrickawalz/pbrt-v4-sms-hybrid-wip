// (not in pbrt-v4) imagepipeline/pipelineimage.cs
//
// The image that the effects of the image pipeline work on: linear RGB floats (3 per pixel), and optionally the pixels that have
// samples (the effects of SuperLuxCore leave the others alone). The same classes are used by the imgtool command and by the viewers.

using System;
using System.Collections.Generic;

namespace pbrt
{
    public sealed class PipelineImage
    {
        public int Width;
        public int Height;
        // Width * Height * 3
        public float[] Pixels;
        // Width * Height, or null when every pixel has samples
        public bool[] HasSamples;
        // The other channels of the film that some effects read (each null when the film has no such channel): Alpha and Depth are
        // Width * Height, Irradiance Width * Height * 3
        public float[] Alpha;
        public float[] Depth;
        public float[] Irradiance;

        public PipelineImage(int width, int height)
        {
            Width = width;
            Height = height;
            Pixels = new float[width * height * 3];
        }

        public PipelineImage Clone()
        {
            PipelineImage copy = new PipelineImage(Width, Height);
            Array.Copy(Pixels, copy.Pixels, Pixels.Length);
            if (HasSamples != null)
            {
                copy.HasSamples = (bool[])HasSamples.Clone();
            }
            copy.Alpha = Alpha;
            copy.Depth = Depth;
            copy.Irradiance = Irradiance;
            return copy;
        }

        public bool Has(int pixel)
        {
            return HasSamples == null || HasSamples[pixel];
        }

        // The luminance of SuperLuxCore (the Rec. 709 weights)
        public float Luminance(int pixel)
        {
            return 0.212671f * Pixels[pixel * 3] + 0.715160f * Pixels[pixel * 3 + 1] + 0.072169f * Pixels[pixel * 3 + 2];
        }
    }

    public enum EffectParameterKind
    {
        Float,
        Integer,
        Boolean,
        Choice,
        Text
    }

    public sealed class EffectParameter
    {
        public string Name;
        public EffectParameterKind Kind;
        public double Default;
        public double Minimum;
        public double Maximum;
        public string[] Choices;
        public string DefaultText = "";

        public EffectParameter(string name, EffectParameterKind kind, double defaultValue, double minimum, double maximum, string[] choices = null)
        {
            Name = name;
            Kind = kind;
            Default = defaultValue;
            Minimum = minimum;
            Maximum = maximum;
            Choices = choices;
        }
    }

    // The values of the parameters of an effect, by name
    public sealed class EffectValues
    {
        private readonly Dictionary<string, double> values = new Dictionary<string, double>();
        private readonly Dictionary<string, string> texts = new Dictionary<string, string>();

        public double this[string name]
        {
            get { return values[name]; }
            set { values[name] = value; }
        }

        public bool Has(string name)
        {
            return values.ContainsKey(name) || texts.ContainsKey(name);
        }

        public EffectValues Clone()
        {
            EffectValues copy = new EffectValues();
            foreach (KeyValuePair<string, double> entry in values)
            {
                copy.values[entry.Key] = entry.Value;
            }
            foreach (KeyValuePair<string, string> entry in texts)
            {
                copy.texts[entry.Key] = entry.Value;
            }
            return copy;
        }

        public string Text(string name)
        {
            string text;
            return texts.TryGetValue(name, out text) ? text : "";
        }

        public void SetText(string name, string text)
        {
            texts[name] = text;
        }

        public float Float(string name)
        {
            return (float)values[name];
        }

        public int Integer(string name)
        {
            return (int)Math.Round(values[name]);
        }

        public bool Boolean(string name)
        {
            return values[name] != 0;
        }
    }

    // What an effect works on: LuxRender's tonemaps work on the luminance of XYZ, imgtool's on linear RGB
    public enum EffectSpace
    {
        LinearRGB,
        XYZ,
        DisplayRGB
    }

    public abstract class ImageEffect
    {
        // Where the effect came from: "SuperLuxCore", "imgtool", "LuxRender", "Blender"
        public abstract string Source { get; }
        public abstract string Name { get; }
        public abstract EffectSpace Space { get; }
        public abstract EffectParameter[] Parameters { get; }

        // The image the effect makes from `image` (which it does not change). `context` carries what the stack knows (the gamma)
        public abstract PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context);

        public EffectValues DefaultValues()
        {
            EffectValues values = new EffectValues();
            foreach (EffectParameter parameter in Parameters)
            {
                if (parameter.Kind == EffectParameterKind.Text)
                {
                    values.SetText(parameter.Name, parameter.DefaultText);
                }
                else
                {
                    values[parameter.Name] = parameter.Default;
                }
            }
            return values;
        }
    }

    // What SuperLuxCore's GetGammaCorrectionValue reads off the pipeline: the gamma of the gamma correction in the stack (2.2 without one)
    public sealed class PipelineContext
    {
        public float Gamma = 2.2f;
        // The colour space of the pixels (the one that the image was read with), for the effects that convert it
        public RGBColorSpace ColorSpace = RGBColorSpace.sRGB;
    }

    public sealed class EffectStep
    {
        public ImageEffect Effect;
        public EffectValues Values;
        public bool Enabled = true;
    }

    public static class EffectStack
    {
        // Applies the steps in order; the gamma of the context is that of the gamma correction in the stack
        public static PipelineImage Run(PipelineImage image, List<EffectStep> steps)
        {
            PipelineContext context = new PipelineContext();
            foreach (EffectStep step in steps)
            {
                if (step.Enabled && step.Effect is GammaCorrectionEffect)
                {
                    context.Gamma = step.Values.Float("gamma");
                }
            }
            PipelineImage current = image;
            foreach (EffectStep step in steps)
            {
                if (step.Enabled)
                {
                    current = step.Effect.Apply(current, step.Values, context);
                }
            }
            return current;
        }

        // The same, with the image after each enabled step (the name of the effect and its image), for a window that shows a layer per effect
        public static List<KeyValuePair<string, PipelineImage>> RunLayers(PipelineImage image, List<EffectStep> steps)
        {
            PipelineContext context = new PipelineContext();
            foreach (EffectStep step in steps)
            {
                if (step.Enabled && step.Effect is GammaCorrectionEffect)
                {
                    context.Gamma = step.Values.Float("gamma");
                }
            }
            List<KeyValuePair<string, PipelineImage>> layers = new List<KeyValuePair<string, PipelineImage>>();
            PipelineImage current = image;
            foreach (EffectStep step in steps)
            {
                if (step.Enabled)
                {
                    current = step.Effect.Apply(current, step.Values, context);
                    layers.Add(new KeyValuePair<string, PipelineImage>(step.Effect.Source + " " + step.Effect.Name, current));
                }
            }
            return layers;
        }
    }
}
