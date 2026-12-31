// (not in pbrt-v4) denoise/statimage.cs
//
// The statistical denoisers (statdenoiser.cs) on an image as the film writes it: the layers "albedo" and "geometry_normal" are the guides and the layers
// "statmoments.*" (statmoments.cs) are the moments of the samples. The viewer's denoise window and imgtool call these.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace pbrt
{
    public enum StatDenoiseMethod
    {
        StatMC2024,
        StatER2025
    }

    public static class StatImageDenoiser
    {
        // True where the image has the moments of the samples (and so the methods can be run on it)
        public static bool HasMoments(Image image)
        {
            return (bool)image.GetChannelDesc(new string[] { "statmoments.n.N" });
        }

        // The lambdas of the transforms of the moments of the image, the identity first
        public static float[] MomentLambdas(Image image)
        {
            List<float> lambdas = new List<float>();
            foreach (string name in image.ChannelNames())
            {
                if (name.StartsWith("statmoments.l") && name.EndsWith(".mean.R"))
                {
                    string token = name.Substring("statmoments.l".Length, name.Length - "statmoments.l".Length - ".mean.R".Length);
                    lambdas.Add(float.Parse(token.Replace('_', '.'), CultureInfo.InvariantCulture));
                }
            }
            // (the channels of an EXR file are in alphabetical order: the identity first, then the others as they are in size)
            lambdas.Sort((float a, float b) => a == 1.0f ? (b == 1.0f ? 0 : -1) : (b == 1.0f ? 1 : a.CompareTo(b)));
            return lambdas.ToArray();
        }

        private static int Offset(Image image, string name)
        {
            ImageChannelDesc desc = image.GetChannelDesc(new string[] { name });
            return (bool)desc ? desc.offset[0] : -1;
        }

        private static float[] ReadRGB(Image image, string red, string green, string blue)
        {
            int r = Offset(image, red);
            int g = Offset(image, green);
            int b = Offset(image, blue);
            if (r < 0 || g < 0 || b < 0)
            {
                return null;
            }
            Point2i resolution = image.Resolution();
            float[] result = new float[resolution.x * resolution.y * 3];
            for (int y = 0; y < resolution.y; ++y)
            {
                for (int x = 0; x < resolution.x; ++x)
                {
                    Point2i p = new Point2i(x, y);
                    int at = 3 * (resolution.x * y + x);
                    result[at] = image.GetChannel(p, r);
                    result[at + 1] = image.GetChannel(p, g);
                    result[at + 2] = image.GetChannel(p, b);
                }
            }
            return result;
        }

        // The moments of the image
        public static StatMomentBuffer ReadMoments(Image image)
        {
            Point2i resolution = image.Resolution();
            float[] lambdas = MomentLambdas(image);
            StatMomentBuffer moments = new StatMomentBuffer(resolution.x, resolution.y, lambdas);
            int countOffset = Offset(image, "statmoments.n.N");
            for (int y = 0; y < resolution.y; ++y)
            {
                for (int x = 0; x < resolution.x; ++x)
                {
                    moments.SampleCounts[resolution.x * y + x] = (int)Math.Round(image.GetChannel(new Point2i(x, y), countOffset));
                }
            }
            for (int transform = 0; transform < lambdas.Length; ++transform)
            {
                string prefix = "statmoments." + StatMomentBuffer.LambdaName(lambdas[transform]) + ".";
                float[][] targets = new float[][] { moments.Mean[transform], moments.M2[transform], moments.M3[transform], moments.M4[transform],
                                                    moments.C2X[transform], moments.C2Y[transform], moments.M1[transform] };
                for (int statistic = 0; statistic < targets.Length; ++statistic)
                {
                    string name = prefix + StatMomentBuffer.StatisticNames[statistic];
                    float[] values = ReadRGB(image, name + ".R", name + ".G", name + ".B");
                    Array.Copy(values, targets[statistic], values.Length);
                }
            }
            return moments;
        }

        // The R, G and B of an image (3 floats per pixel)
        public static float[] ReadColour(Image image)
        {
            return ReadRGB(image, "R", "G", "B");
        }

        // The numbers that the denoisers work from, copied out of the image (so a render that goes on changing the image does not change them)
        public sealed class Input
        {
            public StatMomentBuffer Moments;
            public float[] Film;
            public float[] Albedo;
            public float[] Normal;
            // An image that was denoised already (Open Image Denoise): the weights of the neighbours follow it too
            public float[] ColourGuide;
        }

        // The film is the image's own R, G and B (the mean of the samples); the guides are the layers of the albedo and the normal where the image has them
        // (and the caller wants them)
        public static Input Read(Image image, bool useAlbedo, bool useNormal)
        {
            if (!HasMoments(image))
            {
                throw new InvalidOperationException("The image has no moments of the samples (render it with \"stat_moments\" in the \"aovs\" of the film).");
            }
            Input input = new Input();
            input.Moments = ReadMoments(image);
            input.Film = ReadRGB(image, "R", "G", "B");
            input.Albedo = useAlbedo ? ReadRGB(image, "albedo.R", "albedo.G", "albedo.B") : null;
            input.Normal = useNormal ? ReadRGB(image, "geometry_normal.X", "geometry_normal.Y", "geometry_normal.Z") : null;
            return input;
        }

        // The denoised film and, for StatER, the variance of its mean (3 floats per pixel each)
        public sealed class Result
        {
            public float[] Film;
            public float[] VarianceOfMean;
        }

        // The denoised RGB (3 floats per pixel). progress is told the fraction that is done (0 to 1)
        public static float[] Denoise(Input input, StatDenoiseMethod method, StatDenoiserSettings settings, Func<double, bool> progress = null)
        {
            return DenoiseWithVariance(input, method, settings, progress).Film;
        }

        public static Result DenoiseWithVariance(Input input, StatDenoiseMethod method, StatDenoiserSettings settings, Func<double, bool> progress = null)
        {
            StatMomentBuffer moments = input.Moments;
            Result result = new Result();
            if (method == StatDenoiseMethod.StatMC2024)
            {
                // (the paper takes the transform with lambda 0.5; with another set of lambdas it is the nearest to it)
                result.Film = StatMCDenoiser.Denoise(moments, input.Film, input.Albedo, input.Normal, settings, moments.NearestTransform(0.5f), input.ColourGuide, progress);
                return result;
            }
            if (moments.TransformCount < 2)
            {
                throw new InvalidOperationException("StatER needs the moments of a Box-Cox transform (the film's \"statlambdas\" has to have one, 0.25 by default).");
            }
            // (StatER takes the identity and the transform with lambda 0.25, the authors' default)
            StatMomentBuffer selected = moments.Select(new int[] { 0, moments.NearestTransform(0.25f) });
            StatERResult statER = StatERDenoiser.Denoise(selected, input.Film, input.Albedo, input.Normal, settings, input.ColourGuide, progress);
            result.Film = statER.Film;
            result.VarianceOfMean = statER.VarianceOfMean;
            return result;
        }

        public static float[] Denoise(Image image, StatDenoiseMethod method, StatDenoiserSettings settings)
        {
            return Denoise(Read(image, true, true), method, settings);
        }
    }
}
