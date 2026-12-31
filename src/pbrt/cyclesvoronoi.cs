// (not in pbrt-v4) cyclesvoronoi.cs
//
// The Voronoi texture of Blender's Cycles (intern/cycles/kernel/svm/voronoi.h with the hashes of intern/cycles/util/hash.h; Apache-2.0, Blender Foundation;
// the smooth F1 and the distance to edge after Inigo Quilez, MIT), 1D to 4D, with the gradient of every output by the coordinate in closed form.
//
//     features   F1, F2, Smooth F1 (a 5-wide window of cells, with the smoothstep blend and its correction), Distance To Edge, N-Sphere Radius
//     metrics    Euclidean, Manhattan, Chebychev, Minkowski (exponent)
//     fractal    detail, roughness, lacunarity (with the blend of a fractional detail), normalize
//     outputs    distance, colour (the hash of the nearest cell, blended by the smooth feature), position, w, radius
//
// The feature points are the integer lattice plus a hash of each cell (PCG for 2D, 3D, 4D; Jenkins lookup3 of the bits of the float for 1D) per axis, so
// a cell has a point of its own in every coordinate. The hashes are the integers of the original, wrapping as they do.
//
// The gradients. The feature points do not depend on the coordinate; the output moves with it only through the distance to a point, so
//
//     F1, F2          the gradient of the distance to the point that was chosen (the metric's: (x - p) / |x - p| for Euclidean, the signs of the differences for
//                     Manhattan, the sign of the largest difference for Chebychev, the p-norm's gradient for Minkowski); the position and the colour are constant
//     Smooth F1       the recurrence of the blend is differentiated step by step: h = smoothstep( 0.5 + 0.5 ( d_smooth - d ) / s ) with the derivative 6 t ( 1 - t ) of
//                     the smoothstep, the correction s h ( 1 - h ) with its own, and the mixes of the distance, the colour and the position with the product rule
//     Distance to edge   minus the unit vector between the two points that make the edge (the vectors to the points are the points minus the coordinate, so their
//                     difference does not depend on it)
//     N-sphere radius  constant (it depends on the points alone)
//     fractal         each octave at scale_i times the coordinate: scale_i times its gradient, with the amplitudes, the blend of the fractional octave and the
//                     normalisation
//
// Where a point changes (the nearest point of F1 changes at the edge between two cells) the value has a kink and the gradient a jump, as the function does.

using System;
using System.Numerics;

namespace pbrt
{
    using static pbrt;

    // CyclesVoronoiFeature Definition
    public enum CyclesVoronoiFeature
    {
        F1,
        F2,
        SmoothF1,
        DistanceToEdge,
        NSphereRadius
    }

    // CyclesVoronoiMetric Definition
    public enum CyclesVoronoiMetric
    {
        Euclidean,
        Manhattan,
        Chebychev,
        Minkowski
    }

    // CyclesVoronoiOutput Definition
    // What one evaluation gives: the distance, the colour (three channels), the position (the point of the nearest cell, in the coordinates of the function) and
    // the gradient of each by the coordinate (its first Dimensions components)
    public struct CyclesVoronoiOutput
    {
        public float Distance;
        public SimplexPoint DistanceGradient;
        public SimplexPoint Color;
        public SimplexPoint ColorGradientRed, ColorGradientGreen, ColorGradientBlue;
        public SimplexPoint Position;
        public SimplexPoint PositionGradientX, PositionGradientY, PositionGradientZ, PositionGradientW;
        public float Radius;

        public SimplexPoint ColorGradient(int channel)
        {
            return channel == 0 ? ColorGradientRed : (channel == 1 ? ColorGradientGreen : ColorGradientBlue);
        }

        public void SetColorGradient(int channel, SimplexPoint gradient)
        {
            if (channel == 0)
            {
                ColorGradientRed = gradient;
            }
            else if (channel == 1)
            {
                ColorGradientGreen = gradient;
            }
            else
            {
                ColorGradientBlue = gradient;
            }
        }

        public SimplexPoint PositionGradient(int axis)
        {
            return axis == 0 ? PositionGradientX : (axis == 1 ? PositionGradientY : (axis == 2 ? PositionGradientZ : PositionGradientW));
        }

        public void SetPositionGradient(int axis, SimplexPoint gradient)
        {
            if (axis == 0)
            {
                PositionGradientX = gradient;
            }
            else if (axis == 1)
            {
                PositionGradientY = gradient;
            }
            else if (axis == 2)
            {
                PositionGradientZ = gradient;
            }
            else
            {
                PositionGradientW = gradient;
            }
        }
    }

    // CyclesVoronoiParameters Definition
    public sealed class CyclesVoronoiParameters
    {
        // CyclesVoronoiParameters Public Methods
        // (the clamps are the ones of svm_node_tex_voronoi: detail 0 to 15, roughness and randomness 0 to 1, smoothness halved and 0 to 0.5)
        public CyclesVoronoiParameters(int dimensions, CyclesVoronoiFeature feature, CyclesVoronoiMetric metric, float scale, float detail, float roughness,
                                       float lacunarity, float smoothness, float exponent, float randomness, bool normalize)
        {
            Dimensions = dimensions;
            Feature = feature;
            Metric = metric;
            Scale = scale;
            Detail = Math.Clamp(detail, 0f, 15f);
            Roughness = Math.Clamp(roughness, 0f, 1f);
            Lacunarity = lacunarity;
            Smoothness = Math.Clamp(smoothness / 2f, 0f, 0.5f);
            Exponent = exponent;
            Randomness = Math.Clamp(randomness, 0f, 1f);
            Normalize = normalize;
            float a = 0.5f + 0.5f * Randomness;
            if (feature == CyclesVoronoiFeature.DistanceToEdge)
            {
                MaxDistance = a;
            }
            else
            {
                float twice = feature == CyclesVoronoiFeature.F2 ? 2f : 1f;
                SimplexPoint zero = default;
                SimplexPoint corner = new SimplexPoint(a, a, a, a);
                MaxDistance = CyclesVoronoi.PointDistance(dimensions, zero, corner, this, false, out _) * twice;
            }
        }

        public int Dimensions;
        public CyclesVoronoiFeature Feature;
        public CyclesVoronoiMetric Metric;
        public float Scale, Detail, Roughness, Lacunarity, Smoothness, Exponent, Randomness, MaxDistance;
        public bool Normalize;
    }

    // CyclesVoronoi Definition
    public static class CyclesVoronoi
    {
        // The hashes (util/hash.h)

        private const float PcgToFloat = 1f / 2147483648f;
        private const float UintToFloatInclusive = 1f / 4294967296f;

        // [0, 1], from the bits of an unsigned integer
        private static float UintToFloat(uint n)
        {
            return (float)n * UintToFloatInclusive;
        }

        private static uint Rotate(uint x, int k)
        {
            return (x << k) | (x >> (32 - k));
        }

        // The final() of lookup3
        private static void Final(ref uint a, ref uint b, ref uint c)
        {
            unchecked
            {
                c ^= b;
                c -= Rotate(b, 14);
                a ^= c;
                a -= Rotate(c, 11);
                b ^= a;
                b -= Rotate(a, 25);
                c ^= b;
                c -= Rotate(b, 16);
                a ^= c;
                a -= Rotate(c, 4);
                b ^= a;
                b -= Rotate(a, 14);
                c ^= b;
                c -= Rotate(b, 24);
            }
        }

        private static uint HashUint(uint kx)
        {
            unchecked
            {
                uint a, b, c;
                a = b = c = 0xdeadbeef + (1u << 2) + 13;
                a += kx;
                Final(ref a, ref b, ref c);
                return c;
            }
        }

        private static uint HashUint2(uint kx, uint ky)
        {
            unchecked
            {
                uint a, b, c;
                a = b = c = 0xdeadbeef + (2u << 2) + 13;
                b += ky;
                a += kx;
                Final(ref a, ref b, ref c);
                return c;
            }
        }

        private static float HashFloatToFloat(float k)
        {
            return UintToFloat(HashUint(BitConverter.SingleToUInt32Bits(k)));
        }

        private static float HashFloat2ToFloat(float kx, float ky)
        {
            return UintToFloat(HashUint2(BitConverter.SingleToUInt32Bits(kx), BitConverter.SingleToUInt32Bits(ky)));
        }

        // hash_pcg2d_i, hash_pcg3d_i, hash_pcg4d_i: the PCG hashes with signed integers, wrapping
        private static void Pcg2(ref int x, ref int y)
        {
            unchecked
            {
                x = x * 1664525 + 1013904223;
                y = y * 1664525 + 1013904223;
                x += y * 1664525;
                y += x * 1664525;
                x ^= x >> 16;
                y ^= y >> 16;
                x += y * 1664525;
                y += x * 1664525;
                x &= 0x7FFFFFFF;
                y &= 0x7FFFFFFF;
            }
        }

        private static void Pcg3(ref int x, ref int y, ref int z)
        {
            unchecked
            {
                x = x * 1664525 + 1013904223;
                y = y * 1664525 + 1013904223;
                z = z * 1664525 + 1013904223;
                x += y * z;
                y += z * x;
                z += x * y;
                x ^= x >> 16;
                y ^= y >> 16;
                z ^= z >> 16;
                x += y * z;
                y += z * x;
                z += x * y;
                x &= 0x7FFFFFFF;
                y &= 0x7FFFFFFF;
                z &= 0x7FFFFFFF;
            }
        }

        private static void Pcg4(ref int x, ref int y, ref int z, ref int w)
        {
            unchecked
            {
                x = x * 1664525 + 1013904223;
                y = y * 1664525 + 1013904223;
                z = z * 1664525 + 1013904223;
                w = w * 1664525 + 1013904223;
                x += y * w;
                y += z * x;
                z += x * y;
                w += y * z;
                x ^= x >> 16;
                y ^= y >> 16;
                z ^= z >> 16;
                w ^= w >> 16;
                x += y * w;
                y += z * x;
                z += x * y;
                w += y * z;
                x &= 0x7FFFFFFF;
                y &= 0x7FFFFFFF;
                z &= 0x7FFFFFFF;
                w &= 0x7FFFFFFF;
            }
        }

        // The jitter of a cell (in [0, 1] per axis) and the colour of a cell. The cell is its floor (a float in 1D, which hashes its bits) and an integer offset.
        private static SimplexPoint CellJitter(int dimensions, SimplexPoint cell, Span<int> offset)
        {
            unchecked
            {
                if (dimensions == 1)
                {
                    return new SimplexPoint(HashFloatToFloat(cell.x + offset[0]), 0f, 0f, 0f);
                }
                int x = (int)cell.x + offset[0];
                int y = (int)cell.y + offset[1];
                if (dimensions == 2)
                {
                    Pcg2(ref x, ref y);
                    return new SimplexPoint(x * PcgToFloat, y * PcgToFloat, 0f, 0f);
                }
                int z = (int)cell.z + offset[2];
                if (dimensions == 3)
                {
                    Pcg3(ref x, ref y, ref z);
                    return new SimplexPoint(x * PcgToFloat, y * PcgToFloat, z * PcgToFloat, 0f);
                }
                int w = (int)cell.w + offset[3];
                Pcg4(ref x, ref y, ref z, ref w);
                return new SimplexPoint(x * PcgToFloat, y * PcgToFloat, z * PcgToFloat, w * PcgToFloat);
            }
        }

        private static SimplexPoint CellColor(int dimensions, SimplexPoint cell, Span<int> offset)
        {
            unchecked
            {
                if (dimensions == 1)
                {
                    float k = cell.x + offset[0];
                    return new SimplexPoint(HashFloatToFloat(k), HashFloat2ToFloat(k, 1f), HashFloat2ToFloat(k, 2f), 0f);
                }
                int x = (int)cell.x + offset[0];
                int y = (int)cell.y + offset[1];
                if (dimensions == 2 || dimensions == 3)
                {
                    int z = dimensions == 3 ? (int)cell.z + offset[2] : 0;
                    Pcg3(ref x, ref y, ref z);
                    return new SimplexPoint(x * PcgToFloat, y * PcgToFloat, z * PcgToFloat, 0f);
                }
                int zz = (int)cell.z + offset[2];
                int w = (int)cell.w + offset[3];
                Pcg4(ref x, ref y, ref zz, ref w);
                return new SimplexPoint(x * PcgToFloat, y * PcgToFloat, zz * PcgToFloat, 0f);
            }
        }

        // The distances (voronoi_distance) between a feature point a and the local position b, and the gradient of it by b. The 1D one is the absolute difference.
        public static float PointDistance(int dimensions, SimplexPoint a, SimplexPoint b, CyclesVoronoiParameters parameters, bool wantGradient,
                                          out SimplexPoint gradient)
        {
            gradient = default;
            if (dimensions == 1)
            {
                float difference = b.x - a.x;
                if (wantGradient)
                {
                    gradient.x = difference > 0f ? 1f : (difference < 0f ? -1f : 0f);
                }
                return MathF.Abs(difference);
            }
            switch (parameters.Metric)
            {
                case CyclesVoronoiMetric.Euclidean:
                    {
                        float sum = 0f;
                        for (int axis = 0; axis < dimensions; ++axis)
                        {
                            float difference = b[axis] - a[axis];
                            sum += difference * difference;
                        }
                        float distance = MathF.Sqrt(sum);
                        if (wantGradient && distance > 0f)
                        {
                            for (int axis = 0; axis < dimensions; ++axis)
                            {
                                gradient[axis] = (b[axis] - a[axis]) / distance;
                            }
                        }
                        return distance;
                    }
                case CyclesVoronoiMetric.Manhattan:
                    {
                        float sum = 0f;
                        for (int axis = 0; axis < dimensions; ++axis)
                        {
                            float difference = b[axis] - a[axis];
                            sum += MathF.Abs(difference);
                            gradient[axis] = difference > 0f ? 1f : (difference < 0f ? -1f : 0f);
                        }
                        return sum;
                    }
                case CyclesVoronoiMetric.Chebychev:
                    {
                        float largest = 0f;
                        int largestAxis = 0;
                        for (int axis = 0; axis < dimensions; ++axis)
                        {
                            float magnitude = MathF.Abs(b[axis] - a[axis]);
                            if (axis == 0 || magnitude > largest)
                            {
                                largest = magnitude;
                                largestAxis = axis;
                            }
                        }
                        float difference = b[largestAxis] - a[largestAxis];
                        gradient[largestAxis] = difference > 0f ? 1f : (difference < 0f ? -1f : 0f);
                        return largest;
                    }
                default:
                    {
                        float exponent = parameters.Exponent;
                        float sum = 0f;
                        for (int axis = 0; axis < dimensions; ++axis)
                        {
                            sum += MathF.Pow(MathF.Abs(b[axis] - a[axis]), exponent);
                        }
                        float distance = MathF.Pow(sum, 1f / exponent);
                        if (wantGradient && sum > 0f)
                        {
                            float common = MathF.Pow(sum, 1f / exponent - 1f);
                            for (int axis = 0; axis < dimensions; ++axis)
                            {
                                float difference = b[axis] - a[axis];
                                float magnitude = MathF.Abs(difference);
                                if (magnitude > 0f)
                                {
                                    gradient[axis] = (difference > 0f ? 1f : -1f) * MathF.Pow(magnitude, exponent - 1f) * common;
                                }
                            }
                        }
                        return distance;
                    }
            }
        }

        // voronoi_distance_bound: a cheaper function that orders the distances as they are ordered
        private static float DistanceBound(int dimensions, SimplexPoint a, SimplexPoint b, CyclesVoronoiParameters parameters)
        {
            if (dimensions == 1)
            {
                return MathF.Abs(b.x - a.x);
            }
            switch (parameters.Metric)
            {
                case CyclesVoronoiMetric.Euclidean:
                    {
                        float sum = 0f;
                        for (int axis = 0; axis < dimensions; ++axis)
                        {
                            float difference = b[axis] - a[axis];
                            sum += difference * difference;
                        }
                        return sum;
                    }
                case CyclesVoronoiMetric.Manhattan:
                    {
                        float sum = 0f;
                        for (int axis = 0; axis < dimensions; ++axis)
                        {
                            sum += MathF.Abs(b[axis] - a[axis]);
                        }
                        return sum;
                    }
                case CyclesVoronoiMetric.Chebychev:
                    {
                        float largest = 0f;
                        for (int axis = 0; axis < dimensions; ++axis)
                        {
                            largest = Math.Max(largest, MathF.Abs(b[axis] - a[axis]));
                        }
                        return largest;
                    }
                default:
                    {
                        float sum = 0f;
                        for (int axis = 0; axis < dimensions; ++axis)
                        {
                            sum += MathF.Pow(MathF.Abs(b[axis] - a[axis]), parameters.Exponent);
                        }
                        return sum;
                    }
            }
        }

        // The offset of the index-th cell of a window of the given width, in the order of the loops of the original (x fastest)
        private static void WindowOffset(int dimensions, int width, int radius, int index, Span<int> offset)
        {
            offset[0] = offset[1] = offset[2] = offset[3] = 0;
            for (int axis = 0; axis < dimensions; ++axis)
            {
                offset[axis] = index % width - radius;
                index /= width;
            }
        }

        private static int WindowCount(int dimensions, int width)
        {
            int count = 1;
            for (int axis = 0; axis < dimensions; ++axis)
            {
                count *= width;
            }
            return count;
        }

        // The point of a cell, in the coordinates of the local position: the integer offset plus the jitter times the randomness
        private static SimplexPoint CellPoint(int dimensions, SimplexPoint cell, Span<int> offset, CyclesVoronoiParameters parameters)
        {
            SimplexPoint jitter = CellJitter(dimensions, cell, offset);
            SimplexPoint point = default;
            for (int axis = 0; axis < dimensions; ++axis)
            {
                point[axis] = offset[axis] + jitter[axis] * parameters.Randomness;
            }
            return point;
        }

        // The floor of the coordinate and the position in the cell
        private static void Split(int dimensions, SimplexPoint coordinate, out SimplexPoint cell, out SimplexPoint local)
        {
            cell = default;
            local = default;
            for (int axis = 0; axis < dimensions; ++axis)
            {
                cell[axis] = MathF.Floor(coordinate[axis]);
                local[axis] = coordinate[axis] - cell[axis];
            }
        }

        // voronoi_f1
        public static CyclesVoronoiOutput F1(CyclesVoronoiParameters parameters, SimplexPoint coordinate, bool wantGradient)
        {
            int dimensions = parameters.Dimensions;
            Split(dimensions, coordinate, out SimplexPoint cell, out SimplexPoint local);
            Span<int> offset = stackalloc int[4];
            Span<int> targetOffset = stackalloc int[4];
            float minimum = float.MaxValue;
            SimplexPoint targetPosition = default;
            int count = WindowCount(dimensions, 3);
            for (int index = 0; index < count; ++index)
            {
                WindowOffset(dimensions, 3, 1, index, offset);
                SimplexPoint point = CellPoint(dimensions, cell, offset, parameters);
                float bound = DistanceBound(dimensions, point, local, parameters);
                if (bound < minimum)
                {
                    offset.CopyTo(targetOffset);
                    minimum = bound;
                    targetPosition = point;
                }
            }
            CyclesVoronoiOutput output = default;
            output.Distance = PointDistance(dimensions, targetPosition, local, parameters, wantGradient, out output.DistanceGradient);
            output.Color = CellColor(dimensions, cell, targetOffset);
            output.Position = targetPosition + cell;
            return output;
        }

        // voronoi_f2
        public static CyclesVoronoiOutput F2(CyclesVoronoiParameters parameters, SimplexPoint coordinate, bool wantGradient)
        {
            int dimensions = parameters.Dimensions;
            Split(dimensions, coordinate, out SimplexPoint cell, out SimplexPoint local);
            Span<int> offset = stackalloc int[4];
            Span<int> offsetF1 = stackalloc int[4];
            Span<int> offsetF2 = stackalloc int[4];
            float distanceF1 = float.MaxValue, distanceF2 = float.MaxValue;
            SimplexPoint positionF1 = default, positionF2 = default, gradientF1 = default, gradientF2 = default;
            int count = WindowCount(dimensions, 3);
            for (int index = 0; index < count; ++index)
            {
                WindowOffset(dimensions, 3, 1, index, offset);
                SimplexPoint point = CellPoint(dimensions, cell, offset, parameters);
                float distance = PointDistance(dimensions, point, local, parameters, wantGradient, out SimplexPoint gradient);
                if (distance < distanceF1)
                {
                    distanceF2 = distanceF1;
                    distanceF1 = distance;
                    offsetF1.CopyTo(offsetF2);
                    offset.CopyTo(offsetF1);
                    positionF2 = positionF1;
                    positionF1 = point;
                    gradientF2 = gradientF1;
                    gradientF1 = gradient;
                }
                else if (distance < distanceF2)
                {
                    distanceF2 = distance;
                    offset.CopyTo(offsetF2);
                    positionF2 = point;
                    gradientF2 = gradient;
                }
            }
            CyclesVoronoiOutput output = default;
            output.Distance = distanceF2;
            output.DistanceGradient = gradientF2;
            output.Color = CellColor(dimensions, cell, offsetF2);
            output.Position = positionF2 + cell;
            return output;
        }

        private static float SmoothStep(float x)
        {
            if (x < 0f)
            {
                return 0f;
            }
            if (x >= 1f)
            {
                return 1f;
            }
            return (3f - 2f * x) * (x * x);
        }

        // voronoi_smooth_f1: the recurrence of the original with the derivative of each step
        public static CyclesVoronoiOutput SmoothF1(CyclesVoronoiParameters parameters, SimplexPoint coordinate, bool wantGradient)
        {
            int dimensions = parameters.Dimensions;
            Split(dimensions, coordinate, out SimplexPoint cell, out SimplexPoint local);
            Span<int> offset = stackalloc int[4];
            float smoothness = parameters.Smoothness;
            float smoothDistance = 0f;
            SimplexPoint smoothDistanceGradient = default;
            SimplexPoint smoothColor = default, smoothPosition = default;
            SimplexPoint colorGradientRed = default, colorGradientGreen = default, colorGradientBlue = default;
            SimplexPoint positionGradientX = default, positionGradientY = default, positionGradientZ = default, positionGradientW = default;
            float h = -1f;
            int count = WindowCount(dimensions, 5);
            for (int index = 0; index < count; ++index)
            {
                WindowOffset(dimensions, 5, 2, index, offset);
                SimplexPoint point = CellPoint(dimensions, cell, offset, parameters);
                float distance = PointDistance(dimensions, point, local, parameters, wantGradient, out SimplexPoint distanceGradient);
                float t = 0f;
                float derivativeOfH = 0f;
                SimplexPoint hGradient = default;
                if (h == -1f)
                {
                    h = 1f;
                }
                else
                {
                    t = 0.5f + 0.5f * (smoothDistance - distance) / smoothness;
                    h = SmoothStep(t);
                    if (wantGradient && t > 0f && t < 1f)
                    {
                        derivativeOfH = 6f * t * (1f - t);
                        hGradient = (smoothDistanceGradient - distanceGradient) * (0.5f / smoothness * derivativeOfH);
                    }
                }
                float correction = smoothness * h * (1f - h);
                SimplexPoint correctionGradient = hGradient * (smoothness * (1f - 2f * h));
                float previousDistance = smoothDistance;
                float newDistance = previousDistance + h * (distance - previousDistance) - correction;
                SimplexPoint cellColor = CellColor(dimensions, cell, offset);
                float colorCorrection = correction / (1f + 3f * smoothness);
                SimplexPoint colorCorrectionGradient = correctionGradient * (1f / (1f + 3f * smoothness));
                if (wantGradient)
                {
                    smoothDistanceGradient = smoothDistanceGradient * (1f - h) + distanceGradient * h + hGradient * (distance - previousDistance) - correctionGradient;
                    for (int channel = 0; channel < 3; ++channel)
                    {
                        SimplexPoint gradient = channel == 0 ? colorGradientRed : (channel == 1 ? colorGradientGreen : colorGradientBlue);
                        gradient = gradient * (1f - h) + hGradient * (cellColor[channel] - smoothColor[channel]) - colorCorrectionGradient;
                        if (channel == 0)
                        {
                            colorGradientRed = gradient;
                        }
                        else if (channel == 1)
                        {
                            colorGradientGreen = gradient;
                        }
                        else
                        {
                            colorGradientBlue = gradient;
                        }
                    }
                    for (int axis = 0; axis < dimensions; ++axis)
                    {
                        SimplexPoint gradient = axis == 0 ? positionGradientX : (axis == 1 ? positionGradientY : (axis == 2 ? positionGradientZ : positionGradientW));
                        gradient = gradient * (1f - h) + hGradient * (point[axis] - smoothPosition[axis]) - colorCorrectionGradient;
                        if (axis == 0)
                        {
                            positionGradientX = gradient;
                        }
                        else if (axis == 1)
                        {
                            positionGradientY = gradient;
                        }
                        else if (axis == 2)
                        {
                            positionGradientZ = gradient;
                        }
                        else
                        {
                            positionGradientW = gradient;
                        }
                    }
                }
                smoothDistance = newDistance;
                for (int channel = 0; channel < 3; ++channel)
                {
                    smoothColor[channel] = smoothColor[channel] + h * (cellColor[channel] - smoothColor[channel]) - colorCorrection;
                }
                for (int axis = 0; axis < dimensions; ++axis)
                {
                    smoothPosition[axis] = smoothPosition[axis] + h * (point[axis] - smoothPosition[axis]) - colorCorrection;
                }
            }
            CyclesVoronoiOutput output = default;
            output.Distance = smoothDistance;
            output.DistanceGradient = smoothDistanceGradient;
            output.Color = smoothColor;
            output.ColorGradientRed = colorGradientRed;
            output.ColorGradientGreen = colorGradientGreen;
            output.ColorGradientBlue = colorGradientBlue;
            output.Position = cell + smoothPosition;
            output.PositionGradientX = positionGradientX;
            output.PositionGradientY = positionGradientY;
            output.PositionGradientZ = positionGradientZ;
            output.PositionGradientW = positionGradientW;
            return output;
        }

        // voronoi_distance_to_edge
        public static float DistanceToEdge(CyclesVoronoiParameters parameters, SimplexPoint coordinate, bool wantGradient, out SimplexPoint gradient)
        {
            int dimensions = parameters.Dimensions;
            gradient = default;
            Split(dimensions, coordinate, out SimplexPoint cell, out SimplexPoint local);
            Span<int> offset = stackalloc int[4];
            if (dimensions == 1)
            {
                offset[0] = 0;
                float middle = CellJitter(1, cell, offset).x * parameters.Randomness;
                offset[0] = -1;
                float left = -1f + CellJitter(1, cell, offset).x * parameters.Randomness;
                offset[0] = 1;
                float right = 1f + CellJitter(1, cell, offset).x * parameters.Randomness;
                float toLeft = (middle + left) / 2f - local.x;
                float toRight = (middle + right) / 2f - local.x;
                float distanceLeft = MathF.Abs(toLeft);
                float distanceRight = MathF.Abs(toRight);
                // (d | m - x | / dx = -sign( m - x ))
                float slopeLeft = toLeft > 0f ? -1f : (toLeft < 0f ? 1f : 0f);
                float slopeRight = toRight > 0f ? -1f : (toRight < 0f ? 1f : 0f);
                if (distanceRight < distanceLeft)
                {
                    gradient.x = slopeRight;
                    return distanceRight;
                }
                gradient.x = slopeLeft;
                return distanceLeft;
            }
            int count = WindowCount(dimensions, 3);
            SimplexPoint vectorToClosest = default;
            float minimum = float.MaxValue;
            for (int index = 0; index < count; ++index)
            {
                WindowOffset(dimensions, 3, 1, index, offset);
                SimplexPoint vector = CellPoint(dimensions, cell, offset, parameters) - local;
                float distance = vector.Dot(vector);
                if (distance < minimum)
                {
                    minimum = distance;
                    vectorToClosest = vector;
                }
            }
            minimum = float.MaxValue;
            for (int index = 0; index < count; ++index)
            {
                WindowOffset(dimensions, 3, 1, index, offset);
                SimplexPoint vector = CellPoint(dimensions, cell, offset, parameters) - local;
                SimplexPoint perpendicular = vector - vectorToClosest;
                float length = perpendicular.Dot(perpendicular);
                if (length > 0.0001f)
                {
                    SimplexPoint direction = perpendicular * (1f / MathF.Sqrt(length));
                    float distance = ((vectorToClosest + vector) * 0.5f).Dot(direction);
                    if (distance < minimum)
                    {
                        minimum = distance;
                        // (the vectors are the points minus the position: their sum moves by minus the position, their difference not at all)
                        gradient = direction * -1f;
                    }
                }
            }
            return minimum;
        }

        // voronoi_n_sphere_radius: it depends on the feature points only, so it is constant between the changes of the cells that it is made of
        public static float NSphereRadius(CyclesVoronoiParameters parameters, SimplexPoint coordinate)
        {
            int dimensions = parameters.Dimensions;
            Split(dimensions, coordinate, out SimplexPoint cell, out SimplexPoint local);
            Span<int> offset = stackalloc int[4];
            Span<int> closestOffset = stackalloc int[4];
            Span<int> shifted = stackalloc int[4];
            SimplexPoint closestPoint = default;
            float minimum = float.MaxValue;
            int count = WindowCount(dimensions, 3);
            for (int index = 0; index < count; ++index)
            {
                WindowOffset(dimensions, 3, 1, index, offset);
                SimplexPoint point = CellPoint(dimensions, cell, offset, parameters);
                SimplexPoint difference = point - local;
                float distance = dimensions == 1 ? MathF.Abs(difference.x) : difference.Dot(difference);
                if (distance < minimum)
                {
                    minimum = distance;
                    closestPoint = point;
                    offset.CopyTo(closestOffset);
                }
            }
            minimum = float.MaxValue;
            SimplexPoint closestToClosest = default;
            for (int index = 0; index < count; ++index)
            {
                WindowOffset(dimensions, 3, 1, index, offset);
                bool zero = true;
                for (int axis = 0; axis < dimensions; ++axis)
                {
                    if (offset[axis] != 0)
                    {
                        zero = false;
                    }
                }
                if (zero)
                {
                    continue;
                }
                for (int axis = 0; axis < 4; ++axis)
                {
                    shifted[axis] = offset[axis] + closestOffset[axis];
                }
                SimplexPoint point = CellPoint(dimensions, cell, shifted, parameters);
                SimplexPoint difference = closestPoint - point;
                float distance = dimensions == 1 ? MathF.Abs(difference.x) : difference.Dot(difference);
                if (distance < minimum)
                {
                    minimum = distance;
                    closestToClosest = point;
                }
            }
            SimplexPoint between = closestToClosest - closestPoint;
            return MathF.Sqrt(between.Dot(between)) / 2f;
        }

        // The octave of the feature of the parameters
        private static CyclesVoronoiOutput Octave(CyclesVoronoiParameters parameters, SimplexPoint coordinate, bool wantGradient)
        {
            if (parameters.Feature == CyclesVoronoiFeature.F2)
            {
                return F2(parameters, coordinate, wantGradient);
            }
            if (parameters.Feature == CyclesVoronoiFeature.SmoothF1 && parameters.Smoothness != 0f)
            {
                return SmoothF1(parameters, coordinate, wantGradient);
            }
            return F1(parameters, coordinate, wantGradient);
        }

        // fractal_voronoi_x_fx: the coordinate is the one of the function, times the scale of the parameters. The gradients are by the coordinate before the scale.
        public static CyclesVoronoiOutput Fractal(CyclesVoronoiParameters parameters, SimplexPoint coordinate, bool wantGradient)
        {
            int dimensions = parameters.Dimensions;
            SimplexPoint scaled = coordinate * parameters.Scale;
            float amplitude = 1f;
            float maxAmplitude = 0f;
            float scale = 1f;
            CyclesVoronoiOutput output = default;
            bool zeroInput = parameters.Detail == 0f || parameters.Roughness == 0f;
            int octaves = (int)MathF.Ceiling(parameters.Detail);
            for (int i = 0; i <= octaves; ++i)
            {
                CyclesVoronoiOutput octave = Octave(parameters, scaled * scale, wantGradient);
                if (zeroInput)
                {
                    maxAmplitude = 1f;
                    output = octave;
                    break;
                }
                if (i <= parameters.Detail)
                {
                    maxAmplitude += amplitude;
                    output.Distance += octave.Distance * amplitude;
                    output.DistanceGradient = output.DistanceGradient + octave.DistanceGradient * (amplitude * scale);
                    output.Color = output.Color + octave.Color * amplitude;
                    for (int channel = 0; channel < 3; ++channel)
                    {
                        output.SetColorGradient(channel, output.ColorGradient(channel) + octave.ColorGradient(channel) * (amplitude * scale));
                    }
                    for (int axis = 0; axis < dimensions; ++axis)
                    {
                        // position = mix( position, octave position / scale, amplitude )
                        output.Position[axis] = output.Position[axis] + amplitude * (octave.Position[axis] / scale - output.Position[axis]);
                        output.SetPositionGradient(axis, output.PositionGradient(axis) * (1f - amplitude) + octave.PositionGradient(axis) * amplitude);
                    }
                    scale *= parameters.Lacunarity;
                    amplitude *= parameters.Roughness;
                }
                else
                {
                    float remainder = parameters.Detail - MathF.Floor(parameters.Detail);
                    if (remainder != 0f)
                    {
                        maxAmplitude = maxAmplitude + remainder * amplitude;
                        output.Distance += remainder * octave.Distance * amplitude;
                        output.DistanceGradient = output.DistanceGradient + octave.DistanceGradient * (remainder * amplitude * scale);
                        output.Color = output.Color + octave.Color * (remainder * amplitude);
                        for (int channel = 0; channel < 3; ++channel)
                        {
                            output.SetColorGradient(channel, output.ColorGradient(channel) + octave.ColorGradient(channel) * (remainder * amplitude * scale));
                        }
                        for (int axis = 0; axis < dimensions; ++axis)
                        {
                            float mixed = output.Position[axis] + amplitude * (octave.Position[axis] / scale - output.Position[axis]);
                            output.Position[axis] = output.Position[axis] + remainder * (mixed - output.Position[axis]);
                            output.SetPositionGradient(axis, output.PositionGradient(axis) + (octave.PositionGradient(axis) - output.PositionGradient(axis)) * (remainder * amplitude));
                        }
                    }
                }
            }
            // The gradients so far are by the scaled coordinate: by the coordinate, they are the scale times (the position is divided by it, which cancels)
            float coordinateScale = parameters.Scale;
            output.DistanceGradient = output.DistanceGradient * coordinateScale;
            for (int channel = 0; channel < 3; ++channel)
            {
                output.SetColorGradient(channel, output.ColorGradient(channel) * coordinateScale);
            }
            if (parameters.Normalize)
            {
                float divisor = maxAmplitude * parameters.MaxDistance;
                output.Distance /= divisor;
                output.DistanceGradient = output.DistanceGradient * (1f / divisor);
                output.Color = output.Color * (1f / maxAmplitude);
                for (int channel = 0; channel < 3; ++channel)
                {
                    output.SetColorGradient(channel, output.ColorGradient(channel) * (1f / maxAmplitude));
                }
            }
            // safe_divide( position, scale )
            for (int axis = 0; axis < dimensions; ++axis)
            {
                if (parameters.Scale != 0f)
                {
                    output.Position[axis] = output.Position[axis] / parameters.Scale;
                }
                else
                {
                    output.Position[axis] = 0f;
                    output.SetPositionGradient(axis, default);
                }
            }
            if (dimensions == 1)
            {
                // the position of the 1D function is its w (voronoi_position( float ) is ( 0, 0, 0, coord ))
                output.Position = new SimplexPoint(0f, 0f, 0f, output.Position.x);
                output.PositionGradientW = output.PositionGradientX;
                output.PositionGradientX = default;
            }
            return output;
        }

        // fractal_voronoi_distance_to_edge: the distance and its gradient by the coordinate before the scale
        public static float FractalDistanceToEdge(CyclesVoronoiParameters parameters, SimplexPoint coordinate, bool wantGradient, out SimplexPoint gradient)
        {
            SimplexPoint scaled = coordinate * parameters.Scale;
            float amplitude = 1f;
            float maxAmplitude = parameters.MaxDistance;
            float scale = 1f;
            float distance = 8f;
            gradient = default;
            bool zeroInput = parameters.Detail == 0f || parameters.Roughness == 0f;
            int octaves = (int)MathF.Ceiling(parameters.Detail);
            for (int i = 0; i <= octaves; ++i)
            {
                float octaveDistance = DistanceToEdge(parameters, scaled * scale, wantGradient, out SimplexPoint octaveGradient);
                if (zeroInput)
                {
                    distance = octaveDistance;
                    gradient = octaveGradient;
                    // (scale is 1 here)
                    break;
                }
                if (i <= parameters.Detail)
                {
                    maxAmplitude = maxAmplitude + amplitude * (parameters.MaxDistance / scale - maxAmplitude);
                    // min( distance, octave / scale ), with its gradient by the scaled coordinate: the gradient of octave / scale is the gradient of the octave by its own
                    float scaledOctave = octaveDistance / scale;
                    float minimum = scaledOctave < distance ? scaledOctave : distance;
                    SimplexPoint minimumGradient = scaledOctave < distance ? octaveGradient : gradient;
                    distance = distance + amplitude * (minimum - distance);
                    gradient = gradient * (1f - amplitude) + minimumGradient * amplitude;
                    scale *= parameters.Lacunarity;
                    amplitude *= parameters.Roughness;
                }
                else
                {
                    float remainder = parameters.Detail - MathF.Floor(parameters.Detail);
                    if (remainder != 0f)
                    {
                        float lerpAmplitude = maxAmplitude + amplitude * (parameters.MaxDistance / scale - maxAmplitude);
                        maxAmplitude = maxAmplitude + remainder * (lerpAmplitude - maxAmplitude);
                        float scaledOctave = octaveDistance / scale;
                        float minimum = scaledOctave < distance ? scaledOctave : distance;
                        SimplexPoint minimumGradient = scaledOctave < distance ? octaveGradient : gradient;
                        float lerpDistance = distance + amplitude * (minimum - distance);
                        SimplexPoint lerpGradient = gradient * (1f - amplitude) + minimumGradient * amplitude;
                        // distance = mix( distance, min( distance, lerp_distance ), remainder )
                        float minimumLerp = lerpDistance < distance ? lerpDistance : distance;
                        SimplexPoint minimumLerpGradient = lerpDistance < distance ? lerpGradient : gradient;
                        distance = distance + remainder * (minimumLerp - distance);
                        gradient = gradient * (1f - remainder) + minimumLerpGradient * remainder;
                    }
                }
            }
            gradient = gradient * parameters.Scale;
            if (parameters.Normalize)
            {
                distance /= maxAmplitude;
                gradient = gradient * (1f / maxAmplitude);
            }
            return distance;
        }

        // The sum of the amplitudes of the octaves, and the one that the distance to edge is divided by (neither depends on the coordinate)
        public static float MaxAmplitude(CyclesVoronoiParameters parameters)
        {
            float amplitude = 1f;
            float scale = 1f;
            bool zeroInput = parameters.Detail == 0f || parameters.Roughness == 0f;
            int octaves = (int)MathF.Ceiling(parameters.Detail);
            float maxAmplitude = parameters.Feature == CyclesVoronoiFeature.DistanceToEdge ? parameters.MaxDistance : 0f;
            bool edge = parameters.Feature == CyclesVoronoiFeature.DistanceToEdge;
            for (int i = 0; i <= octaves; ++i)
            {
                if (zeroInput)
                {
                    return edge ? parameters.MaxDistance : 1f;
                }
                if (i <= parameters.Detail)
                {
                    maxAmplitude = edge ? maxAmplitude + amplitude * (parameters.MaxDistance / scale - maxAmplitude) : maxAmplitude + amplitude;
                    scale *= parameters.Lacunarity;
                    amplitude *= parameters.Roughness;
                }
                else
                {
                    float remainder = parameters.Detail - MathF.Floor(parameters.Detail);
                    if (remainder != 0f)
                    {
                        if (edge)
                        {
                            float lerpAmplitude = maxAmplitude + amplitude * (parameters.MaxDistance / scale - maxAmplitude);
                            maxAmplitude = maxAmplitude + remainder * (lerpAmplitude - maxAmplitude);
                        }
                        else
                        {
                            maxAmplitude = maxAmplitude + remainder * amplitude;
                        }
                    }
                }
            }
            return maxAmplitude;
        }
    }
}
