// (not in pbrt-v4) imagepipeline/effects_blenderfilm.cs
//
// The film response looks of Blender 2.64 to 2.79 (config.ocio of v2.79b: 67 looks, process space "linear", each a FileTransform of
// the film's 1D table in luts/film_response/ followed by luts/srgb.spi1d). Cycles of that time took the same data. The tables are the
// B curves of the Columbia DoRF database resampled to 1024 points (checked against the presets of the CameraResponse effect, which
// they match to 2e-7 for the films both have). 20 of the 67 are not among the 50 presets of SuperLuxCore and LuxRender: 4 Canon
// Optura, 4 Eastman Double-X, Fujifilm FP2900Z, 6 Kodak DSCS and 5 Kodak KAF/KAI sensors. Lux has 3 that Blender has not (Agfapan APX).
//
// OpenColorIO evaluates a 1D table by linear interpolation and holds its ends outside the domain, so the input is clamped to 0..1 as it
// was in Blender (there is no gamma estimation as in Lux: the curve goes through the table as it is). The table of srgb.spi1d is the
// sRGB decode, so the result is linear light that the final sRGB encode of the view turns back into the film's response. Later Blender
// versions (2.80 and on) dropped these looks.

using System;
using System.Collections.Generic;
using System.IO;

namespace pbrt
{
    public sealed class BlenderFilmResponseEffect : ImageEffect
    {
        private static string[] lookNames;
        private static string[] lookFiles;

        private static void LoadLooks()
        {
            if (lookNames != null)
            {
                return;
            }
            List<string> names = new List<string>();
            List<string> files = new List<string>();
            foreach (string line in EmbeddedColorData.Lines("film_response/looks.txt"))
            {
                int bar = line.IndexOf('|');
                if (bar > 0)
                {
                    names.Add(line.Substring(0, bar));
                    files.Add(line.Substring(bar + 1));
                }
            }
            lookFiles = files.ToArray();
            lookNames = names.ToArray();
        }

        public static string[] Looks
        {
            get
            {
                LoadLooks();
                return lookNames;
            }
        }

        public override string Source { get { return "Blender"; } }
        public override string Name { get { return "film response look"; } }
        public override EffectSpace Space { get { return EffectSpace.LinearRGB; } }
        public override EffectParameter[] Parameters
        {
            get
            {
                string[] choices = Looks;
                return new EffectParameter[] { new EffectParameter("look", EffectParameterKind.Choice, 0, 0, Math.Max(choices.Length - 1, 0), choices) };
            }
        }

        public static void Look(double[] rgb, int look)
        {
            LoadLooks();
            ColorLookup1D film = ColorManagementData.Table1D("film_response/" + lookFiles[look]);
            ColorLookup1D decode = ColorManagementData.Table1D("film_response/srgb.spi1d");
            film.Apply(rgb);
            decode.Apply(rgb);
        }

        public override PipelineImage Apply(PipelineImage image, EffectValues values, PipelineContext context)
        {
            int look = values.Integer("look");
            PipelineImage result = image.Clone();
            double[] rgb = new double[3];
            for (int i = 0; i < image.Width * image.Height; ++i)
            {
                if (image.Has(i))
                {
                    rgb[0] = result.Pixels[i * 3];
                    rgb[1] = result.Pixels[i * 3 + 1];
                    rgb[2] = result.Pixels[i * 3 + 2];
                    Look(rgb, look);
                    result.Pixels[i * 3] = (float)rgb[0];
                    result.Pixels[i * 3 + 1] = (float)rgb[1];
                    result.Pixels[i * 3 + 2] = (float)rgb[2];
                }
            }
            return result;
        }
    }
}
