// (not in pbrt-v4) texture_simplex.cs
//
// The noise textures of Simplex.h (Simon Geilfus, after Stefan Gustavson, Ian McEwan, Inigo Quilez and Stefan's flow noise; BSD licence), as
// textures of Magi: the noises (simplexnoise.cs) and the sums that the library makes of them (simplexfield.cs), each with the gradient of what it
// returns in closed form, so that a bump or a displacement, or anything that asks a texture for its slope, has the true one.
//
//     Texture "n"  "float" "simplex_noise"      "string noise" "dnoise" "integer dimensions" 3
//     Texture "f"  "float" "simplex_fbm"        "integer octaves" 6 "float lacunarity" 2 "float gain" 0.5
//     Texture "r"  "float" "simplex_ridgedmf"   "float ridgeoffset" 1
//     Texture "q"  "float" "simplex_iqfbm"      "integer dimensions" 3
//     Texture "m"  "float" "simplex_iqmatfbm"   "float matrix" [ 1.6 -1.2 1.2 1.6 ]
//     Texture "a"  "float" "simplex_alligator"   (the fractal alligator noise of Houdini/Chaos Group, 3D: "start_frequency", "start_offset", "octaves" (8), "lacunarity", "gain", "attenuation";
//                                                  "noise" "alligator" is the alligator noise as the field of any other simplex texture)
//     "noise" "jonchier"  the cellular noise F1 of Jonchier et al. (JCGT 2019) in 2, 3 or 4 "dimensions", "bool multilevel" for the multi-level grid, "metric" (euclidean, squared, manhattan, chebychev, minkowski + "exponent", minkowskihalf, minkowskifour), "smoothness" 0 to 1 (the smooth F1 of Blender), as the field of any simplex texture
//     Texture "t"  "float" "simplex_noise" "string noise" "tileablesimplex" / "tileablesimplexb"   (tiling noise of 2 or 3 dimensions: "periodx", "periody", "periodz", "angle", "half", "fastrotation", "perlingrid", "gradients")
//     Texture "t"  "float" "simplex_swiss" / "simplex_jordan"   (Scape turbulence over any noise or texture: "warp", "gain1", "warp0", "damp0", "damp", "damp_scale", "octaveseed")
//     Texture "c"  "float" "simplex_curl"       "string component" "length"
//     Texture "c"  "spectrum" "simplex_curl"    (the curl as a colour of its three components: "offset" of distort)
//
// "string noise" is the noise that the sum is of: noise (the default of fbm and ridgedmf), ridged, dnoise (the default of the others), flow (with
// "float angle", the rotation of its gradients), worley and smoothworley (with "float falloff"). A texture can be given in its place, and then the sum is of it:
//
//     "texture tex" "name"      any float texture: the one of Blender, the Bercon noise, an fBm of this library, an image, a constant, ...
//
// The texture is looked up at the point q (the point of the surface by the mapping of the texture, as for the other noises, or its uv with
// "string space" "uv"), at the points of the octaves of the sum (the frequency times q, and so on); so a sum of a texture is the texture at several
// frequencies, and "texture tex" can be a simplex texture too, which is how the compositions of the gallery of the library are made (fBm( fBm( q ) ), ...).
// The coordinates of q may come from textures also ("texture x", "texture y", "texture z", "texture w"; the 4D noises have w).
//
// Parameters, with their defaults:
//
//     "integer dimensions" 3        of the noise (1 to 4); a texture is of 3 (2 for "uv"); the iq sums are of 2 or 3, the curl of 2 or 3
//     "integer seed" -1             a permutation from a seed (the library's seed(); negative: the table of the library)
//     "float angle" 0               of the gradients of the flow noise
//     "float falloff" 3             of the smooth Worley
//     "integer octaves" 4, "float lacunarity" 2, "float gain" 0.5       of the sums (the matrix sum has its matrix for the lacunarity)
//     "float matrix" [ 1.6 -1.2 1.2 1.6 ]     of iqmatfbm: the library's mat2( a, b, c, d ) is the two columns ( a, b ) and ( c, d )
//     "string output" "value"       of fbm: value, or dx, dy, dz, dw: the sum of that derivative of the octaves (the library's dfBm)
//     "string mode" "plain"         of the curl: plain (curlNoise( v )) or fbm (curlNoise( v, octaves, lacunarity, gain ))
//     "string component" "length"   of the float curl: x, y, z or length
//     "bool corrected" false        of iqfbm: the library has two typing mistakes in the sum of its derivatives (see ImprovedQuilezFBm), kept by default
//     "float scale" 1, "float bias" 0       the value is scale times the sum plus bias (the colour of the curl, in each channel)

using System;
using System.Collections.Generic;

namespace pbrt
{
    using static pbrt;

    // SimplexOperator Definition
    public enum SimplexOperator
    {
        Noise,
        FBm,
        RidgedMultiFractal,
        ImprovedQuilezFBm,
        QuilezMatrixFBm,
        Curl,
        SwissTurbulence,
        JordanTurbulence,
        Alligator
    }

    // SimplexTurbulenceParameters Definition
    // The parameters of the Swiss and Jordan turbulence of Scape (the octaves, lacunarity and gain are the settings' own)
    public sealed class SimplexTurbulenceParameters
    {
        public float Warp = 0.15f;
        public float Gain1 = 0.8f;
        public float Warp0 = 0.4f;
        public float WarpJordan = 0.35f;
        public float Damp0 = 1f;
        public float Damp = 0.8f;
        public float DampScale = 1f;
        public float Seed = 0f;
        // The fractal alligator noise of the shader: the multiplier of the point (start_frequency), what is taken off it (start_offset) and the power of the result
        public float StartFrequency = 1f;
        public float StartOffsetX, StartOffsetY, StartOffsetZ;
        public float Attenuation = 1f;
    }

    // SimplexSettings Definition
    // What a simplex texture is: the field that its sum is of, the point that the field is looked up at, and the sum
    public sealed unsafe class SimplexSettings
    {
        // SimplexSettings Public Methods
        public SimplexSettings(SimplexOperator op, SimplexField field, SimplexFrame frame, int dimensions, int octaves, float lacunarity, float gain, float ridgeOffset,
                               float[] matrix, int component, bool corrected, bool curlOctaves, bool length, float scale, float bias, SimplexTurbulenceParameters turbulence)
        {
            this.op = op;
            this.field = field;
            this.frame = frame;
            this.dimensions = dimensions;
            this.octaves = octaves;
            this.lacunarity = lacunarity;
            this.gain = gain;
            this.ridgeOffset = ridgeOffset;
            this.matrix = matrix;
            this.component = component;
            this.corrected = corrected;
            this.curlOctaves = curlOctaves;
            this.length = length;
            this.scale = scale;
            this.bias = bias;
            this.turbulence = turbulence;
        }

        public int Component
        {
            get { return component; }
        }

        public SimplexFrame Frame
        {
            get { return frame; }
        }

        // The sum at q (before the scale and the bias), and its gradient by q where asked for. The component of the output (a derivative of the octaves) is
        // taken here, and the curl has its own function.
        public float Sum(TextureEvalContext ctx, SimplexPoint q, bool wantGradient, out SimplexPoint gradient)
        {
            gradient = default;
            switch (op)
            {
                case SimplexOperator.Noise:
                    if (wantGradient)
                    {
                        return field.ValueGradient(ctx, q, out gradient);
                    }
                    return field.Value(ctx, q);
                case SimplexOperator.FBm:
                    return SimplexOperators.FBm(field, ctx, q, octaves, lacunarity, gain, component, wantGradient, out gradient);
                case SimplexOperator.RidgedMultiFractal:
                    return SimplexOperators.RidgedMultiFractal(field, ctx, q, ridgeOffset, octaves, lacunarity, gain, wantGradient, out gradient);
                case SimplexOperator.ImprovedQuilezFBm:
                    return SimplexOperators.ImprovedQuilezFBm(field, ctx, q, dimensions, octaves, lacunarity, gain, corrected, wantGradient, out gradient);
                case SimplexOperator.SwissTurbulence:
                    return SimplexOperators.SwissTurbulence(field, ctx, q, dimensions, octaves, lacunarity, gain, turbulence.Warp, turbulence.Seed, wantGradient,
                                                            out gradient);
                case SimplexOperator.JordanTurbulence:
                    return SimplexOperators.JordanTurbulence(field, ctx, q, dimensions, octaves, lacunarity, turbulence.Gain1, gain, turbulence.Warp0,
                                                             turbulence.WarpJordan, turbulence.Damp0, turbulence.Damp, turbulence.DampScale, turbulence.Seed,
                                                             wantGradient, out gradient);
                case SimplexOperator.Alligator:
                    {
                        SimplexPoint start = new SimplexPoint(q.x * turbulence.StartFrequency - turbulence.StartOffsetX, q.y * turbulence.StartFrequency - turbulence.StartOffsetY,
                                                              q.z * turbulence.StartFrequency - turbulence.StartOffsetZ, q.w * turbulence.StartFrequency);
                        float fractal = SimplexOperators.AlligatorFractal(field, ctx, start, octaves, lacunarity, gain, wantGradient, out gradient);
                        gradient = gradient * (0.5f * turbulence.StartFrequency);
                        float value = 0.5f * fractal + 0.5f;
                        if (turbulence.Attenuation != 1f)
                        {
                            // pow of the shader (the base is not negative: a negative one gives 0)
                            float power = value > 0f ? MathF.Pow(value, turbulence.Attenuation) : 0f;
                            float slope = value > 0f ? turbulence.Attenuation * MathF.Pow(value, turbulence.Attenuation - 1f) : 0f;
                            gradient = gradient * slope;
                            value = power;
                        }
                        return value;
                    }
                default:
                    return SimplexOperators.QuilezMatrixFBm(field, ctx, q, octaves, matrix, gain, wantGradient, out gradient);
            }
        }

        // The value of a float texture of it, at a context
        public float Value(TextureEvalContext ctx)
        {
            SimplexPoint q = frame.Point(ctx);
            if (op == SimplexOperator.Curl)
            {
                SimplexOperators.Curl(field, ctx, q, dimensions, curlOctaves ? octaves : 0, lacunarity, gain, false, out SimplexPoint curl,
                                      out _, out _, out _);
                return CurlComponent(curl, default, default, default, false, out _);
            }
            return Sum(ctx, q, false, out _) * scale + bias;
        }

        // The value and the derivatives of the float texture along the two directions
        public float Derivatives(TextureEvalContext ctx, TextureDirections directions, Float* dfdu, Float* dfdv)
        {
            SimplexPoint q = frame.Point(ctx, directions, dfdu != null, dfdv != null, out SimplexPoint dqdu, out SimplexPoint dqdv);
            float value;
            SimplexPoint gradient;
            if (op == SimplexOperator.Curl)
            {
                SimplexOperators.Curl(field, ctx, q, dimensions, curlOctaves ? octaves : 0, lacunarity, gain, true, out SimplexPoint curl,
                                      out SimplexPoint jacobianX, out SimplexPoint jacobianY, out SimplexPoint jacobianZ);
                value = CurlComponent(curl, jacobianX, jacobianY, jacobianZ, true, out gradient);
            }
            else
            {
                value = Sum(ctx, q, true, out gradient) * scale + bias;
                gradient = gradient * scale;
            }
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

        // The colour of the curl and its derivatives along the two directions (the three components, each with its own gradient by q)
        public RGB CurlColor(TextureEvalContext ctx, TextureDirections directions, bool wantDerivatives, RGB* dcdu, RGB* dcdv)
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
            SimplexOperators.Curl(field, ctx, q, dimensions, curlOctaves ? octaves : 0, lacunarity, gain, wantDerivatives, out SimplexPoint curl,
                                  out SimplexPoint jacobianX, out SimplexPoint jacobianY, out SimplexPoint jacobianZ);
            if (wantDerivatives)
            {
                if (dcdu != null)
                {
                    *dcdu = new RGB(jacobianX.Dot(dqdu) * scale, jacobianY.Dot(dqdu) * scale, jacobianZ.Dot(dqdu) * scale);
                }
                if (dcdv != null)
                {
                    *dcdv = new RGB(jacobianX.Dot(dqdv) * scale, jacobianY.Dot(dqdv) * scale, jacobianZ.Dot(dqdv) * scale);
                }
            }
            return new RGB(curl.x * scale + bias, curl.y * scale + bias, curl.z * scale + bias);
        }

        // Where the sum is, over any q
        public void Bounds(out Float low, out Float high)
        {
            float lo, hi;
            Bound(out lo, out hi);
            float a = lo * scale + bias;
            float b = hi * scale + bias;
            low = Math.Min(a, b);
            high = Math.Max(a, b);
        }

        // The bounds of the sum before the scale and the bias
        private void Bound(out float low, out float high)
        {
            field.ValueBounds(out float fieldLow, out float fieldHigh);
            float magnitude = Math.Max(Math.Abs(fieldLow), Math.Abs(fieldHigh));
            SimplexOperators.Amplitudes(octaves, gain, out float amplitudes, out float sum);
            switch (op)
            {
                case SimplexOperator.Noise:
                    low = fieldLow;
                    high = fieldHigh;
                    return;
                case SimplexOperator.Alligator:
                    {
                        float half = Math.Max(Math.Abs(fieldLow - 0.5f), Math.Abs(fieldHigh - 0.5f));
                        float total = 0f;
                        float amplitude = 1f;
                        for (int octave = 0; octave < octaves; ++octave)
                        {
                            total += Math.Abs(amplitude) * half;
                            amplitude *= gain;
                        }
                        float a = Math.Max(0.5f - 0.5f * total, 0f);
                        float b = Math.Max(0.5f + 0.5f * total, 0f);
                        float p = turbulence.Attenuation;
                        float pa = a > 0f ? MathF.Pow(a, p) : 0f;
                        float pb = b > 0f ? MathF.Pow(b, p) : 0f;
                        low = Math.Min(pa, pb);
                        high = Math.Max(pa, pb);
                        return;
                    }
                case SimplexOperator.FBm:
                    if (component >= 0)
                    {
                        float gradientBound = field.GradientBound() * field.RawGradientScale;
                        low = -amplitudes * gradientBound;
                        high = amplitudes * gradientBound;
                        return;
                    }
                    low = Math.Min(sum * fieldLow, sum * fieldHigh);
                    high = Math.Max(sum * fieldLow, sum * fieldHigh);
                    if (gain < 0f)
                    {
                        low = -amplitudes * magnitude;
                        high = amplitudes * magnitude;
                    }
                    return;
                case SimplexOperator.RidgedMultiFractal:
                    {
                        float a = ridgeOffset - magnitude;
                        float b = ridgeOffset;
                        float ridgeMax = Math.Max(a * a, b * b);
                        float total = 0f;
                        float amplitude = 0.5f;
                        float power = 1f;
                        for (int octave = 0; octave < octaves; ++octave)
                        {
                            total += Math.Abs(amplitude) * (octave == 0 ? ridgeMax : ridgeMax * ridgeMax);
                            amplitude *= gain;
                        }
                        low = 0f;
                        high = total * power;
                        if (gain < 0f)
                        {
                            low = -high;
                        }
                        return;
                    }
                case SimplexOperator.ImprovedQuilezFBm:
                    low = -amplitudes * magnitude;
                    high = amplitudes * magnitude;
                    return;
                case SimplexOperator.SwissTurbulence:
                    {
                        // each term is amp ( 1 - |n| ), the amplitudes at most gain^i
                        float total = 0f;
                        float amplitude = 1f;
                        for (int octave = 0; octave < octaves; ++octave)
                        {
                            total += Math.Abs(amplitude);
                            amplitude *= gain;
                        }
                        float reach = Math.Max(1f, magnitude);
                        high = total * (gain < 0f ? reach : 1f);
                        low = -total * Math.Max(0f, magnitude - 1f);
                        if (gain < 0f)
                        {
                            low = -total * reach;
                        }
                        return;
                    }
                case SimplexOperator.JordanTurbulence:
                    {
                        float damped = Math.Max(1f, Math.Abs(1f - turbulence.DampScale));
                        float total = 0f;
                        float amplitude = Math.Abs(turbulence.Gain1) * Math.Abs(gain);
                        for (int octave = 1; octave < octaves; ++octave)
                        {
                            total += amplitude * damped;
                            amplitude *= Math.Abs(gain);
                        }
                        float squared = magnitude * magnitude;
                        high = squared * (1f + total);
                        low = (gain < 0f || turbulence.Gain1 < 0f || turbulence.DampScale > 1f) ? -squared * total : 0f;
                        return;
                    }
                case SimplexOperator.QuilezMatrixFBm:
                    {
                        float total = 0f;
                        float amplitude = 1f;
                        for (int octave = 0; octave < octaves; ++octave)
                        {
                            total += Math.Abs(amplitude);
                            amplitude *= gain;
                        }
                        low = -total * magnitude;
                        high = total * magnitude;
                        return;
                    }
                default:
                    {
                        // The components of the curl are a difference of two derivatives of the potential: each is at most the gradient bound (the sum of the
                        // octaves of it for the octave form)
                        float gradientBound = field.GradientBound() * field.RawGradientScale;
                        float octaveSum = curlOctaves ? amplitudes : 1f;
                        float bound = 2f * gradientBound * octaveSum;
                        if (dimensions == 2)
                        {
                            bound = gradientBound * octaveSum;
                        }
                        if (length)
                        {
                            bound *= dimensions == 2 ? 1.4142135f : 1.7320508f;
                        }
                        low = length ? 0f : -bound;
                        high = bound;
                        return;
                    }
            }
        }

        // The component of the curl that the float texture is: its value and the gradient of it (by q) where asked for
        private float CurlComponent(SimplexPoint curl, SimplexPoint jacobianX, SimplexPoint jacobianY, SimplexPoint jacobianZ, bool wantGradient,
                                    out SimplexPoint gradient)
        {
            gradient = default;
            float value;
            switch (component)
            {
                case 0:
                    value = curl.x;
                    gradient = jacobianX;
                    break;
                case 1:
                    value = curl.y;
                    gradient = jacobianY;
                    break;
                case 2:
                    value = curl.z;
                    gradient = jacobianZ;
                    break;
                default:
                    value = MathF.Sqrt(curl.x * curl.x + curl.y * curl.y + curl.z * curl.z);
                    if (wantGradient && value > 0f)
                    {
                        gradient = (jacobianX * curl.x + jacobianY * curl.y + jacobianZ * curl.z) * (1f / value);
                    }
                    break;
            }
            gradient = gradient * scale;
            return value * scale + bias;
        }

        public override string ToString()
        {
            return StringPrintf("[ SimplexSettings operator: %s octaves: %d ]", op, octaves);
        }

        // SimplexSettings Public Methods: the reading of the parameters
        public static SimplexSettings Read(SimplexOperator op, Transform renderFromTexture, TextureParameterDictionary parameters, FileLoc loc)
        {
            // The coordinates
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

            // The field that the sum is of
            int defaultDimensions = space == SimplexFrame.Space.UV ? 2 : 3;
            int dimensions = parameters.GetOneInt("dimensions", defaultDimensions);
            if (dimensions < 1 || dimensions > 4)
            {
                ErrorExit(loc, "\"dimensions\" is 1 to 4.");
            }
            bool uses2Or3 = op == SimplexOperator.ImprovedQuilezFBm || op == SimplexOperator.Curl;
            if (uses2Or3 && dimensions != 2 && dimensions != 3)
            {
                ErrorExit(loc, "\"dimensions\" of this texture is 2 or 3.");
            }
            if (op == SimplexOperator.QuilezMatrixFBm)
            {
                dimensions = 2;
            }
            FloatTexture child = parameters.GetFloatTextureOrNull("tex");
            SimplexField field;
            if (child != null)
            {
                if (parameters.GetOneString("noise", "") != "")
                {
                    ErrorExit(loc, "\"noise\" and \"tex\" are both given: a sum is of one of them.");
                }
                field = new SimplexTextureField(child, frame);
                dimensions = Math.Min(dimensions, field.Dimensions);
            }
            else
            {
                bool derivativeKind = op == SimplexOperator.ImprovedQuilezFBm || op == SimplexOperator.QuilezMatrixFBm || op == SimplexOperator.Curl ||
                                      op == SimplexOperator.SwissTurbulence || op == SimplexOperator.JordanTurbulence;
                string defaultName = op == SimplexOperator.Alligator ? "alligator" : (derivativeKind ? "dnoise" : "noise");
                if (op == SimplexOperator.FBm && parameters.GetOneString("output", "value") != "value")
                {
                    defaultName = "dnoise";
                }
                string kindName = parameters.GetOneString("noise", defaultName);
                if (kindName == "alligator")
                {
                    if (dimensions != 3)
                    {
                        ErrorExit(loc, "The alligator noise is of 3 dimensions.");
                    }
                    field = new SimplexAlligatorField();
                }
                else if (kindName == "jonchier")
                {
                    string metricName = parameters.GetOneString("metric", "");
                    if (metricName == "" && parameters.GetOneFloat("smoothness", 0f) > 0f)
                    {
                        metricName = "euclidean";
                    }
                    if (metricName == "")
                    {
                        field = new SimplexCellularField(dimensions < 2 ? 2 : dimensions, parameters.GetOneBool("multilevel", false));
                    }
                    else
                    {
                        CellularNoise.CellularMetricKind kind = CellularNoise.CellularMetricKind.Euclidean;
                        float exponent = parameters.GetOneFloat("exponent", 0.5f);
                        if (metricName == "euclidean" || metricName == "linear")
                        {
                            kind = CellularNoise.CellularMetricKind.Euclidean;
                        }
                        else if (metricName == "squared" || metricName == "square")
                        {
                            kind = CellularNoise.CellularMetricKind.SquaredEuclidean;
                        }
                        else if (metricName == "manhattan")
                        {
                            kind = CellularNoise.CellularMetricKind.Manhattan;
                        }
                        else if (metricName == "chebychev")
                        {
                            kind = CellularNoise.CellularMetricKind.Chebychev;
                        }
                        else if (metricName == "minkowski" || metricName == "minkowskihalf" || metricName == "minkowskifour")
                        {
                            kind = CellularNoise.CellularMetricKind.Minkowski;
                            exponent = metricName == "minkowskihalf" ? 0.5f : (metricName == "minkowskifour" ? 4f : exponent);
                            if (exponent <= 0f)
                            {
                                ErrorExit(loc, "\"exponent\" of the Minkowski metric is above 0.");
                            }
                        }
                        else
                        {
                            ErrorExit(loc, StringPrintf("\"metric\": unknown value \"%s\" (euclidean, squared, manhattan, chebychev, minkowski, minkowskihalf, minkowskifour).", metricName));
                        }
                        field = new SimplexCellularField(dimensions < 2 ? 2 : dimensions, parameters.GetOneBool("multilevel", false), new CellularNoise.CellularMetric(kind, exponent),
                                                         Math.Clamp(parameters.GetOneFloat("smoothness", 0f) / 2f, 0f, 0.5f));
                    }
                    dimensions = Math.Max(dimensions, 2);
                }
                else if (kindName == "tileablesimplex" || kindName == "tileablesimplexb")
                {
                    if (dimensions != 2 && dimensions != 3)
                    {
                        ErrorExit(loc, "The tiling simplex noises are of 2 or 3 dimensions.");
                    }
                    SimplexPoint periods = new SimplexPoint(parameters.GetOneFloat("periodx", 0f), parameters.GetOneFloat("periody", 0f),
                                                            parameters.GetOneFloat("periodz", 0f), 0f);
                    float tileAngle = parameters.GetOneFloat("angle", 0f);
                    SimplexGradients family = SimplexGradients.Perlin;
                    string familyName = parameters.GetOneString("gradients", "perlin");
                    if (familyName == "table")
                    {
                        family = SimplexGradients.Table;
                    }
                    else if (familyName == "rotated")
                    {
                        family = SimplexGradients.Rotated;
                    }
                    else if (familyName != "perlin")
                    {
                        ErrorExit(loc, StringPrintf("\"gradients\": unknown value \"%s\" (perlin, table, rotated).", familyName));
                    }
                    int tileSeed = parameters.GetOneInt("seed", -1);
                    SimplexNoiseLibrary tileLibrary = tileSeed < 0 ? new SimplexNoiseLibrary() : new SimplexNoiseLibrary((uint)tileSeed);
                    field = new SimplexTileableField(tileLibrary, family, kindName == "tileablesimplexb", dimensions, periods, tileAngle,
                                                     parameters.GetOneBool("half", false), parameters.GetOneBool("fastrotation", false),
                                                     parameters.GetOneBool("perlingrid", false));
                }
                else
                {
                    string[] names = { "noise", "ridged", "dnoise", "flow", "worley", "smoothworley" };
                    SimplexNoiseKind[] kinds = { SimplexNoiseKind.Noise, SimplexNoiseKind.Ridged, SimplexNoiseKind.DNoise, SimplexNoiseKind.Flow, SimplexNoiseKind.Worley,
                                                 SimplexNoiseKind.SmoothWorley };
                    SimplexNoiseKind kind = SimplexNoiseKind.Noise;
                    bool found = false;
                    for (int i = 0; i < names.Length; ++i)
                    {
                        if (names[i] == kindName)
                        {
                            kind = kinds[i];
                            found = true;
                        }
                    }
                    if (!found)
                    {
                        ErrorExit(loc, StringPrintf("\"noise\": unknown value \"%s\" (noise, ridged, dnoise, flow, worley, smoothworley, alligator, jonchier, tileablesimplex, tileablesimplexb).", kindName));
                    }
                    if ((kind == SimplexNoiseKind.Worley || kind == SimplexNoiseKind.SmoothWorley) && dimensions != 2 && dimensions != 3)
                    {
                        ErrorExit(loc, "The Worley noises of the library are of 2 or 3 dimensions.");
                    }
                    if (kind == SimplexNoiseKind.Flow && dimensions != 2 && dimensions != 3)
                    {
                        ErrorExit(loc, "The flow noise of the library is of 2 or 3 dimensions.");
                    }
                    int seed = parameters.GetOneInt("seed", -1);
                    SimplexNoiseLibrary library = seed < 0 ? new SimplexNoiseLibrary() : new SimplexNoiseLibrary((uint)seed);
                    field = new SimplexNoiseField(library, kind, dimensions, parameters.GetOneFloat("angle", 0f), parameters.GetOneFloat("falloff", 3f));
                }
            }

            // The sum
            int octaves = parameters.GetOneInt("octaves", op == SimplexOperator.Alligator ? 8 : 4);
            float lacunarity = parameters.GetOneFloat("lacunarity", 2f);
            float gain = parameters.GetOneFloat("gain", 0.5f);
            float ridgeOffset = parameters.GetOneFloat("ridgeoffset", 1f);
            float[] matrix = { 1.6f, -1.2f, 1.2f, 1.6f };
            List<Float> given = parameters.GetFloatArray("matrix");
            if (given != null && given.Count > 0)
            {
                if (given.Count != 4)
                {
                    ErrorExit(loc, "\"matrix\" is four numbers (the two columns).");
                }
                for (int i = 0; i < 4; ++i)
                {
                    matrix[i] = given[i];
                }
            }
            int component = -1;
            if (op == SimplexOperator.FBm)
            {
                string output = parameters.GetOneString("output", "value");
                string[] outputs = { "value", "dx", "dy", "dz", "dw" };
                bool ok = false;
                for (int i = 0; i < outputs.Length; ++i)
                {
                    if (outputs[i] == output)
                    {
                        component = i - 1;
                        ok = true;
                    }
                }
                if (!ok)
                {
                    ErrorExit(loc, StringPrintf("\"output\": unknown value \"%s\" (value, dx, dy, dz, dw).", output));
                }
                if (component >= field.Dimensions && component >= 0)
                {
                    ErrorExit(loc, "\"output\" is a derivative that the noise does not have (by a coordinate that it does not read).");
                }
            }
            bool length = false;
            bool curlOctaves = false;
            if (op == SimplexOperator.Curl)
            {
                string mode = parameters.GetOneString("mode", "plain");
                if (mode != "plain" && mode != "fbm")
                {
                    ErrorExit(loc, StringPrintf("\"mode\": unknown value \"%s\" (plain or fbm).", mode));
                }
                curlOctaves = mode == "fbm";
                string name = parameters.GetOneString("component", "length");
                if (name == "x")
                {
                    component = 0;
                }
                else if (name == "y")
                {
                    component = 1;
                }
                else if (name == "z")
                {
                    component = 2;
                }
                else if (name == "length")
                {
                    component = 3;
                    length = true;
                }
                else
                {
                    ErrorExit(loc, StringPrintf("\"component\": unknown value \"%s\" (x, y, z, length).", name));
                }
                if (dimensions == 2 && component == 2)
                {
                    ErrorExit(loc, "The curl of 2 dimensions has no z.");
                }
            }
            SimplexTurbulenceParameters turbulence = new SimplexTurbulenceParameters();
            if (op == SimplexOperator.Alligator)
            {
                turbulence.StartFrequency = parameters.GetOneFloat("start_frequency", 1f);
                turbulence.Attenuation = parameters.GetOneFloat("attenuation", 1f);
                List<Float> startOffset = parameters.GetFloatArray("start_offset");
                if (startOffset != null && startOffset.Count > 0)
                {
                    if (startOffset.Count != 3)
                    {
                        ErrorExit(loc, "\"start_offset\" is three numbers.");
                    }
                    turbulence.StartOffsetX = startOffset[0];
                    turbulence.StartOffsetY = startOffset[1];
                    turbulence.StartOffsetZ = startOffset[2];
                }
            }
            if (op == SimplexOperator.SwissTurbulence || op == SimplexOperator.JordanTurbulence)
            {
                turbulence.Warp = parameters.GetOneFloat("warp", 0.15f);
                turbulence.Gain1 = parameters.GetOneFloat("gain1", 0.8f);
                turbulence.Warp0 = parameters.GetOneFloat("warp0", 0.4f);
                turbulence.WarpJordan = parameters.GetOneFloat("warp", 0.35f);
                turbulence.Damp0 = parameters.GetOneFloat("damp0", 1f);
                turbulence.Damp = parameters.GetOneFloat("damp", 0.8f);
                turbulence.DampScale = parameters.GetOneFloat("damp_scale", 1f);
                turbulence.Seed = parameters.GetOneFloat("octaveseed", 0f);
            }
            return new SimplexSettings(op, field, frame, dimensions, octaves, lacunarity, gain, ridgeOffset, matrix, component,
                                       parameters.GetOneBool("corrected", false), curlOctaves, length, parameters.GetOneFloat("scale", 1f),
                                       parameters.GetOneFloat("bias", 0f), turbulence);
        }

        // SimplexSettings Private Members
        private SimplexOperator op;
        private SimplexField field;
        private SimplexFrame frame;
        private int dimensions, octaves, component;
        private float lacunarity, gain, ridgeOffset, scale, bias;
        private float[] matrix;
        private bool corrected, curlOctaves, length;
        private SimplexTurbulenceParameters turbulence;
    }

    // FloatSimplexTexture Definition
    public sealed unsafe class FloatSimplexTexture : FloatTexture
    {
        // FloatSimplexTexture Public Methods
        public FloatSimplexTexture(SimplexSettings settings)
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
            return StringPrintf("[ FloatSimplexTexture settings: %s ]", settings);
        }

        public static FloatSimplexTexture Create(string name, Transform renderFromTexture, TextureParameterDictionary parameters, FileLoc loc)
        {
            return new FloatSimplexTexture(SimplexSettings.Read(Operator(name, loc), renderFromTexture, parameters, loc));
        }

        // The operator that a texture name is of
        public static SimplexOperator Operator(string name, FileLoc loc)
        {
            switch (name)
            {
                case "simplex_noise":
                    return SimplexOperator.Noise;
                case "simplex_fbm":
                    return SimplexOperator.FBm;
                case "simplex_ridgedmf":
                    return SimplexOperator.RidgedMultiFractal;
                case "simplex_iqfbm":
                    return SimplexOperator.ImprovedQuilezFBm;
                case "simplex_iqmatfbm":
                    return SimplexOperator.QuilezMatrixFBm;
                case "simplex_curl":
                    return SimplexOperator.Curl;
                case "simplex_swiss":
                    return SimplexOperator.SwissTurbulence;
                case "simplex_jordan":
                    return SimplexOperator.JordanTurbulence;
                case "simplex_alligator":
                    return SimplexOperator.Alligator;
            }
            ErrorExit(loc, StringPrintf("%s: no such simplex texture.", name));
            return SimplexOperator.Noise;
        }

        // The names that are simplex textures
        public static bool IsSimplexName(string name)
        {
            return name == "simplex_noise" || name == "simplex_fbm" || name == "simplex_ridgedmf" || name == "simplex_iqfbm" || name == "simplex_iqmatfbm" ||
                   name == "simplex_curl" || name == "simplex_swiss" || name == "simplex_jordan" || name == "simplex_alligator";
        }

        private SimplexSettings settings;
        private Float minimum, maximum;
    }

    // SpectrumSimplexCurlTexture Definition
    // The curl as a colour, its three components as the three channels (signed): the "offset" of a distort texture
    public sealed unsafe class SpectrumSimplexCurlTexture : SpectrumRGBTexture
    {
        // SpectrumSimplexCurlTexture Public Methods
        public SpectrumSimplexCurlTexture(SimplexSettings settings, SpectrumType spectrumType) : base(spectrumType)
        {
            this.settings = settings;
            rgbTexture = new CurlRGB(settings);
            settings.Bounds(out Float low, out Float high);
        }

        public override Float MaxValue()
        {
            return pbrt.RGBSpectrumBound(conversionType, RGBColorSpace.sRGB, 1);
        }

        public override string ToString()
        {
            return StringPrintf("[ SpectrumSimplexCurlTexture settings: %s ]", settings);
        }

        public static SpectrumSimplexCurlTexture Create(Transform renderFromTexture, TextureParameterDictionary parameters, SpectrumType spectrumType, FileLoc loc)
        {
            return new SpectrumSimplexCurlTexture(SimplexSettings.Read(SimplexOperator.Curl, renderFromTexture, parameters, loc), spectrumType);
        }

        private SimplexSettings settings;

        private sealed class CurlRGB : RGBTexture
        {
            public CurlRGB(SimplexSettings settings)
            {
                this.settings = settings;
            }

            public override RGB Evaluate(TextureEvalContext ctx)
            {
                return settings.CurlColor(ctx, default, false, null, null);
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
                return settings.CurlColor(ctx, directions, true, dfdu, dfdv);
            }

            public override string ToString()
            {
                return StringPrintf("[ CurlRGB settings: %s ]", settings);
            }

            private SimplexSettings settings;
        }
    }
}
