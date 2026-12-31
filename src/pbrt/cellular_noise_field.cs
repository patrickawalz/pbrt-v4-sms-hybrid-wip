// (not in pbrt-v4) cellular_noise_field.cs: the cellular noise of cellular_noise_Nd.cs (Jonchier et al., JCGT 2019, 2D, 3D and 4D, uniform or multi-level grid) as the field
// of the simplex operators ("noise" "jonchier"): the distance to the closest feature point, with its gradient and Hessian from cellular_noise_Nd_derivative.cs.

using System;

namespace pbrt
{
    // SimplexCellularField Definition
    public sealed unsafe class SimplexCellularField : SimplexField
    {
        // SimplexCellularField Public Methods
        public SimplexCellularField(int dimensions, bool multiLevel)
        {
            this.dimensions = dimensions;
            this.multiLevel = multiLevel;
        }

        // With the smooth F1 of cellular_noise_smooth_Nd.cs: the smoothness of the code of Blender (the node's smoothness / 2, 0 to 0.5), with a metric (Euclidean where there is none)
        public SimplexCellularField(int dimensions, bool multiLevel, CellularNoise.CellularMetric metric, float smoothness)
        {
            this.dimensions = dimensions;
            this.multiLevel = multiLevel;
            this.metric = metric;
            hasMetric = true;
            this.smoothness = smoothness;
        }

        // With the metric of cellular_noise_metric.cs (Blender's and Bercon's distances)
        public SimplexCellularField(int dimensions, bool multiLevel, CellularNoise.CellularMetric metric)
        {
            this.dimensions = dimensions;
            this.multiLevel = multiLevel;
            this.metric = metric;
            hasMetric = true;
        }

        public override int Dimensions
        {
            get { return dimensions; }
        }

        public override float Value(TextureEvalContext ctx, SimplexPoint q)
        {
            switch (dimensions)
            {
                case 2:
                {
                    CellularNoise.Vec2f point = new CellularNoise.Vec2f(q.x, q.y);
if (smoothness > 0f)
                    {
                        return multiLevel ? CellularNoise.cellular_noise_multi_opti_smooth(point, metric, smoothness) : CellularNoise.cellular_noise_opti_smooth(point, metric, smoothness);
                    }
                    if (hasMetric)
                    {
                        return multiLevel ? CellularNoise.cellular_noise_multi_opti_metric(point, metric) : CellularNoise.cellular_noise_opti_metric(point, metric);
                    }
                    return multiLevel ? CellularNoise.cellular_noise_multi_opti(point) : CellularNoise.cellular_noise_opti(point);
                }
                case 3:
                {
                    CellularNoise.Vec3f point = new CellularNoise.Vec3f(q.x, q.y, q.z);
if (smoothness > 0f)
                    {
                        return multiLevel ? CellularNoise.cellular_noise_multi_opti_smooth(point, metric, smoothness) : CellularNoise.cellular_noise_opti_smooth(point, metric, smoothness);
                    }
                    if (hasMetric)
                    {
                        return multiLevel ? CellularNoise.cellular_noise_multi_opti_metric(point, metric) : CellularNoise.cellular_noise_opti_metric(point, metric);
                    }
                    return multiLevel ? CellularNoise.cellular_noise_multi_opti(point) : CellularNoise.cellular_noise_opti(point);
                }
                default:
                {
                    CellularNoise.Vec4f point = new CellularNoise.Vec4f(q.x, q.y, q.z, q.w);
if (smoothness > 0f)
                    {
                        return multiLevel ? CellularNoise.cellular_noise_multi_opti_smooth(point, metric, smoothness) : CellularNoise.cellular_noise_opti_smooth(point, metric, smoothness);
                    }
                    if (hasMetric)
                    {
                        return multiLevel ? CellularNoise.cellular_noise_multi_opti_metric(point, metric) : CellularNoise.cellular_noise_opti_metric(point, metric);
                    }
                    return multiLevel ? CellularNoise.cellular_noise_multi_opti(point) : CellularNoise.cellular_noise_opti(point);
                }
            }
        }

        public override float ValueGradient(TextureEvalContext ctx, SimplexPoint q, out SimplexPoint gradient)
        {
            return Evaluate(q, out gradient, null);
        }

        public override float ValueGradientHessian(TextureEvalContext ctx, SimplexPoint q, out SimplexPoint gradient, out SimplexHessian hessian)
        {
            float* entries = stackalloc float[16];
            float value = Evaluate(q, out gradient, entries);
            hessian = default;
            for (int row = 0; row < dimensions; ++row)
            {
                for (int column = row; column < dimensions; ++column)
                {
                    hessian[row, column] = entries[row * dimensions + column];
                }
            }
            return value;
        }

        // The distance to a feature point of the own cell is at most the diagonal of the cell
        public override void ValueBounds(out float low, out float high)
        {
            low = 0f;
            high = MathF.Sqrt((float)dimensions);
            if (hasMetric)
            {
                // the largest distance of the metric inside a cell: its distance from a corner to the opposite one
                high = Largest();
            }
        }

        // The distance to a point: a unit gradient
        public override float GradientBound()
        {
            if (hasMetric && metric.Kind == CellularNoise.CellularMetricKind.SquaredEuclidean)
            {
                return 2f * MathF.Sqrt((float)dimensions);
            }
            if (hasMetric && metric.Kind == CellularNoise.CellularMetricKind.Minkowski && metric.Exponent < 1f)
            {
                return float.PositiveInfinity;
            }
            if (hasMetric && metric.Kind == CellularNoise.CellularMetricKind.Minkowski && metric.Exponent > 1f)
            {
                return MathF.Pow((float)dimensions, 1f - 1f / metric.Exponent);
            }
            return smoothness > 0f ? 2f : 1f;
        }

        // SimplexCellularField Private Methods
        private float Largest()
        {
            switch (dimensions)
            {
                case 2:
                    return CellularNoise.metric_distance(metric, 1f, 1f);
                case 3:
                    return CellularNoise.metric_distance(metric, 1f, 1f, 1f);
                default:
                    return CellularNoise.metric_distance(metric, 1f, 1f, 1f, 1f);
            }
        }

        private float Evaluate(SimplexPoint q, out SimplexPoint gradient, float* hessian)
        {
            gradient = default;
            float value;
            switch (dimensions)
            {
                case 2:
                {
                    CellularNoise.Vec2f point = new CellularNoise.Vec2f(q.x, q.y);
                    CellularNoise.Vec2f g;
                    value = smoothness > 0f ? (multiLevel ? CellularNoise.cellular_noise_multi_opti_smooth_derivative(point, metric, smoothness, out g, hessian) : CellularNoise.cellular_noise_opti_smooth_derivative(point, metric, smoothness, out g, hessian))
                                      : hasMetric ? (multiLevel ? CellularNoise.cellular_noise_multi_opti_metric_derivative(point, metric, out g, hessian) : CellularNoise.cellular_noise_opti_metric_derivative(point, metric, out g, hessian))
                                      : (multiLevel ? CellularNoise.cellular_noise_multi_opti_derivative(point, out g, hessian) : CellularNoise.cellular_noise_opti_derivative(point, out g, hessian));
                    gradient = new SimplexPoint(g.x, g.y, 0f, 0f);
                    break;
                }
                case 3:
                {
                    CellularNoise.Vec3f point = new CellularNoise.Vec3f(q.x, q.y, q.z);
                    CellularNoise.Vec3f g;
                    value = smoothness > 0f ? (multiLevel ? CellularNoise.cellular_noise_multi_opti_smooth_derivative(point, metric, smoothness, out g, hessian) : CellularNoise.cellular_noise_opti_smooth_derivative(point, metric, smoothness, out g, hessian))
                                      : hasMetric ? (multiLevel ? CellularNoise.cellular_noise_multi_opti_metric_derivative(point, metric, out g, hessian) : CellularNoise.cellular_noise_opti_metric_derivative(point, metric, out g, hessian))
                                      : (multiLevel ? CellularNoise.cellular_noise_multi_opti_derivative(point, out g, hessian) : CellularNoise.cellular_noise_opti_derivative(point, out g, hessian));
                    gradient = new SimplexPoint(g.x, g.y, g.z, 0f);
                    break;
                }
                default:
                {
                    CellularNoise.Vec4f point = new CellularNoise.Vec4f(q.x, q.y, q.z, q.w);
                    CellularNoise.Vec4f g;
                    value = smoothness > 0f ? (multiLevel ? CellularNoise.cellular_noise_multi_opti_smooth_derivative(point, metric, smoothness, out g, hessian) : CellularNoise.cellular_noise_opti_smooth_derivative(point, metric, smoothness, out g, hessian))
                                      : hasMetric ? (multiLevel ? CellularNoise.cellular_noise_multi_opti_metric_derivative(point, metric, out g, hessian) : CellularNoise.cellular_noise_opti_metric_derivative(point, metric, out g, hessian))
                                      : (multiLevel ? CellularNoise.cellular_noise_multi_opti_derivative(point, out g, hessian) : CellularNoise.cellular_noise_opti_derivative(point, out g, hessian));
                    gradient = new SimplexPoint(g.x, g.y, g.z, g.w);
                    break;
                }
            }
            return value;
        }

        // SimplexCellularField Private Members
        private readonly int dimensions;
        private readonly bool multiLevel;
        private readonly CellularNoise.CellularMetric metric;
        private readonly bool hasMetric;
        private readonly float smoothness;
    }
}
