// (not in pbrt-v4) imagepipeline/effectregistry.cs
//
// The effects of the image pipeline by name, for the pipeline window and for imgtool.

using System;
using System.Collections.Generic;

namespace pbrt
{
    public static class EffectRegistry
    {
        private static readonly List<ImageEffect> effects = new List<ImageEffect>
        {
            new LinearToneMapEffect(),
            new AutoLinearToneMapEffect(),
            new LuxLinearToneMapEffect(),
            new Reinhard02ToneMapEffect(),
            new GammaCorrectionEffect(),
            new VignettingEffect(),
            new BloomEffect(),
            new GaussianBlur3x3Effect(),
            new ColorAberrationEffect(),
            new MistEffect(),
            new PremultiplyAlphaEffect(),
            new ContourLinesEffect(),
            new ImgtoolClampEffect(),
            new ImgtoolColorSpaceEffect(),
            new ImgtoolBlackAndWhiteEffect(),
            new ImgtoolDespikeEffect(),
            new ImgtoolScaleEffect(),
            new ImgtoolGammaEffect(),
            new ImgtoolTonemapEffect(),
            new ImgtoolPreserveColorsEffect(),
            new ImgtoolAcesFilmicEffect(),
            new ImgtoolCropEffect(),
            new ImgtoolRepeatPixelsEffect(),
            new ImgtoolFlipYEffect(),
            new ImgtoolBloomEffect(),
            new LuxRenderLinearEffect(),
            new LuxRenderAutoLinearEffect(),
            new LuxRenderMaxWhiteEffect(),
            new LuxRenderNonLinearEffect(),
            new LuxRenderReinhardEffect(),
            new LuxRenderContrastEffect(),
            new LuxRenderFalseColorsEffect(),
            new CameraResponseEffect(),
            new LuxRenderCameraResponseEffect(),
            new BlenderViewTransformEffect(),
            new BlenderFilmResponseEffect()
        };

        public static IReadOnlyList<ImageEffect> All
        {
            get { return effects; }
        }

        public static ImageEffect Find(string source, string name)
        {
            foreach (ImageEffect effect in effects)
            {
                if (effect.Source == source && effect.Name == name)
                {
                    return effect;
                }
            }
            return null;
        }
    }
}
