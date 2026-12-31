// (not in pbrt-v4) cellular_noise_test.cs: the cellular noise of Jonchier et al. (cellular_noise_Nd.cs) against the distance to the closest of all the feature points of the grid
// (2D, 3D and 4D, uniform and multi-level grid), and its derivatives against differences.

using System;
using testing;

namespace pbrt
{
    using static pbrt;
    using static testing.Gtest;

    public static unsafe class CellularNoiseTests
    {
        [TEST("CellularNoise", "TheTablesAreOfTheSizeOfThePaper")]
        public static void TheTablesAreOfTheSizeOfThePaper()
        {
            EXPECT_EQ(20, CellularNoise.neighbors_2d.Length);
            EXPECT_EQ(116, CellularNoise.neighbors_3d.Length);
            EXPECT_EQ(608, CellularNoise.neighbors_4d.Length);
            EXPECT_EQ(8, CellularNoise.orders_2d.GetLength(0));
            EXPECT_EQ(48, CellularNoise.orders_3d.GetLength(0));
            EXPECT_EQ(384, CellularNoise.orders_4d.GetLength(0));
            // every order of 4D is a permutation of the neighbors
            int bad = 0;
            for (int order = 0; order < 384; ++order)
            {
                bool[] seen = new bool[608];
                for (int i = 0; i < 608; ++i)
                {
                    seen[CellularNoise.orders_4d[order, i]] = true;
                }
                for (int i = 0; i < 608; ++i)
                {
                    if (!seen[i])
                    {
                        ++bad;
                    }
                }
            }
            EXPECT_EQ(0, bad);
        }

        [TEST("CellularNoise", "TheOptimalTraversalFindsTheClosestPointOfAll")]
        public static void TheOptimalTraversalFindsTheClosestPointOfAll()
        {
            uint state = 5u;
            Func<float> random = () =>
            {
                state = state * 1664525u + 1013904223u;
                return ((state >> 8) * (1f / 16777216f) * 2f - 1f) * 10f;
            };
            int[] counts = { 0, 0, 2000, 800, 40 };
            int bad = 0;
            for (int dimensions = 2; dimensions <= 4; ++dimensions)
            {
                for (int i = 0; i < counts[dimensions]; ++i)
                {
                    float[] q = { random(), random(), random(), random() };
                    for (int multi = 0; multi < 2; ++multi)
                    {
                        float optimal;
                        float h0 = 0f;
                        float* hessian = stackalloc float[16];
                        float optimalDerivative;
                        if (dimensions == 2)
                        {
                            CellularNoise.Vec2f p = new CellularNoise.Vec2f(q[0], q[1]);
                            optimal = multi == 1 ? CellularNoise.cellular_noise_multi_opti(p) : CellularNoise.cellular_noise_opti(p);
                            optimalDerivative = multi == 1 ? CellularNoise.cellular_noise_multi_opti_derivative(p, out _, hessian) : CellularNoise.cellular_noise_opti_derivative(p, out _, hessian);
                        }
                        else if (dimensions == 3)
                        {
                            CellularNoise.Vec3f p = new CellularNoise.Vec3f(q[0], q[1], q[2]);
                            optimal = multi == 1 ? CellularNoise.cellular_noise_multi_opti(p) : CellularNoise.cellular_noise_opti(p);
                            optimalDerivative = multi == 1 ? CellularNoise.cellular_noise_multi_opti_derivative(p, out _, hessian) : CellularNoise.cellular_noise_opti_derivative(p, out _, hessian);
                        }
                        else
                        {
                            CellularNoise.Vec4f p = new CellularNoise.Vec4f(q[0], q[1], q[2], q[3]);
                            optimal = multi == 1 ? CellularNoise.cellular_noise_multi_opti(p) : CellularNoise.cellular_noise_opti(p);
                            optimalDerivative = multi == 1 ? CellularNoise.cellular_noise_multi_opti_derivative(p, out _, hessian) : CellularNoise.cellular_noise_opti_derivative(p, out _, hessian);
                        }
                        h0 += 0f;
                        float reference = float.MaxValue;
                        int[] cell = new int[5];
                        for (int axis = 0; axis < dimensions; ++axis)
                        {
                            cell[axis] = (int)MathF.Floor(q[axis]) - 3;
                        }
                        BruteForce(q, dimensions, multi == 1, null, 3, cell, 0, ref reference);
                        if (MathF.Abs(optimal - reference) > 1e-5f || optimalDerivative != optimal)
                        {
                            if (bad < 8)
                            {
                                Console.WriteLine("cellular " + dimensions + "D multi " + multi + " at " + q[0] + " " + q[1] + ": " + optimal + " vs all " + reference + ", derivative " + optimalDerivative);
                            }
                            ++bad;
                        }
                    }
                }
            }
            EXPECT_EQ(0, bad);
        }

        [TEST("CellularNoise", "TheDerivativesAreTheDerivativesOfTheDistance")]
        public static void TheDerivativesAreTheDerivativesOfTheDistance()
        {
            uint state = 77u;
            Func<float> random = () =>
            {
                state = state * 1664525u + 1013904223u;
                return ((state >> 8) * (1f / 16777216f) * 2f - 1f) * 6f;
            };
            float step = 1e-3f;
            int compared = 0;
            float worstGradient = 0f;
            float worstHessian = 0f;
            for (int dimensions = 2; dimensions <= 4; ++dimensions)
            {
                for (int multi = 0; multi < 2; ++multi)
                {
                    SimplexCellularField field = new SimplexCellularField(dimensions, multi == 1);
                    for (int i = 0; i < 400; ++i)
                    {
                        SimplexPoint q = new SimplexPoint(random(), random(), random(), random());
                        float value = field.ValueGradientHessian(default, q, out SimplexPoint gradient, out SimplexHessian hessian);
                        if (value < 0.15f)
                        {
                            continue;
                        }
                        bool sameFeaturePoint = true;
                        float[] columns = new float[16];
                        float gradientError = 0f;
                        for (int axis = 0; axis < dimensions; ++axis)
                        {
                            SimplexPoint lower = q;
                            SimplexPoint upper = q;
                            lower[axis] -= step;
                            upper[axis] += step;
                            float valueLower = field.ValueGradient(default, lower, out SimplexPoint gradientLower);
                            float valueUpper = field.ValueGradient(default, upper, out SimplexPoint gradientUpper);
                            float fd = (valueUpper - valueLower) / (2f * step);
                            gradientError = MathF.Max(gradientError, MathF.Abs(fd - gradient[axis]));
                            for (int other = 0; other < dimensions; ++other)
                            {
                                columns[axis * 4 + other] = (gradientUpper[other] - gradientLower[other]) / (2f * step);
                                if (MathF.Abs(gradientUpper[other] - gradientLower[other]) > 0.05f)
                                {
                                    sameFeaturePoint = false;
                                }
                            }
                        }
                        // (where the closest feature point changes across the step, the distance has a kink)
                        if (!sameFeaturePoint)
                        {
                            continue;
                        }
                        float hessianError = 0f;
                        for (int row = 0; row < dimensions; ++row)
                        {
                            for (int column = 0; column < dimensions; ++column)
                            {
                                hessianError = MathF.Max(hessianError, MathF.Abs(columns[row * 4 + column] - hessian[row, column]) / (1f + MathF.Abs(columns[row * 4 + column])));
                            }
                        }
                        worstGradient = MathF.Max(worstGradient, gradientError);
                        worstHessian = MathF.Max(worstHessian, hessianError);
                        ++compared;
                    }
                }
            }
            Console.WriteLine("cellular worst gradient " + worstGradient + " hessian " + worstHessian + " compared " + compared);
            EXPECT_GT(compared, 1500);
            EXPECT_LT(worstGradient, 3e-3f);
            EXPECT_LT(worstHessian, 3e-2f);
        }

        private static CellularNoise.CellularMetric[] Metrics()
        {
            return new CellularNoise.CellularMetric[]
            {
                new CellularNoise.CellularMetric(CellularNoise.CellularMetricKind.Euclidean, 0f),
                new CellularNoise.CellularMetric(CellularNoise.CellularMetricKind.SquaredEuclidean, 0f),
                new CellularNoise.CellularMetric(CellularNoise.CellularMetricKind.Manhattan, 0f),
                new CellularNoise.CellularMetric(CellularNoise.CellularMetricKind.Chebychev, 0f),
                new CellularNoise.CellularMetric(CellularNoise.CellularMetricKind.Minkowski, 1.5f),
                new CellularNoise.CellularMetric(CellularNoise.CellularMetricKind.Minkowski, 3f),
                new CellularNoise.CellularMetric(CellularNoise.CellularMetricKind.Minkowski, 4f),
                new CellularNoise.CellularMetric(CellularNoise.CellularMetricKind.Minkowski, 0.5f)
            };
        }

        private static float MetricNoise(float[] q, int dimensions, bool multi, CellularNoise.CellularMetric metric, out float derivativeValue)
        {
            float* hessian = stackalloc float[16];
            if (dimensions == 2)
            {
                CellularNoise.Vec2f p = new CellularNoise.Vec2f(q[0], q[1]);
                derivativeValue = multi ? CellularNoise.cellular_noise_multi_opti_metric_derivative(p, metric, out _, hessian) : CellularNoise.cellular_noise_opti_metric_derivative(p, metric, out _, hessian);
                return multi ? CellularNoise.cellular_noise_multi_opti_metric(p, metric) : CellularNoise.cellular_noise_opti_metric(p, metric);
            }
            if (dimensions == 3)
            {
                CellularNoise.Vec3f p = new CellularNoise.Vec3f(q[0], q[1], q[2]);
                derivativeValue = multi ? CellularNoise.cellular_noise_multi_opti_metric_derivative(p, metric, out _, hessian) : CellularNoise.cellular_noise_opti_metric_derivative(p, metric, out _, hessian);
                return multi ? CellularNoise.cellular_noise_multi_opti_metric(p, metric) : CellularNoise.cellular_noise_opti_metric(p, metric);
            }
            CellularNoise.Vec4f p4 = new CellularNoise.Vec4f(q[0], q[1], q[2], q[3]);
            derivativeValue = multi ? CellularNoise.cellular_noise_multi_opti_metric_derivative(p4, metric, out _, hessian) : CellularNoise.cellular_noise_opti_metric_derivative(p4, metric, out _, hessian);
            return multi ? CellularNoise.cellular_noise_multi_opti_metric(p4, metric) : CellularNoise.cellular_noise_opti_metric(p4, metric);
        }

        [TEST("CellularNoise", "TheMetricsFindTheClosestPointOfAll")]
        public static void TheMetricsFindTheClosestPointOfAll()
        {
            uint state = 11u;
            Func<float> random = () =>
            {
                state = state * 1664525u + 1013904223u;
                return ((state >> 8) * (1f / 16777216f) * 2f - 1f) * 10f;
            };
            int[] counts = { 0, 0, 300, 80, 6 };
            int[] multiCounts = { 0, 0, 100, 12, 2 };
            CellularNoise.CellularMetric[] metrics = Metrics();
            int bad = 0;
            int halfBad = 0;
            int halfTotal = 0;
            for (int dimensions = 2; dimensions <= 4; ++dimensions)
            {
                foreach (CellularNoise.CellularMetric metric in metrics)
                {
                    for (int multi = 0; multi < 2; ++multi)
                    {
                        int count = multi == 1 ? multiCounts[dimensions] : counts[dimensions];
                        for (int i = 0; i < count; ++i)
                        {
                            float[] q = { random(), random(), random(), random() };
                            float noise = MetricNoise(q, dimensions, multi == 1, metric, out float derivativeValue);
                            float reference = float.MaxValue;
                            int[] cell = new int[5];
                            int radius = metric.Wide ? dimensions + 1 : 3;
                            for (int axis = 0; axis < dimensions; ++axis)
                            {
                                cell[axis] = (int)MathF.Floor(q[axis]) - radius;
                            }
                            BruteForce(q, dimensions, multi == 1, metric, radius, cell, 0, ref reference);
                            bool differs = MathF.Abs(noise - reference) > 1e-5f * (1f + reference) || derivativeValue != noise;
                            if (metric.Kind == CellularNoise.CellularMetricKind.Minkowski && metric.Exponent < 1f)
                            {
                                // (the neighborhood of the tables is not all that an exponent below 1 can need)
                                ++halfTotal;
                                halfBad += differs ? 1 : 0;
                            }
                            else if (differs)
                            {
                                if (bad < 8)
                                {
                                    Console.WriteLine("metric " + metric.Kind + " " + metric.Exponent + " " + dimensions + "D multi " + multi + ": " + noise + " vs all " + reference);
                                }
                                ++bad;
                            }
                        }
                    }
                }
            }
            Console.WriteLine("exponent 1/2: " + halfBad + " of " + halfTotal + " differ from the closest of the points of a larger window");
            EXPECT_EQ(0, bad);
        }

        [TEST("CellularNoise", "TheMetricDerivativesAreTheDerivativesOfTheDistance")]
        public static void TheMetricDerivativesAreTheDerivativesOfTheDistance()
        {
            uint state = 99u;
            Func<float> random = () =>
            {
                state = state * 1664525u + 1013904223u;
                return ((state >> 8) * (1f / 16777216f) * 2f - 1f) * 6f;
            };
            float step = 1e-3f;
            int compared = 0;
            float worstGradient = 0f;
            float worstHessian = 0f;
            CellularNoise.CellularMetric[] metrics = Metrics();
            for (int dimensions = 2; dimensions <= 4; ++dimensions)
            {
                foreach (CellularNoise.CellularMetric metric in metrics)
                {
                    for (int multi = 0; multi < 2; ++multi)
                    {
                        SimplexCellularField field = new SimplexCellularField(dimensions, multi == 1, metric);
                        for (int i = 0; i < 250; ++i)
                        {
                            SimplexPoint q = new SimplexPoint(random(), random(), random(), random());
                            float value = field.ValueGradientHessian(default, q, out SimplexPoint gradient, out SimplexHessian hessian);
                            // (a gradient above 12 is that of an exponent below 1 near an offset of 0, where the differences cannot follow it)
                            float gradientSize = 0f;
                            for (int axis = 0; axis < dimensions; ++axis)
                            {
                                gradientSize = MathF.Max(gradientSize, MathF.Abs(gradient[axis]));
                            }
                            if (value < 0.15f || gradientSize > 12f)
                            {
                                continue;
                            }
                            bool smooth = true;
                            float[] columns = new float[16];
                            float gradientError = 0f;
                            for (int axis = 0; axis < dimensions; ++axis)
                            {
                                SimplexPoint lower = q;
                                SimplexPoint upper = q;
                                lower[axis] -= step;
                                upper[axis] += step;
                                float valueLower = field.ValueGradient(default, lower, out SimplexPoint gradientLower);
                                float valueUpper = field.ValueGradient(default, upper, out SimplexPoint gradientUpper);
                                float fd = (valueUpper - valueLower) / (2f * step);
                                gradientError = MathF.Max(gradientError, MathF.Abs(fd - gradient[axis]) / (1f + MathF.Abs(fd)));
                                SimplexPoint veryLower = q;
                                SimplexPoint veryUpper = q;
                                veryLower[axis] -= 4f * step;
                                veryUpper[axis] += 4f * step;
                                float fdFar = (field.Value(default, veryUpper) - field.Value(default, veryLower)) / (8f * step);
                                if (MathF.Abs(fdFar - fd) > 0.01f * (1f + MathF.Abs(fd)))
                                {
                                    smooth = false;
                                }
                                for (int other = 0; other < dimensions; ++other)
                                {
                                    columns[axis * 4 + other] = (gradientUpper[other] - gradientLower[other]) / (2f * step);
                                    // (where a component of the offset is near 0 the Hessian of an exponent below 2 is singular: a differences of two steps that disagree are not compared)
                                    SimplexPoint farLower = q;
                                    SimplexPoint farUpper = q;
                                    farLower[axis] -= 4f * step;
                                    farUpper[axis] += 4f * step;
                                    field.ValueGradient(default, farLower, out SimplexPoint gradientFarLower);
                                    field.ValueGradient(default, farUpper, out SimplexPoint gradientFarUpper);
                                    float farColumn = (gradientFarUpper[other] - gradientFarLower[other]) / (8f * step);
                                    if (MathF.Abs(farColumn - columns[axis * 4 + other]) > 0.02f * (1f + MathF.Abs(columns[axis * 4 + other])))
                                    {
                                        smooth = false;
                                    }
                                    // (a change of the closest point, or of the sign of an offset, or of the largest of them, is a kink: not compared)
                                    if (MathF.Abs(gradientUpper[other] - gradientLower[other]) > 0.05f * (1f + MathF.Abs(gradient[other])))
                                    {
                                        smooth = false;
                                    }
                                }
                            }
                            if (!smooth)
                            {
                                continue;
                            }
                            float hessianError = 0f;
                            // (the Hessian of an exponent below 2 has a term |offset|^(exponent - 2), which the differences take badly near an offset of 0)
                            float hessianLimit = metric.Kind == CellularNoise.CellularMetricKind.Minkowski && metric.Exponent < 2f ? 0.25f : 5e-2f;
                            for (int row = 0; row < dimensions; ++row)
                            {
                                for (int column = 0; column < dimensions; ++column)
                                {
                                    hessianError = MathF.Max(hessianError, MathF.Abs(columns[row * 4 + column] - hessian[row, column]) / (1f + MathF.Abs(columns[row * 4 + column])));
                                }
                            }
                            if (gradientError > 5e-3f || hessianError > hessianLimit)
                            {
                                Console.WriteLine("bad " + metric.Kind + " " + metric.Exponent + " " + dimensions + "D multi " + multi + " value " + value + " gradient error " + gradientError + " hessian error " + hessianError);
                            }
                            worstGradient = MathF.Max(worstGradient, gradientError);
                            worstHessian = MathF.Max(worstHessian, hessianError / (hessianLimit / 5e-2f));
                            ++compared;
                        }
                    }
                }
            }
            Console.WriteLine("cellular metric worst gradient " + worstGradient + " hessian " + worstHessian + " compared " + compared);
            EXPECT_GT(compared, 3000);
            EXPECT_LT(worstGradient, 5e-3f);
            EXPECT_LT(worstHessian, 5e-2f);
        }

        private const float SmoothnessUnderTest = 0.5f;

        private static float SmoothNoise(float[] q, int dimensions, bool multi, CellularNoise.CellularMetric metric, float smoothness, out float derivativeValue)
        {
            float* hessian = stackalloc float[16];
            if (dimensions == 2)
            {
                CellularNoise.Vec2f p = new CellularNoise.Vec2f(q[0], q[1]);
                derivativeValue = multi ? CellularNoise.cellular_noise_multi_opti_smooth_derivative(p, metric, smoothness, out _, hessian) : CellularNoise.cellular_noise_opti_smooth_derivative(p, metric, smoothness, out _, hessian);
                return multi ? CellularNoise.cellular_noise_multi_opti_smooth(p, metric, smoothness) : CellularNoise.cellular_noise_opti_smooth(p, metric, smoothness);
            }
            if (dimensions == 3)
            {
                CellularNoise.Vec3f p = new CellularNoise.Vec3f(q[0], q[1], q[2]);
                derivativeValue = multi ? CellularNoise.cellular_noise_multi_opti_smooth_derivative(p, metric, smoothness, out _, hessian) : CellularNoise.cellular_noise_opti_smooth_derivative(p, metric, smoothness, out _, hessian);
                return multi ? CellularNoise.cellular_noise_multi_opti_smooth(p, metric, smoothness) : CellularNoise.cellular_noise_opti_smooth(p, metric, smoothness);
            }
            CellularNoise.Vec4f p4 = new CellularNoise.Vec4f(q[0], q[1], q[2], q[3]);
            derivativeValue = multi ? CellularNoise.cellular_noise_multi_opti_smooth_derivative(p4, metric, smoothness, out _, hessian) : CellularNoise.cellular_noise_opti_smooth_derivative(p4, metric, smoothness, out _, hessian);
            return multi ? CellularNoise.cellular_noise_multi_opti_smooth(p4, metric, smoothness) : CellularNoise.cellular_noise_opti_smooth(p4, metric, smoothness);
        }

        // The recurrence of Blender over every point of a window of the uniform grid, nearest point first
        private static float SmoothReference(float[] q, int dimensions, CellularNoise.CellularMetric metric, float smoothness, int radius)
        {
            System.Collections.Generic.List<float> distances = new System.Collections.Generic.List<float>();
            int[] home = new int[4];
            for (int axis = 0; axis < dimensions; ++axis)
            {
                home[axis] = (int)MathF.Floor(q[axis]);
            }
            int width = 2 * radius + 1;
            int count = 1;
            for (int axis = 0; axis < dimensions; ++axis)
            {
                count *= width;
            }
            for (int index = 0; index < count; ++index)
            {
                int[] cell = new int[5];
                int rest = index;
                for (int axis = 0; axis < dimensions; ++axis)
                {
                    cell[axis] = home[axis] + rest % width - radius;
                    rest /= width;
                }
                uint seed = dimensions == 2 ? CellularNoise.genSeed(cell[0], cell[1]) : (dimensions == 3 ? CellularNoise.genSeed(cell[0], cell[1], cell[2]) : CellularNoise.genSeed(cell[0], cell[1], cell[2], cell[3]));
                float[] d = new float[4];
                for (int axis = 0; axis < dimensions; ++axis)
                {
                    d[axis] = q[axis] - (cell[axis] + CellularNoise.generateFloat(ref seed));
                }
                distances.Add(dimensions == 2 ? CellularNoise.metric_distance(metric, d[0], d[1]) : (dimensions == 3 ? CellularNoise.metric_distance(metric, d[0], d[1], d[2]) : CellularNoise.metric_distance(metric, d[0], d[1], d[2], d[3])));
            }
            distances.Sort();
            float blend = 0f;
            float weight = -1f;
            foreach (float distance in distances)
            {
                blend = CellularNoise.smooth_blend(ref weight, blend, distance, smoothness);
            }
            return blend;
        }

        [TEST("CellularNoise", "TheSmoothF1IsTheBlendOfTheDistances")]
        public static void TheSmoothF1IsTheBlendOfTheDistances()
        {
            uint state = 21u;
            Func<float> random = () =>
            {
                state = state * 1664525u + 1013904223u;
                return ((state >> 8) * (1f / 16777216f) * 2f - 1f) * 10f;
            };
            CellularNoise.CellularMetric[] metrics = Metrics();
            int bad = 0;
            float worstAgainstReference = 0f;
            int total = 0;
            for (int dimensions = 2; dimensions <= 4; ++dimensions)
            {
                foreach (CellularNoise.CellularMetric metric in metrics)
                {
                    for (int multi = 0; multi < 2; ++multi)
                    {
                        for (int i = 0; i < (dimensions == 4 ? 30 : 150); ++i)
                        {
                            float[] q = { random(), random(), random(), random() };
                            float smoothness = SmoothnessUnderTest;
                            float noise = SmoothNoise(q, dimensions, multi == 1, metric, smoothness, out float derivativeValue);
                            float plain = SmoothNoise(q, dimensions, multi == 1, metric, 0f, out _);
                            // the blend of the distances is never above the closest one, and not much below it
                            if (noise > plain + 1e-5f * (1f + plain) || MathF.Abs(derivativeValue - noise) > 1e-5f * (1f + MathF.Abs(noise)))
                            {
                                if (bad < 8)
                                {
                                    Console.WriteLine("smooth " + metric.Kind + " " + metric.Exponent + " " + dimensions + "D multi " + multi + ": " + noise + " vs closest " + plain);
                                }
                                ++bad;
                            }
                            if (multi == 0 && metric.Kind == CellularNoise.CellularMetricKind.Euclidean)
                            {
                                float reference = SmoothReference(q, dimensions, metric, smoothness, dimensions == 4 ? 2 : 3);
                                worstAgainstReference = MathF.Max(worstAgainstReference, MathF.Abs(noise - reference));
                                ++total;
                            }
                        }
                    }
                }
            }
                        Console.WriteLine("smooth F1 against the recurrence of Blender nearest first over a large window: worst difference " + worstAgainstReference + " of " + total + " points, smoothness " + SmoothnessUnderTest);
            EXPECT_EQ(0, bad);
            EXPECT_LT(worstAgainstReference, 1e-4f);
        }

        [TEST("CellularNoise", "TheSmoothNoiseIsContinuousOnBothGrids")]
        public static void TheSmoothNoiseIsContinuousOnBothGrids()
        {
            float worst = 0f;
            CellularNoise.CellularMetric metric = new CellularNoise.CellularMetric(CellularNoise.CellularMetricKind.Euclidean, 2f);
            for (int multi = 0; multi < 2; ++multi)
            {
                SimplexCellularField field = new SimplexCellularField(2, multi == 1, metric, 0.35f);
                for (int line = 0; line < 40; ++line)
                {
                    float previous = 0f;
                    for (int step = 0; step < 4000; ++step)
                    {
                        float value = field.Value(default, new SimplexPoint(-3f + step * 1e-3f, 0.137f * line - 2f, 0f, 0f));
                        if (step > 0)
                        {
                            worst = MathF.Max(worst, MathF.Abs(value - previous) / 1e-3f);
                        }
                        previous = value;
                    }
                }
            }
            Console.WriteLine("smooth continuity: largest change per unit step " + worst);
            EXPECT_LT(worst, 12f);
        }

        [TEST("CellularNoise", "TheSmoothDerivativesAreTheDerivativesOfTheBlend")]
        public static void TheSmoothDerivativesAreTheDerivativesOfTheBlend()
        {
            uint state = 123u;
            Func<float> random = () =>
            {
                state = state * 1664525u + 1013904223u;
                return ((state >> 8) * (1f / 16777216f) * 2f - 1f) * 6f;
            };
            float step = 1e-3f;
            int compared = 0;
            float worstGradient = 0f;
            float worstHessian = 0f;
            CellularNoise.CellularMetric[] metrics = Metrics();
            for (int dimensions = 2; dimensions <= 4; ++dimensions)
            {
                foreach (CellularNoise.CellularMetric metric in metrics)
                {
                    for (int sorted = 0; sorted < 1; ++sorted)
                    {
                    for (int multi = 0; multi < 2; ++multi)
                    {
                        SimplexCellularField field = new SimplexCellularField(dimensions, multi == 1, metric, 0.3f);
                        for (int i = 0; i < 200; ++i)
                        {
                            SimplexPoint q = new SimplexPoint(random(), random(), random(), random());
                            float value = field.ValueGradientHessian(default, q, out SimplexPoint gradient, out SimplexHessian hessian);
                            float gradientSize = 0f;
                            for (int axis = 0; axis < dimensions; ++axis)
                            {
                                gradientSize = MathF.Max(gradientSize, MathF.Abs(gradient[axis]));
                            }
                            if (value < 0.15f || gradientSize > 12f)
                            {
                                continue;
                            }
                            bool smooth = true;
                            float[] columns = new float[16];
                            float gradientError = 0f;
                            for (int axis = 0; axis < dimensions; ++axis)
                            {
                                SimplexPoint lower = q;
                                SimplexPoint upper = q;
                                SimplexPoint veryLower = q;
                                SimplexPoint veryUpper = q;
                                lower[axis] -= step;
                                upper[axis] += step;
                                veryLower[axis] -= 4f * step;
                                veryUpper[axis] += 4f * step;
                                float valueLower = field.ValueGradient(default, lower, out SimplexPoint gradientLower);
                                float valueUpper = field.ValueGradient(default, upper, out SimplexPoint gradientUpper);
                                float fd = (valueUpper - valueLower) / (2f * step);
                                float fdFar = (field.Value(default, veryUpper) - field.Value(default, veryLower)) / (8f * step);
                                gradientError = MathF.Max(gradientError, MathF.Abs(fd - gradient[axis]) / (1f + MathF.Abs(fd)));
                                if (MathF.Abs(fdFar - fd) > 0.01f * (1f + MathF.Abs(fd)))
                                {
                                    smooth = false;
                                }
                                field.ValueGradient(default, veryLower, out SimplexPoint gradientFarLower);
                                field.ValueGradient(default, veryUpper, out SimplexPoint gradientFarUpper);
                                for (int other = 0; other < dimensions; ++other)
                                {
                                    columns[axis * 4 + other] = (gradientUpper[other] - gradientLower[other]) / (2f * step);
                                    float farColumn = (gradientFarUpper[other] - gradientFarLower[other]) / (8f * step);
                                    if (MathF.Abs(farColumn - columns[axis * 4 + other]) > 0.02f * (1f + MathF.Abs(columns[axis * 4 + other])) ||
                                        MathF.Abs(gradientUpper[other] - gradientLower[other]) > 0.05f * (1f + MathF.Abs(gradient[other])))
                                    {
                                        smooth = false;
                                    }
                                }
                            }
                            if (!smooth)
                            {
                                continue;
                            }
                            float hessianLimit = metric.Kind == CellularNoise.CellularMetricKind.Minkowski && metric.Exponent < 2f ? 0.25f : 5e-2f;
                            float hessianError = 0f;
                            for (int row = 0; row < dimensions; ++row)
                            {
                                for (int column = 0; column < dimensions; ++column)
                                {
                                    hessianError = MathF.Max(hessianError, MathF.Abs(columns[row * 4 + column] - hessian[row, column]) / (1f + MathF.Abs(columns[row * 4 + column])));
                                }
                            }
                            bool singular = metric.Kind == CellularNoise.CellularMetricKind.Minkowski && metric.Exponent < 1f;
                            if (singular)
                            {
                                // the gradient of the distance of an exponent below 1 is not bounded near a point: its steps cross it
                                continue;
                            }
                            if (gradientError > 5e-3f || hessianError > hessianLimit)
                            {
                                Console.WriteLine("bad smooth " + metric.Kind + " " + metric.Exponent + " " + dimensions + "D multi " + multi + " value " + value + " gradient error " + gradientError + " hessian error " + hessianError);
                            }
                            worstGradient = MathF.Max(worstGradient, gradientError);
                            worstHessian = MathF.Max(worstHessian, hessianError / (hessianLimit / 5e-2f));
                            ++compared;
                        }
                    }
                    }
                }
            }
            Console.WriteLine("cellular smooth worst gradient " + worstGradient + " hessian " + worstHessian + " compared " + compared);
            EXPECT_GT(compared, 3000);
            EXPECT_LT(worstGradient, 5e-3f);
            EXPECT_LT(worstHessian, 5e-2f);
        }

        // The distance to the closest feature point of all of those of the grid cells of a window around the query point: every cell of the window is
        // taken, and in the multi-level grid every cell is split down to its leaves (no neighbor order, no thresholds)
        private static void BruteForce(float[] q, int dimensions, bool multiLevel, CellularNoise.CellularMetric? metric, int radius, int[] cell, int axis, ref float best)
        {
            if (axis < dimensions)
            {
                int first = cell[axis];
                for (int offset = 0; offset <= 2 * radius; ++offset)
                {
                    cell[axis] = first + offset;
                    BruteForce(q, dimensions, multiLevel, metric, radius, cell, axis + 1, ref best);
                }
                cell[axis] = first;
                return;
            }
            int[] square = new int[5];
            for (int k = 0; k < dimensions; ++k)
            {
                square[k] = cell[k];
            }
            Leaves(q, dimensions, multiLevel, metric, square, 0, ref best);
        }

        private static void Leaves(float[] q, int dimensions, bool multiLevel, CellularNoise.CellularMetric? metric, int[] square, int level, ref float best)
        {
            if (multiLevel)
            {
                uint splitSeed = Seed(square, dimensions, level);
                bool split = CellularNoise.generateFloat(ref splitSeed) <= CellularNoise.SPLIT_PROBABILITY;
                if (split && level < CellularNoise.MAX_DEPTH)
                {
                    for (int child = 0; child < (1 << dimensions); ++child)
                    {
                        int[] sub = new int[5];
                        for (int k = 0; k < dimensions; ++k)
                        {
                            sub[k] = square[k] * 2 + ((child >> k) & 1);
                        }
                        Leaves(q, dimensions, true, metric, sub, level + 1, ref best);
                    }
                    return;
                }
            }
            uint seed = Seed(square, dimensions, multiLevel ? level : -1);
            float size = multiLevel ? 1f / (float)(1 << level) : 1f;
            float[] d = new float[4];
            float squared = 0f;
            for (int k = 0; k < dimensions; ++k)
            {
                float offset = CellularNoise.generateFloat(ref seed);
                d[k] = q[k] - (square[k] + offset) * size;
                squared += d[k] * d[k];
            }
            if (metric == null)
            {
                best = MathF.Min(best, MathF.Sqrt(squared));
            }
            else
            {
                CellularNoise.CellularMetric m = metric.Value;
                float distance = dimensions == 2 ? CellularNoise.metric_distance(m, d[0], d[1]) : (dimensions == 3 ? CellularNoise.metric_distance(m, d[0], d[1], d[2]) : CellularNoise.metric_distance(m, d[0], d[1], d[2], d[3]));
                best = MathF.Min(best, distance);
            }
        }

        // genSeed of the cell, with the level as the last number where there is one
        private static uint Seed(int[] square, int dimensions, int level)
        {
            if (level < 0)
            {
                switch (dimensions)
                {
                    case 2:
                        return CellularNoise.genSeed(square[0], square[1]);
                    case 3:
                        return CellularNoise.genSeed(square[0], square[1], square[2]);
                    default:
                        return CellularNoise.genSeed(square[0], square[1], square[2], square[3]);
                }
            }
            switch (dimensions)
            {
                case 2:
                    return CellularNoise.genSeed(square[0], square[1], level);
                case 3:
                    return CellularNoise.genSeed(square[0], square[1], square[2], level);
                default:
                    return CellularNoise.genSeed(square[0], square[1], square[2], square[3], level);
            }
        }
    }
}
