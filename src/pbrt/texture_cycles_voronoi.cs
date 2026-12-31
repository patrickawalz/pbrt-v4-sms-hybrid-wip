// (not in pbrt-v4) texture_cycles_voronoi.cs
//
// The Voronoi texture of Blender's Cycles (cyclesvoronoi.cs), as a float texture of one of its outputs and as a colour texture of its colour or position,
// with the gradient of every output by the coordinate in closed form, carried through the mapping and through the textures that the coordinates come from.
//
//     Texture "v" "float" "cycles_voronoi"  "string feature" "smooth_f1" "float scale" 5 "float smoothness" 1
//     Texture "c" "spectrum" "cycles_voronoi" "string output" "color"
//
// The coordinate is the point of the surface by the mapping of the texture (as for the other noises), or its uv ("string space" "uv"); any of its
// coordinates can come from a texture of any kind instead ("texture x", "texture y", "texture z", "texture w": Blender textures, Bercon noise, the simplex
// textures, an image, ...), as the Vector socket of the node does, and then the gradient of the output goes through the derivatives of that texture.
//
//     "integer dimensions" 3        1D reads w alone, 2D reads x and y, 3D x, y and z, 4D all four
//     "string feature" "f1"         f1, f2, smooth_f1, distance_to_edge, n_sphere_radius
//     "string metric" "euclidean"   euclidean, manhattan, chebychev, minkowski (not for distance_to_edge and n_sphere_radius, as in Cycles)
//     "float scale" 5, "float detail" 0, "float roughness" 0.5, "float lacunarity" 2     (as the node: detail 0 to 15, roughness 0 to 1)
//     "float smoothness" 1          of smooth_f1 (the node clamps half of it to 0 to 0.5)
//     "float exponent" 0.5          of the Minkowski metric
//     "float randomness" 1          (0 to 1)
//     "bool normalize" false
//     "string output" "distance"    of the float texture: distance, radius, w, positionx, positiony, positionz, red, green, blue
//                                   of the colour texture: color, position (the three coordinates as the three channels)
//
// The defaults are the ones of the node (the smoothness of the node is 5, which its clamp turns into the same 0.5 as 1 does).

using System;

namespace pbrt
{
    using static pbrt;

    // CyclesVoronoiOutputKind Definition
    public enum CyclesVoronoiOutputKind
    {
        Distance,
        Radius,
        W,
        PositionX,
        PositionY,
        PositionZ,
        Red,
        Green,
        Blue,
        Color,
        Position
    }

    // CyclesVoronoiSettings Definition
    public sealed unsafe class CyclesVoronoiSettings
    {
        // CyclesVoronoiSettings Public Methods
        public CyclesVoronoiSettings(CyclesVoronoiParameters parameters, SimplexFrame frame, CyclesVoronoiOutputKind output)
        {
            this.parameters = parameters;
            this.frame = frame;
            this.output = output;
        }

        // What the kernel reads of a point q: its dimension's coordinates (the 1D function reads w)
        private SimplexPoint ToKernel(SimplexPoint q)
        {
            switch (parameters.Dimensions)
            {
                case 1:
                    return new SimplexPoint(q.w, 0f, 0f, 0f);
                case 2:
                    return new SimplexPoint(q.x, q.y, 0f, 0f);
                case 3:
                    return new SimplexPoint(q.x, q.y, q.z, 0f);
                default:
                    return q;
            }
        }

        // The gradient by the coordinates of the kernel, as the gradient by q
        private SimplexPoint FromKernel(SimplexPoint gradient)
        {
            if (parameters.Dimensions == 1)
            {
                return new SimplexPoint(0f, 0f, 0f, gradient.x);
            }
            return gradient;
        }

        // The outputs of the function at q, with the gradients of the ones asked for
        private CyclesVoronoiOutput Run(SimplexPoint q, bool wantGradient)
        {
            SimplexPoint coordinate = ToKernel(q);
            CyclesVoronoiOutput result = default;
            if (parameters.Feature == CyclesVoronoiFeature.DistanceToEdge)
            {
                result.Distance = CyclesVoronoi.FractalDistanceToEdge(parameters, coordinate, wantGradient, out result.DistanceGradient);
            }
            else if (parameters.Feature == CyclesVoronoiFeature.NSphereRadius)
            {
                result.Radius = CyclesVoronoi.NSphereRadius(parameters, coordinate * parameters.Scale);
            }
            else
            {
                result = CyclesVoronoi.Fractal(parameters, coordinate, wantGradient);
            }
            return result;
        }

        // The float output, and its gradient by q
        private float Select(CyclesVoronoiOutput result, out SimplexPoint gradient)
        {
            gradient = default;
            switch (output)
            {
                case CyclesVoronoiOutputKind.Distance:
                    gradient = result.DistanceGradient;
                    return result.Distance;
                case CyclesVoronoiOutputKind.Radius:
                    return result.Radius;
                case CyclesVoronoiOutputKind.W:
                    gradient = result.PositionGradient(3);
                    return result.Position.w;
                case CyclesVoronoiOutputKind.PositionX:
                    gradient = result.PositionGradient(0);
                    return result.Position.x;
                case CyclesVoronoiOutputKind.PositionY:
                    gradient = result.PositionGradient(1);
                    return result.Position.y;
                case CyclesVoronoiOutputKind.PositionZ:
                    gradient = result.PositionGradient(2);
                    return result.Position.z;
                case CyclesVoronoiOutputKind.Red:
                    gradient = result.ColorGradient(0);
                    return result.Color.x;
                case CyclesVoronoiOutputKind.Green:
                    gradient = result.ColorGradient(1);
                    return result.Color.y;
                default:
                    gradient = result.ColorGradient(2);
                    return result.Color.z;
            }
        }

        public float Value(TextureEvalContext ctx)
        {
            SimplexPoint q = frame.Point(ctx);
            return Select(Run(q, false), out _);
        }

        public float Derivatives(TextureEvalContext ctx, TextureDirections directions, Float* dfdu, Float* dfdv)
        {
            SimplexPoint q = frame.Point(ctx, directions, dfdu != null, dfdv != null, out SimplexPoint dqdu, out SimplexPoint dqdv);
            float value = Select(Run(q, true), out SimplexPoint gradient);
            gradient = FromKernel(gradient);
            if (dfdu != null)
            {
                *dfdu = gradient.Dot(dqdu);
            }
            if (dfdv != null)
            {
                *dfdv = gradient.Dot(dqdv);
            }
            return value;
        }

        // The colour output (colour or position) and its derivatives along the two directions
        public RGB ColorValue(TextureEvalContext ctx, TextureDirections directions, bool wantDerivatives, RGB* dcdu, RGB* dcdv)
        {
            SimplexPoint q;
            SimplexPoint dqdu = default, dqdv = default;
            if (wantDerivatives)
            {
                q = frame.Point(ctx, directions, dcdu != null, dcdv != null, out dqdu, out dqdv);
            }
            else
            {
                q = frame.Point(ctx);
            }
            CyclesVoronoiOutput result = Run(q, wantDerivatives);
            bool position = output == CyclesVoronoiOutputKind.Position;
            SimplexPoint gradientX = FromKernel(position ? result.PositionGradient(0) : result.ColorGradient(0));
            SimplexPoint gradientY = FromKernel(position ? result.PositionGradient(1) : result.ColorGradient(1));
            SimplexPoint gradientZ = FromKernel(position ? result.PositionGradient(2) : result.ColorGradient(2));
            if (wantDerivatives)
            {
                if (dcdu != null)
                {
                    *dcdu = new RGB(gradientX.Dot(dqdu), gradientY.Dot(dqdu), gradientZ.Dot(dqdu));
                }
                if (dcdv != null)
                {
                    *dcdv = new RGB(gradientX.Dot(dqdv), gradientY.Dot(dqdv), gradientZ.Dot(dqdv));
                }
            }
            if (position)
            {
                return new RGB(result.Position.x, result.Position.y, result.Position.z);
            }
            return new RGB(result.Color.x, result.Color.y, result.Color.z);
        }

        // Where the output is, over any coordinate (the bounds are loose where the function has no tight one: a position is not bounded)
        public void Bounds(out Float low, out Float high)
        {
            int dimensions = parameters.Dimensions;
            SimplexPoint zero = default;
            SimplexPoint cell = new SimplexPoint(1f, 1f, 1f, 1f);
            // The distance across a cell, in the metric of the function: the point of the cell that a position is in is at most that far
            float diagonal = CyclesVoronoi.PointDistance(dimensions, zero, cell, parameters, false, out _);
            SimplexPoint twoCells = new SimplexPoint(2f, 2f, 2f, 2f);
            float twoDiagonals = CyclesVoronoi.PointDistance(dimensions, zero, twoCells, parameters, false, out _);
            float maxAmplitude = CyclesVoronoi.MaxAmplitude(parameters);
            int count = 1;
            for (int axis = 0; axis < dimensions; ++axis)
            {
                count *= 5;
            }
            float smoothLoss = parameters.Feature == CyclesVoronoiFeature.SmoothF1 ? parameters.Smoothness * 0.25f * count : 0f;
            switch (output)
            {
                case CyclesVoronoiOutputKind.Distance:
                    {
                        if (parameters.Feature == CyclesVoronoiFeature.NSphereRadius)
                        {
                            low = 0;
                            high = 0;
                            return;
                        }
                        float reach = parameters.Feature == CyclesVoronoiFeature.F2 ? twoDiagonals : diagonal;
                        if (parameters.Feature == CyclesVoronoiFeature.DistanceToEdge)
                        {
                            reach = parameters.MaxDistance * 2f;
                        }
                        float scaleLow = parameters.Feature == CyclesVoronoiFeature.SmoothF1 ? -smoothLoss : 0f;
                        if (parameters.Normalize)
                        {
                            float divisor = parameters.Feature == CyclesVoronoiFeature.DistanceToEdge ? maxAmplitude : maxAmplitude * parameters.MaxDistance;
                            low = scaleLow * maxAmplitude / divisor;
                            high = reach * maxAmplitude / divisor;
                            if (parameters.Feature == CyclesVoronoiFeature.DistanceToEdge)
                            {
                                high = reach / divisor;
                            }
                        }
                        else
                        {
                            low = scaleLow * maxAmplitude;
                            high = reach * maxAmplitude;
                            if (parameters.Feature == CyclesVoronoiFeature.DistanceToEdge)
                            {
                                low = 0;
                                high = reach;
                            }
                        }
                        return;
                    }
                case CyclesVoronoiOutputKind.Radius:
                    low = 0;
                    high = parameters.Feature == CyclesVoronoiFeature.NSphereRadius ? twoDiagonals : 0;
                    return;
                case CyclesVoronoiOutputKind.Red:
                case CyclesVoronoiOutputKind.Green:
                case CyclesVoronoiOutputKind.Blue:
                case CyclesVoronoiOutputKind.Color:
                    {
                        bool none = parameters.Feature == CyclesVoronoiFeature.DistanceToEdge || parameters.Feature == CyclesVoronoiFeature.NSphereRadius;
                        float amplitudeSum = parameters.Normalize ? 1f : maxAmplitude;
                        low = none ? 0 : -smoothLoss * amplitudeSum;
                        high = none ? 0 : amplitudeSum;
                        return;
                    }
                default:
                    // The positions are the points of the cells: as far as the coordinate goes
                    low = float.NegativeInfinity;
                    high = float.PositiveInfinity;
                    return;
            }
        }

        public override string ToString()
        {
            return StringPrintf("[ CyclesVoronoiSettings feature: %s dimensions: %d output: %s ]", parameters.Feature, parameters.Dimensions, output);
        }

        // CyclesVoronoiSettings Public Methods: the reading of the parameters
        public static CyclesVoronoiSettings Read(Transform renderFromTexture, TextureParameterDictionary parameters, bool colorTexture, FileLoc loc)
        {
            string spaceName = parameters.GetOneString("space", "point");
            SimplexFrame.Space space;
            if (spaceName == "point")
            {
                space = SimplexFrame.Space.Point;
            }
            else if (spaceName == "uv")
            {
                space = SimplexFrame.Space.UV;
            }
            else
            {
                ErrorExit(loc, StringPrintf("\"space\": unknown value \"%s\" (point or uv).", spaceName));
                space = SimplexFrame.Space.Point;
            }
            SimplexFrame frame = new SimplexFrame(space, TextureMapping3D.Create(parameters, renderFromTexture, loc), renderFromTexture,
                                                  parameters.GetFloatTextureOrNull("x"), parameters.GetFloatTextureOrNull("y"),
                                                  parameters.GetFloatTextureOrNull("z"), parameters.GetFloatTexture("w", 0f));
            int dimensions = parameters.GetOneInt("dimensions", 3);
            if (dimensions < 1 || dimensions > 4)
            {
                ErrorExit(loc, "\"dimensions\" is 1 to 4.");
            }
            string featureName = parameters.GetOneString("feature", "f1");
            string[] featureNames = { "f1", "f2", "smooth_f1", "distance_to_edge", "n_sphere_radius" };
            CyclesVoronoiFeature feature = CyclesVoronoiFeature.F1;
            bool found = false;
            for (int i = 0; i < featureNames.Length; ++i)
            {
                if (featureNames[i] == featureName)
                {
                    feature = (CyclesVoronoiFeature)i;
                    found = true;
                }
            }
            if (!found)
            {
                ErrorExit(loc, StringPrintf("\"feature\": unknown value \"%s\" (f1, f2, smooth_f1, distance_to_edge, n_sphere_radius).", featureName));
            }
            string metricName = parameters.GetOneString("metric", "euclidean");
            string[] metricNames = { "euclidean", "manhattan", "chebychev", "minkowski" };
            CyclesVoronoiMetric metric = CyclesVoronoiMetric.Euclidean;
            found = false;
            for (int i = 0; i < metricNames.Length; ++i)
            {
                if (metricNames[i] == metricName)
                {
                    metric = (CyclesVoronoiMetric)i;
                    found = true;
                }
            }
            if (!found)
            {
                ErrorExit(loc, StringPrintf("\"metric\": unknown value \"%s\" (euclidean, manhattan, chebychev, minkowski).", metricName));
            }
            CyclesVoronoiParameters voronoi = new CyclesVoronoiParameters(dimensions, feature, metric, parameters.GetOneFloat("scale", 5f),
                                                                           parameters.GetOneFloat("detail", 0f), parameters.GetOneFloat("roughness", 0.5f),
                                                                           parameters.GetOneFloat("lacunarity", 2f), parameters.GetOneFloat("smoothness", 1f),
                                                                           parameters.GetOneFloat("exponent", 0.5f), parameters.GetOneFloat("randomness", 1f),
                                                                           parameters.GetOneBool("normalize", false));
            CyclesVoronoiOutputKind output;
            if (colorTexture)
            {
                string name = parameters.GetOneString("output", "color");
                if (name == "color")
                {
                    output = CyclesVoronoiOutputKind.Color;
                }
                else if (name == "position")
                {
                    output = CyclesVoronoiOutputKind.Position;
                }
                else
                {
                    ErrorExit(loc, StringPrintf("\"output\": unknown value \"%s\" (color or position).", name));
                    output = CyclesVoronoiOutputKind.Color;
                }
            }
            else
            {
                string name = parameters.GetOneString("output", "distance");
                string[] names = { "distance", "radius", "w", "positionx", "positiony", "positionz", "red", "green", "blue" };
                output = CyclesVoronoiOutputKind.Distance;
                found = false;
                for (int i = 0; i < names.Length; ++i)
                {
                    if (names[i] == name)
                    {
                        output = (CyclesVoronoiOutputKind)i;
                        found = true;
                    }
                }
                if (!found)
                {
                    ErrorExit(loc, StringPrintf("\"output\": unknown value \"%s\" (distance, radius, w, positionx, positiony, positionz, red, green, blue).", name));
                }
            }
            return new CyclesVoronoiSettings(voronoi, frame, output);
        }

        // CyclesVoronoiSettings Private Members
        private CyclesVoronoiParameters parameters;
        private SimplexFrame frame;
        private CyclesVoronoiOutputKind output;
    }

    // FloatCyclesVoronoiTexture Definition
    public sealed unsafe class FloatCyclesVoronoiTexture : FloatTexture
    {
        // FloatCyclesVoronoiTexture Public Methods
        public FloatCyclesVoronoiTexture(CyclesVoronoiSettings settings)
        {
            this.settings = settings;
            settings.Bounds(out minimum, out maximum);
        }

        public override Float MinValue()
        {
            return minimum;
        }

        public override Float MaxValue()
        {
            return maximum;
        }

        public override void RegionBounds(Bounds3f region, out Float lo, out Float hi)
        {
            lo = minimum;
            hi = maximum;
        }

        public override Float Evaluate(TextureEvalContext ctx)
        {
            return settings.Value(ctx);
        }

        public override bool HasAnalyticDerivatives()
        {
            return true;
        }

        protected override Float ValueAndDerivatives(TextureEvalContext ctx, TextureDirections directions, Float* dfdu, Float* dfdv)
        {
            return settings.Derivatives(ctx, directions, dfdu, dfdv);
        }

        public override string ToString()
        {
            return StringPrintf("[ FloatCyclesVoronoiTexture settings: %s ]", settings);
        }

        public static FloatCyclesVoronoiTexture Create(Transform renderFromTexture, TextureParameterDictionary parameters, FileLoc loc)
        {
            return new FloatCyclesVoronoiTexture(CyclesVoronoiSettings.Read(renderFromTexture, parameters, false, loc));
        }

        private CyclesVoronoiSettings settings;
        private Float minimum, maximum;
    }

    // SpectrumCyclesVoronoiTexture Definition
    // The colour (or the position) of the Voronoi texture, signed where the smooth feature or the fractal makes it so
    public sealed unsafe class SpectrumCyclesVoronoiTexture : SpectrumRGBTexture
    {
        // SpectrumCyclesVoronoiTexture Public Methods
        public SpectrumCyclesVoronoiTexture(CyclesVoronoiSettings settings, SpectrumType spectrumType) : base(spectrumType)
        {
            this.settings = settings;
            rgbTexture = new VoronoiRGB(settings);
        }

        public override Float MaxValue()
        {
            return pbrt.RGBSpectrumBound(conversionType, RGBColorSpace.sRGB, 1);
        }

        public override string ToString()
        {
            return StringPrintf("[ SpectrumCyclesVoronoiTexture settings: %s ]", settings);
        }

        public static SpectrumCyclesVoronoiTexture Create(Transform renderFromTexture, TextureParameterDictionary parameters, SpectrumType spectrumType,
                                                          FileLoc loc)
        {
            return new SpectrumCyclesVoronoiTexture(CyclesVoronoiSettings.Read(renderFromTexture, parameters, true, loc), spectrumType);
        }

        private CyclesVoronoiSettings settings;

        private sealed class VoronoiRGB : RGBTexture
        {
            public VoronoiRGB(CyclesVoronoiSettings settings)
            {
                this.settings = settings;
            }

            public override RGB Evaluate(TextureEvalContext ctx)
            {
                return settings.ColorValue(ctx, default, false, null, null);
            }

            public override RGBColorSpace ColorSpace()
            {
                return RGBColorSpace.sRGB;
            }

            public override bool HasAnalyticDerivatives()
            {
                return true;
            }

            protected override RGB ValueAndDerivatives(TextureEvalContext ctx, TextureDirections directions, RGB* dfdu, RGB* dfdv)
            {
                return settings.ColorValue(ctx, directions, true, dfdu, dfdv);
            }

            public override string ToString()
            {
                return StringPrintf("[ VoronoiRGB settings: %s ]", settings);
            }

            private CyclesVoronoiSettings settings;
        }
    }
}
