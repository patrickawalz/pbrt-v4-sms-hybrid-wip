// (not in pbrt-v4) simplexfield.cs
//
// What the noise sums of Simplex.h are made of, as a scalar function of a point (SimplexField), so that the sums are not tied to the noise of the
// library: a field is either one of the noises of simplexnoise.cs (SimplexNoiseField) or any float texture (SimplexTextureField), looked up at the
// point as its own point (or its own texture coordinates), and the operators (fBm, the ridged multi-fractal, iqfBm, iqMatfBm, the curl) are
// the sums of the library with the field in the place of noise() and dnoise():
//
//     fBm( q )         sum of amp_i f( freq_i q ),  amp_0 = 1/2,  amp_i+1 = gain amp_i,  freq_i+1 = lacunarity freq_i
//     dfBm( q )        the same sum of the derivatives of f, as the library has it (the derivative of f at freq_i q, without the freq_i that the derivative
//                      of the sum has; the value of the texture has the true derivative of what it returns)
//     ridgedMF( q )    sum of amp_i prev_i r_i, r_i = ( offset - |f( freq_i q )| )^2, prev_0 = 1, prev_i+1 = r_i
//     iqfBm( q )       sum of amp_i f_i / ( 1 + |D_i|^2 ), D_i the sum of the derivatives of the octaves so far (see IqDerivatives)
//     iqMatfBm( q )    the same, in 2D, where the point of an octave is the one of the octave before it times a 2 x 2 matrix, and amp_0 = 1
//     curl( q )        the curl of the noise potential: (d/dy, -d/dx) of f in 2D; in 3D the potential is the vector of f at q and at two other points,
//                      (f( q ), f( q + a ), f( q + b )), whose curl is taken; the octave form takes the library's dfBm sum in place of the derivative of f
//
// All of them return their value and, where asked, its gradient by q in closed form: the sums apply the chain rule to the gradient of the field,
// and what takes the derivative of a derivative (the iq sums, dfBm, the curl) takes the Hessian of the field, which the noises of the library have
// in closed form (simplexnoise.cs) and a texture has by differences of its own gradient, which it has in closed form where it can.
//
//     SimplexField                 the scalar function: value, gradient, Hessian, and the bounds of the value and of the gradient
//     SimplexNoiseField            a noise of the library
//     SimplexTextureField          any float texture, at the point that q is (or at the uv that q is)
//     SimplexOperators             the sums

using System;

namespace pbrt
{
    using static pbrt;

    // SimplexField Definition
    public abstract class SimplexField
    {
        // SimplexField Public Methods

        // How many coordinates it reads (the others are not looked at)
        public abstract int Dimensions { get; }

        // The factor that the derivative of the library's dnoise() has over the true derivative of its value (28 / 27 in 4D, 1 else)
        public virtual float RawGradientScale
        {
            get { return 1f; }
        }

        public abstract float Value(TextureEvalContext ctx, SimplexPoint q);

        // The value and its gradient by the point
        public abstract float ValueGradient(TextureEvalContext ctx, SimplexPoint q, out SimplexPoint gradient);

        // The value, its gradient and its Hessian. Here the central difference of the gradient, which is closed form where the field has one
        public virtual float ValueGradientHessian(TextureEvalContext ctx, SimplexPoint q, out SimplexPoint gradient, out SimplexHessian hessian)
        {
            float value = ValueGradient(ctx, q, out gradient);
            hessian = default;
            const float step = 2e-3f;
            int dimensions = Dimensions;
            float[,] columns = new float[4, 4];
            for (int axis = 0; axis < dimensions; ++axis)
            {
                SimplexPoint lower = q, upper = q;
                lower[axis] -= step;
                upper[axis] += step;
                ValueGradient(ctx, lower, out SimplexPoint gradientLower);
                ValueGradient(ctx, upper, out SimplexPoint gradientUpper);
                for (int other = 0; other < dimensions; ++other)
                {
                    columns[axis, other] = (gradientUpper[other] - gradientLower[other]) / (2f * step);
                }
            }
            // (the matrix is symmetric: the two ways to take an entry are averaged)
            for (int row = 0; row < dimensions; ++row)
            {
                for (int column = row; column < dimensions; ++column)
                {
                    hessian[row, column] = 0.5f * (columns[row, column] + columns[column, row]);
                }
            }
            return value;
        }

        // Bounds of the value, for any point
        public abstract void ValueBounds(out float low, out float high);

        // A bound of every component of the gradient (infinite where it is not known)
        public abstract float GradientBound();
    }

    // SimplexNoiseKind Definition
    public enum SimplexNoiseKind
    {
        Noise,
        Ridged,
        DNoise,
        Flow,
        Worley,
        SmoothWorley
    }

    // SimplexNoiseField Definition
    public sealed class SimplexNoiseField : SimplexField
    {
        // SimplexNoiseField Public Methods
        public SimplexNoiseField(SimplexNoiseLibrary library, SimplexNoiseKind kind, int dimensions, float angle, float falloff)
        {
            this.library = library;
            this.kind = kind;
            this.dimensions = dimensions;
            this.angle = angle;
            this.falloff = falloff;
        }

        public SimplexNoiseKind Kind
        {
            get { return kind; }
        }

        public override int Dimensions
        {
            get { return dimensions; }
        }

        public override float RawGradientScale
        {
            get
            {
                if (kind == SimplexNoiseKind.DNoise || kind == SimplexNoiseKind.Flow)
                {
                    return SimplexNoiseLibrary.DerivativeScale(dimensions) / SimplexNoiseLibrary.ValueScale(dimensions, Family());
                }
                return 1f;
            }
        }

        public override float Value(TextureEvalContext ctx, SimplexPoint q)
        {
            switch (kind)
            {
                case SimplexNoiseKind.Ridged:
                    return 1f - MathF.Abs(library.Evaluate(dimensions, SimplexGradients.Perlin, 0f, q, false, false, out _, out _));
                case SimplexNoiseKind.Worley:
                    return library.Worley(dimensions, q);
                case SimplexNoiseKind.SmoothWorley:
                    return library.WorleySmooth(dimensions, q, falloff);
                default:
                    return library.Evaluate(dimensions, Family(), angle, q, false, false, out _, out _);
            }
        }

        public override float ValueGradient(TextureEvalContext ctx, SimplexPoint q, out SimplexPoint gradient)
        {
            switch (kind)
            {
                case SimplexNoiseKind.Ridged:
                    {
                        float n = library.Evaluate(dimensions, SimplexGradients.Perlin, 0f, q, true, false, out gradient, out _);
                        gradient = gradient * (n < 0f ? 1f : -1f);
                        return 1f - MathF.Abs(n);
                    }
                case SimplexNoiseKind.Worley:
                    return library.Worley(dimensions, q, out gradient);
                case SimplexNoiseKind.SmoothWorley:
                    return library.WorleySmooth(dimensions, q, falloff, out gradient);
                default:
                    return library.Evaluate(dimensions, Family(), angle, q, true, false, out gradient, out _);
            }
        }

        public override float ValueGradientHessian(TextureEvalContext ctx, SimplexPoint q, out SimplexPoint gradient, out SimplexHessian hessian)
        {
            switch (kind)
            {
                case SimplexNoiseKind.Ridged:
                    {
                        float n = library.Evaluate(dimensions, SimplexGradients.Perlin, 0f, q, true, true, out gradient, out hessian);
                        float sign = n < 0f ? 1f : -1f;
                        gradient = gradient * sign;
                        hessian = hessian * sign;
                        return 1f - MathF.Abs(n);
                    }
                case SimplexNoiseKind.Worley:
                case SimplexNoiseKind.SmoothWorley:
                    return base.ValueGradientHessian(ctx, q, out gradient, out hessian);
                default:
                    return library.Evaluate(dimensions, Family(), angle, q, true, true, out gradient, out hessian);
            }
        }

        public override void ValueBounds(out float low, out float high)
        {
            switch (kind)
            {
                case SimplexNoiseKind.Worley:
                    low = 0f;
                    high = 2.8284271f;
                    return;
                case SimplexNoiseKind.SmoothWorley:
                    low = -MathF.Log(dimensions == 3 ? 27f : 9f) / falloff;
                    high = 2.8284271f;
                    return;
                case SimplexNoiseKind.Ridged:
                    low = 1f - NoiseBound(SimplexGradients.Perlin);
                    high = 1f;
                    return;
                default:
                    {
                        float bound = NoiseBound(Family());
                        low = -bound;
                        high = bound;
                        return;
                    }
            }
        }

        // The sum of the corners is at most (the number of corners) times the largest that one can be: t^4 |g||x| with t = r - |x|^2 is
        // largest at |x|^2 = r / 9, where it is (8 r / 9)^4 sqrt( r / 9 ) |g|
        private float NoiseBound(SimplexGradients family)
        {
            float r = dimensions == 1 ? 1f : (dimensions == 2 ? 0.5f : 0.6f);
            float gradientLength;
            if (dimensions == 1)
            {
                gradientLength = 8f;
            }
            else if (family == SimplexGradients.Perlin)
            {
                gradientLength = dimensions == 2 ? MathF.Sqrt(5f) : (dimensions == 3 ? MathF.Sqrt(2f) : MathF.Sqrt(3f));
            }
            else if (family == SimplexGradients.Rotated)
            {
                gradientLength = dimensions == 2 ? MathF.Sqrt(2f) : MathF.Sqrt(2f);
            }
            else
            {
                gradientLength = dimensions == 2 ? MathF.Sqrt(2f) : (dimensions == 3 ? MathF.Sqrt(2f) : MathF.Sqrt(3f));
            }
            float corner = MathF.Pow(8f * r / 9f, 4f) * MathF.Sqrt(r / 9f) * gradientLength;
            return (dimensions + 1) * corner * SimplexNoiseLibrary.ValueScale(dimensions, family);
        }

        // The gradient of a corner is at most (8 t^3 |x|^2 + t^4) |g|, which is (r - s)^3 (r + 7 s) |g| for s = |x|^2: largest at s = r / 7, 432 r^4 / 343
        public override float GradientBound()
        {
            if (kind == SimplexNoiseKind.Worley || kind == SimplexNoiseKind.SmoothWorley)
            {
                return 1f;
            }
            SimplexGradients family = kind == SimplexNoiseKind.Ridged ? SimplexGradients.Perlin : Family();
            float r = dimensions == 1 ? 1f : (dimensions == 2 ? 0.5f : 0.6f);
            float gradientLength;
            if (dimensions == 1)
            {
                gradientLength = 8f;
            }
            else if (family == SimplexGradients.Perlin)
            {
                gradientLength = dimensions == 2 ? MathF.Sqrt(5f) : (dimensions == 3 ? MathF.Sqrt(2f) : MathF.Sqrt(3f));
            }
            else
            {
                gradientLength = dimensions == 4 ? MathF.Sqrt(3f) : MathF.Sqrt(2f);
            }
            float corner = 432f / 343f * MathF.Pow(r, 4f) * gradientLength;
            return (dimensions + 1) * corner * SimplexNoiseLibrary.ValueScale(dimensions, family) * Math.Max(1f, RawGradientScale);
        }

        // SimplexNoiseField Private Methods
        private SimplexGradients Family()
        {
            switch (kind)
            {
                case SimplexNoiseKind.DNoise:
                    return SimplexGradients.Table;
                case SimplexNoiseKind.Flow:
                    return SimplexGradients.Rotated;
                default:
                    return SimplexGradients.Perlin;
            }
        }

        // SimplexNoiseField Private Members
        private SimplexNoiseLibrary library;
        private SimplexNoiseKind kind;
        private int dimensions;
        private float angle, falloff;
    }

    // SimplexTileableField Definition
    // The tiling simplex noise: tileablesimplex is psrdnoise (Gustavson and McEwan 2022) as it is, and tileablesimplexb is the classic simplex noise of the
    // library (its hash, gradients and decay) on the same axis-aligned grid, tiling in the same way
    public sealed class SimplexTileableField : SimplexField
    {
        // SimplexTileableField Public Methods
        public SimplexTileableField(SimplexNoiseLibrary library, SimplexGradients gradients, bool classic, int dimensions, SimplexPoint periods, float angle,
                                    bool half, bool fastRotation, bool perlinGrid)
        {
            this.library = library;
            this.gradients = gradients;
            this.classic = classic;
            this.dimensions = dimensions;
            this.periods = periods;
            this.angle = angle;
            this.half = half;
            this.fastRotation = fastRotation;
            this.perlinGrid = perlinGrid;
        }

        public override int Dimensions
        {
            get { return dimensions; }
        }

        public override float Value(TextureEvalContext ctx, SimplexPoint q)
        {
            return Evaluate(q, false, false, out _, out _);
        }

        public override float ValueGradient(TextureEvalContext ctx, SimplexPoint q, out SimplexPoint gradient)
        {
            return Evaluate(q, true, false, out gradient, out _);
        }

        public override float ValueGradientHessian(TextureEvalContext ctx, SimplexPoint q, out SimplexPoint gradient, out SimplexHessian hessian)
        {
            return Evaluate(q, true, true, out gradient, out hessian);
        }

        public override void ValueBounds(out float low, out float high)
        {
            float bound = ValueBound();
            low = -bound;
            high = bound;
        }

        public override float GradientBound()
        {
            return GradientBoundOfKind();
        }

        // SimplexTileableField Private Methods
        private float Evaluate(SimplexPoint q, bool wantGradient, bool wantHessian, out SimplexPoint gradient, out SimplexHessian hessian)
        {
            if (classic)
            {
                return library.EvaluateTileable(dimensions, gradients, angle, periods.x, periods.y, periods.z, q, wantGradient, wantHessian, out gradient,
                                                out hessian);
            }
            if (dimensions == 2)
            {
                return PsrdNoise.Evaluate2(q.x, q.y, periods.x, periods.y, angle, half, out gradient, out hessian);
            }
            return PsrdNoise.Evaluate3(q.x, q.y, q.z, periods.x, periods.y, periods.z, angle, fastRotation, perlinGrid, false, out gradient, out hessian);
        }

        private float ValueBound()
        {
            if (!classic)
            {
                return dimensions == 2 ? PsrdValueBound2 : PsrdValueBound3;
            }
            return 1.1f;
        }

        private float GradientBoundOfKind()
        {
            if (!classic)
            {
                return dimensions == 2 ? PsrdGradientBound2 : PsrdGradientBound3;
            }
            return dimensions == 3 ? 9f : 7.5f;
        }

        // SimplexTileableField Private Members
        private const float PsrdValueBound2 = 1.1f, PsrdValueBound3 = 1.1f, PsrdGradientBound2 = 6.5f, PsrdGradientBound3 = 7.5f;
        private SimplexNoiseLibrary library;
        private SimplexGradients gradients;
        private bool classic;
        private int dimensions;
        private SimplexPoint periods;
        private float angle;
        private bool half, fastRotation, perlinGrid;
    }

    // SimplexFrame Definition
    // Where the coordinates q of a noise come from: the point of the texture space of the texture (the mapping, as for the other noises), or the first
    // texture coordinates (u, v); a coordinate may also come from a texture of its own (the x, y, z and w that a texture gives in the place of those of
    // the point), and the fourth is the texture "w" (a number by default). A texture that is looked up at a q is looked up at the point that q is in the
    // texture space (back through the transform that put it there), or at the uv that q is.
    public sealed unsafe class SimplexFrame
    {
        // The coordinates that the noise is of
        public enum Space
        {
            Point,
            UV
        }

        // SimplexFrame Public Methods
        public SimplexFrame(Space space, TextureMapping3D mapping, Transform renderFromTexture, FloatTexture overrideX, FloatTexture overrideY,
                            FloatTexture overrideZ, FloatTexture w)
        {
            this.space = space;
            this.mapping = mapping;
            this.renderFromTexture = renderFromTexture;
            this.overrideX = overrideX;
            this.overrideY = overrideY;
            this.overrideZ = overrideZ;
            this.w = w;
        }

        public Space Coordinates
        {
            get { return space; }
        }

        public Transform RenderFromTexture
        {
            get { return renderFromTexture; }
        }

        // The point q of a context
        public SimplexPoint Point(TextureEvalContext ctx)
        {
            SimplexPoint q;
            if (space == Space.UV)
            {
                q = new SimplexPoint((float)ctx.uv.x, (float)ctx.uv.y, 0f, 0f);
            }
            else
            {
                TexCoord3D c = mapping.Map(ctx);
                q = new SimplexPoint((float)c.p.x, (float)c.p.y, (float)c.p.z, 0f);
            }
            if (overrideX != null)
            {
                q.x = (float)overrideX.Evaluate(ctx);
            }
            if (overrideY != null)
            {
                q.y = (float)overrideY.Evaluate(ctx);
            }
            if (overrideZ != null)
            {
                q.z = (float)overrideZ.Evaluate(ctx);
            }
            q.w = (float)w.Evaluate(ctx);
            return q;
        }

        // The point q, and how it changes along the two directions (where a pointer is given)
        public SimplexPoint Point(TextureEvalContext ctx, TextureDirections directions, bool wantU, bool wantV, out SimplexPoint dqdu, out SimplexPoint dqdv)
        {
            dqdu = default;
            dqdv = default;
            SimplexPoint q;
            if (space == Space.UV)
            {
                q = new SimplexPoint((float)ctx.uv.x, (float)ctx.uv.y, 0f, 0f);
                dqdu = new SimplexPoint((float)directions.duvdu.x, (float)directions.duvdu.y, 0f, 0f);
                dqdv = new SimplexPoint((float)directions.duvdv.x, (float)directions.duvdv.y, 0f, 0f);
            }
            else
            {
                TexCoord3D c = mapping.Map(ctx);
                q = new SimplexPoint((float)c.p.x, (float)c.p.y, (float)c.p.z, 0f);
                Vector3f dpdu = default, dpdv = default;
                mapping.MapDerivatives(ctx, directions, wantU ? &dpdu : null, wantV ? &dpdv : null);
                dqdu = new SimplexPoint((float)dpdu.x, (float)dpdu.y, (float)dpdu.z, 0f);
                dqdv = new SimplexPoint((float)dpdv.x, (float)dpdv.y, (float)dpdv.z, 0f);
            }
            Float u, v;
            if (overrideX != null)
            {
                u = 0;
                v = 0;
                q.x = (float)overrideX.Evaluate(ctx, directions, wantU ? &u : null, wantV ? &v : null);
                dqdu.x = (float)u;
                dqdv.x = (float)v;
            }
            if (overrideY != null)
            {
                u = 0;
                v = 0;
                q.y = (float)overrideY.Evaluate(ctx, directions, wantU ? &u : null, wantV ? &v : null);
                dqdu.y = (float)u;
                dqdv.y = (float)v;
            }
            if (overrideZ != null)
            {
                u = 0;
                v = 0;
                q.z = (float)overrideZ.Evaluate(ctx, directions, wantU ? &u : null, wantV ? &v : null);
                dqdu.z = (float)u;
                dqdv.z = (float)v;
            }
            u = 0;
            v = 0;
            q.w = (float)w.Evaluate(ctx, directions, wantU ? &u : null, wantV ? &v : null);
            dqdu.w = (float)u;
            dqdv.w = (float)v;
            return q;
        }

        public override string ToString()
        {
            return StringPrintf("[ SimplexFrame space: %s ]", space);
        }

        // SimplexFrame Private Members
        private Space space;
        private TextureMapping3D mapping;
        private Transform renderFromTexture;
        private FloatTexture overrideX, overrideY, overrideZ, w;
    }

    // SimplexTextureField Definition
    // Any float texture as the function that a sum is made of
    public sealed unsafe class SimplexTextureField : SimplexField
    {
        // SimplexTextureField Public Methods
        public SimplexTextureField(FloatTexture texture, SimplexFrame frame)
        {
            this.texture = texture;
            this.frame = frame;
        }

        public override int Dimensions
        {
            get { return frame.Coordinates == SimplexFrame.Space.UV ? 2 : 3; }
        }

        // The context of the texture at q
        private TextureEvalContext At(TextureEvalContext ctx, SimplexPoint q)
        {
            TextureEvalContext at = ctx;
            if (frame.Coordinates == SimplexFrame.Space.UV)
            {
                at.uv = new Point2f(q.x, q.y);
            }
            else
            {
                at.p = frame.RenderFromTexture.Apply(new Point3f(q.x, q.y, q.z));
            }
            return at;
        }

        public override float Value(TextureEvalContext ctx, SimplexPoint q)
        {
            return (float)texture.Evaluate(At(ctx, q));
        }

        public override float ValueGradient(TextureEvalContext ctx, SimplexPoint q, out SimplexPoint gradient)
        {
            TextureEvalContext at = At(ctx, q);
            gradient = default;
            if (frame.Coordinates == SimplexFrame.Space.UV)
            {
                // The derivative by u and by v, the point held
                TextureDirections directions = new TextureDirections(new Vector3f(0, 0, 0), new Vector3f(0, 0, 0));
                directions.duvdu = new Vector2f(1, 0);
                directions.duvdv = new Vector2f(0, 1);
                Float du = 0, dv = 0;
                Float value = texture.Evaluate(at, directions, &du, &dv);
                gradient = new SimplexPoint((float)du, (float)dv, 0f, 0f);
                return (float)value;
            }
            // The gradient by the point of the render space, along the three axes of the texture space that the transform lays in it
            Vector3f render = texture.Gradient(at);
            Transform t = frame.RenderFromTexture;
            for (int axis = 0; axis < 3; ++axis)
            {
                Vector3f unit = new Vector3f(axis == 0 ? 1 : 0, axis == 1 ? 1 : 0, axis == 2 ? 1 : 0);
                Vector3f along = t.Apply(unit);
                gradient[axis] = (float)(render.x * along.x + render.y * along.y + render.z * along.z);
            }
            return (float)texture.Evaluate(at);
        }

        public override void ValueBounds(out float low, out float high)
        {
            low = (float)texture.MinValue();
            high = (float)texture.MaxValue();
        }

        public override float GradientBound()
        {
            return float.PositiveInfinity;
        }

        // SimplexTextureField Private Members
        private FloatTexture texture;
        private SimplexFrame frame;
    }

    // SimplexOperators Definition
    public static class SimplexOperators
    {
        // fBm( q ) of the library, or of the derivative of its octaves (dfBm) where component is 0 to 3: the sum of amp_i d_component f( freq_i q ) times the factor
        // that dnoise() applies. With the gradient of what it returns by q where asked for.
        // The fractal alligator noise of the shader (fractalAlligatorNoise3D): the sum of amplitude * (n - 0.5) over the octaves, the point times the lacunarity
        // and the amplitude times the gain for each, in [-1, 1] for the shader's own field
        public static float AlligatorFractal(SimplexField field, TextureEvalContext ctx, SimplexPoint q, int octaves, float lacunarity, float gain,
                                             bool wantGradient, out SimplexPoint gradient)
        {
            gradient = default;
            float sum = 0f;
            float frequency = 1f;
            float amplitude = 1f;
            for (int octave = 0; octave < octaves; ++octave)
            {
                SimplexPoint at = q * frequency;
                if (wantGradient)
                {
                    float n = field.ValueGradient(ctx, at, out SimplexPoint g);
                    sum += amplitude * (n - 0.5f);
                    gradient = gradient + g * (amplitude * frequency);
                }
                else
                {
                    sum += amplitude * (field.Value(ctx, at) - 0.5f);
                }
                frequency *= lacunarity;
                amplitude *= gain;
            }
            return sum;
        }

        public static float FBm(SimplexField field, TextureEvalContext ctx, SimplexPoint q, int octaves, float lacunarity, float gain, int component,
                                bool wantGradient, out SimplexPoint gradient)
        {
            gradient = default;
            float sum = 0f;
            float frequency = 1f;
            float amplitude = 0.5f;
            float rawScale = field.RawGradientScale;
            for (int octave = 0; octave < octaves; ++octave)
            {
                SimplexPoint at = q * frequency;
                if (component < 0)
                {
                    if (wantGradient)
                    {
                        float n = field.ValueGradient(ctx, at, out SimplexPoint g);
                        sum += n * amplitude;
                        gradient = gradient + g * (amplitude * frequency);
                    }
                    else
                    {
                        sum += field.Value(ctx, at) * amplitude;
                    }
                }
                else
                {
                    field.ValueGradientHessian(ctx, at, out SimplexPoint g, out SimplexHessian h);
                    sum += g[component] * rawScale * amplitude;
                    if (wantGradient)
                    {
                        for (int axis = 0; axis < 4; ++axis)
                        {
                            gradient[axis] += h[component, axis] * rawScale * amplitude * frequency;
                        }
                    }
                }
                frequency *= lacunarity;
                amplitude *= gain;
            }
            return sum;
        }

        // ridgedMF( q, ridgeOffset, octaves, lacunarity, gain ) of the library
        public static float RidgedMultiFractal(SimplexField field, TextureEvalContext ctx, SimplexPoint q, float ridgeOffset, int octaves, float lacunarity,
                                               float gain, bool wantGradient, out SimplexPoint gradient)
        {
            gradient = default;
            float sum = 0f;
            float frequency = 1f;
            float amplitude = 0.5f;
            float previous = 1f;
            SimplexPoint previousGradient = default;
            for (int octave = 0; octave < octaves; ++octave)
            {
                SimplexPoint at = q * frequency;
                float h;
                SimplexPoint g = default;
                if (wantGradient)
                {
                    h = field.ValueGradient(ctx, at, out g);
                }
                else
                {
                    h = field.Value(ctx, at);
                }
                float a = ridgeOffset - MathF.Abs(h);
                float ridge = a * a;
                sum += ridge * amplitude * previous;
                if (wantGradient)
                {
                    // d ridge = 2 a ( -sign( h ) ) d h, and the point of the octave moves freq times as fast
                    SimplexPoint ridgeGradient = g * (2f * a * (h < 0f ? 1f : -1f) * frequency);
                    gradient = gradient + (ridgeGradient * previous + previousGradient * ridge) * amplitude;
                    previousGradient = ridgeGradient;
                }
                previous = ridge;
                frequency *= lacunarity;
                amplitude *= gain;
            }
            return sum;
        }

        // iqfBm( q, octaves, lacunarity, gain ) of the library, 2D or 3D. The library sums the derivatives of the octaves in dx, dy and dz, and has
        //
        //     2D:  dx += d.y; dy += d.y;                         sum += amp d.x / ( 1 + dx dx + dy dy )
        //     3D:  dx += d.y; dy += d.y; dz += d.z;              sum += amp d.x / ( 1 + dx dx + dy dy + d.z d.z )
        //
        // where d is ( value, d/dx, d/dy [, d/dz] ) of the octave: both of the sums of x and y are the sum of d/dx (the second was meant to be d/dy), and
        // the third term of the 3D is d/dy of the octave and not a sum (it was meant to be the sum of d/dz). They are kept as they are, and "corrected" has
        // each sum take its own derivative: dx += d/dx, dy += d/dy, dz += d/dz.
        public static float ImprovedQuilezFBm(SimplexField field, TextureEvalContext ctx, SimplexPoint q, int dimensions, int octaves, float lacunarity, float gain,
                                              bool corrected, bool wantGradient, out SimplexPoint gradient)
        {
            gradient = default;
            float sum = 0f;
            float amplitude = 0.5f;
            float frequency = 1f;
            float rawScale = field.RawGradientScale;
            // The sums of the derivatives so far (x, y, z), and the gradient of each by q
            Span<float> accumulated = stackalloc float[3];
            Span<SimplexPoint> accumulatedGradient = stackalloc SimplexPoint[3];
            Span<float> terms = stackalloc float[3];
            Span<SimplexPoint> termGradients = stackalloc SimplexPoint[3];
            for (int octave = 0; octave < octaves; ++octave)
            {
                SimplexPoint at = q * frequency;
                float n;
                SimplexPoint g;
                SimplexHessian h = default;
                if (wantGradient)
                {
                    n = field.ValueGradientHessian(ctx, at, out g, out h);
                }
                else
                {
                    n = field.ValueGradient(ctx, at, out g);
                }
                // (the derivatives of the octave, by the point of the octave)
                for (int axis = 0; axis < dimensions; ++axis)
                {
                    float derivative = g[axis] * rawScale;
                    SimplexPoint derivativeGradient = default;
                    if (wantGradient)
                    {
                        for (int m = 0; m < 4; ++m)
                        {
                            derivativeGradient[m] = h[axis, m] * rawScale * frequency;
                        }
                    }
                    if (corrected)
                    {
                        accumulated[axis] += derivative;
                        accumulatedGradient[axis] = accumulatedGradient[axis] + derivativeGradient;
                    }
                    else if (axis == 0)
                    {
                        // dx += d.y and dy += d.y: the sum of d/dx is in both
                        accumulated[0] += derivative;
                        accumulatedGradient[0] = accumulatedGradient[0] + derivativeGradient;
                    }
                    else if (axis == 2 && dimensions == 3)
                    {
                        // (dz is summed and not used)
                        accumulated[2] += derivative;
                        accumulatedGradient[2] = accumulatedGradient[2] + derivativeGradient;
                    }
                    if (!corrected && axis == 1)
                    {
                        // the term of the octave alone: d.z of the 3D, which is d/dy of the octave
                        terms[2] = derivative;
                        termGradients[2] = derivativeGradient;
                    }
                }
                // The terms of the denominator, each with its gradient
                float denominator = 1f;
                SimplexPoint denominatorGradient = default;
                int count = dimensions;
                for (int k = 0; k < count; ++k)
                {
                    float value;
                    SimplexPoint valueGradient;
                    if (corrected)
                    {
                        value = accumulated[k];
                        valueGradient = accumulatedGradient[k];
                    }
                    else if (k < 2)
                    {
                        value = accumulated[0];
                        valueGradient = accumulatedGradient[0];
                    }
                    else
                    {
                        value = terms[2];
                        valueGradient = termGradients[2];
                    }
                    denominator += value * value;
                    denominatorGradient = denominatorGradient + valueGradient * (2f * value);
                }
                sum += amplitude * n / denominator;
                if (wantGradient)
                {
                    // d( amp f / D ) = amp ( df / D - f dD / D^2 )
                    gradient = gradient + (g * (frequency / denominator) - denominatorGradient * (n / (denominator * denominator))) * amplitude;
                }
                frequency *= lacunarity;
                amplitude *= gain;
            }
            return sum;
        }

        // iqMatfBm( q, octaves, mat, gain ) of the library (2D): the point of an octave is the one before it times the 2 x 2 matrix, which is given as the
        // library's mat2 has it ( m00, m01, m10, m11 are the first column and then the second ), and the amplitude of the first is 1
        public static float QuilezMatrixFBm(SimplexField field, TextureEvalContext ctx, SimplexPoint q, int octaves, float[] matrix, float gain,
                                            bool wantGradient, out SimplexPoint gradient)
        {
            gradient = default;
            float sum = 0f;
            float amplitude = 1f;
            float rawScale = field.RawGradientScale;
            float px = q.x, py = q.y;
            // M^octave, as rows ( the library's mat * v is column 0 times x plus column 1 times y )
            float m00 = 1f, m01 = 0f, m10 = 0f, m11 = 1f;
            float ax = 0f, ay = 0f;
            SimplexPoint accumulatedX = default, accumulatedY = default;
            for (int octave = 0; octave < octaves; ++octave)
            {
                SimplexPoint at = new SimplexPoint(px, py, q.z, q.w);
                float n;
                SimplexPoint g;
                SimplexHessian h = default;
                if (wantGradient)
                {
                    n = field.ValueGradientHessian(ctx, at, out g, out h);
                }
                else
                {
                    n = field.ValueGradient(ctx, at, out g);
                }
                ax += g.x * rawScale;
                ay += g.y * rawScale;
                float denominator = 1f + ax * ax + ay * ay;
                sum += amplitude * n / denominator;
                if (wantGradient)
                {
                    // The change of the point of the octave with q is M^octave (on x and y); the gradient of the octave and of each sum follow
                    SimplexPoint nGradient = new SimplexPoint(g.x * m00 + g.y * m10, g.x * m01 + g.y * m11, 0f, 0f);
                    SimplexPoint dxGradient = new SimplexPoint(h[0, 0] * m00 + h[0, 1] * m10, h[0, 0] * m01 + h[0, 1] * m11, 0f, 0f) * rawScale;
                    SimplexPoint dyGradient = new SimplexPoint(h[1, 0] * m00 + h[1, 1] * m10, h[1, 0] * m01 + h[1, 1] * m11, 0f, 0f) * rawScale;
                    accumulatedX = accumulatedX + dxGradient;
                    accumulatedY = accumulatedY + dyGradient;
                    SimplexPoint denominatorGradient = accumulatedX * (2f * ax) + accumulatedY * (2f * ay);
                    gradient = gradient + (nGradient * (1f / denominator) - denominatorGradient * (n / (denominator * denominator))) * amplitude;
                }
                amplitude *= gain;
                // The next octave: pos = mat * pos, where column 0 is ( matrix[0], matrix[1] ) and column 1 is ( matrix[2], matrix[3] )
                float nx = matrix[0] * px + matrix[2] * py;
                float ny = matrix[1] * px + matrix[3] * py;
                px = nx;
                py = ny;
                float n00 = matrix[0] * m00 + matrix[2] * m10;
                float n01 = matrix[0] * m01 + matrix[2] * m11;
                float n10 = matrix[1] * m00 + matrix[3] * m10;
                float n11 = matrix[1] * m01 + matrix[3] * m11;
                m00 = n00;
                m01 = n01;
                m10 = n10;
                m11 = n11;
            }
            return sum;
        }

        // The offsets of the three potentials of the 3D curl of the library
        public static readonly SimplexPoint CurlOffsetY = new SimplexPoint(123.456f, 789.012f, 345.678f, 0f);
        public static readonly SimplexPoint CurlOffsetZ = new SimplexPoint(901.234f, 567.891f, 234.567f, 0f);

        // The derivative of the potential at a point: its gradient, and its Hessian where asked for; of the field or (octaves above 0) the dfBm sum of it
        private static void PotentialGradient(SimplexField field, TextureEvalContext ctx, SimplexPoint q, int octaves, float lacunarity, float gain, bool wantHessian,
                                              out SimplexPoint gradient, out SimplexHessian hessian)
        {
            gradient = default;
            hessian = default;
            float rawScale = field.RawGradientScale;
            if (octaves <= 0)
            {
                if (wantHessian)
                {
                    field.ValueGradientHessian(ctx, q, out gradient, out hessian);
                }
                else
                {
                    field.ValueGradient(ctx, q, out gradient);
                }
                gradient = gradient * rawScale;
                hessian = hessian * rawScale;
                return;
            }
            float frequency = 1f;
            float amplitude = 0.5f;
            for (int octave = 0; octave < octaves; ++octave)
            {
                SimplexPoint at = q * frequency;
                field.ValueGradientHessian(ctx, at, out SimplexPoint g, out SimplexHessian h);
                gradient = gradient + g * (rawScale * amplitude);
                hessian = hessian + h * (rawScale * amplitude * frequency);
                frequency *= lacunarity;
                amplitude *= gain;
            }
        }

        // curlNoise( q ) of the library, in 2 or 3 dimensions: octaves of 0 is the curl of the derivative of the field (curlNoise( v ) with dnoise(), or with flow noise
        // for curlNoise( v, t )), and octaves above 0 is the one of the dfBm sum (curlNoise( v, octaves, lacunarity, gain )). With the Jacobian by q where asked for
        // (each of the three components, a gradient)
        public static void Curl(SimplexField field, TextureEvalContext ctx, SimplexPoint q, int dimensions, int octaves, float lacunarity, float gain,
                                bool wantJacobian, out SimplexPoint curl, out SimplexPoint jacobianX, out SimplexPoint jacobianY, out SimplexPoint jacobianZ)
        {
            curl = default;
            jacobianX = default;
            jacobianY = default;
            jacobianZ = default;
            if (dimensions == 2)
            {
                // ( d/dy, -d/dx )
                PotentialGradient(field, ctx, q, octaves, lacunarity, gain, wantJacobian, out SimplexPoint g, out SimplexHessian h);
                curl = new SimplexPoint(g.y, -g.x, 0f, 0f);
                if (wantJacobian)
                {
                    for (int m = 0; m < 4; ++m)
                    {
                        jacobianX[m] = h[1, m];
                        jacobianY[m] = -h[0, m];
                    }
                }
                return;
            }
            PotentialGradient(field, ctx, q, octaves, lacunarity, gain, wantJacobian, out SimplexPoint dx, out SimplexHessian hx);
            PotentialGradient(field, ctx, q + CurlOffsetY, octaves, lacunarity, gain, wantJacobian, out SimplexPoint dy, out SimplexHessian hy);
            PotentialGradient(field, ctx, q + CurlOffsetZ, octaves, lacunarity, gain, wantJacobian, out SimplexPoint dz, out SimplexHessian hz);
            // ( dZ/dy - dY/dz, dX/dz - dZ/dx, dY/dx - dX/dy )
            curl = new SimplexPoint(dz.y - dy.z, dx.z - dz.x, dy.x - dx.y, 0f);
            if (wantJacobian)
            {
                for (int m = 0; m < 4; ++m)
                {
                    jacobianX[m] = hz[1, m] - hy[2, m];
                    jacobianY[m] = hx[2, m] - hz[0, m];
                    jacobianZ[m] = hy[0, m] - hx[1, m];
                }
            }
        }

        // The sum of the amplitudes, for the bounds of the sums
        // The noise plane of an octave: the "seed + i" of the original, where the noise takes a seed that moves its lattice; here the point is moved by a
        // fixed vector times it (the same for every field, so a texture has it too)
        private static SimplexPoint OctaveOffset(float seed, float index, int dimensions)
        {
            SimplexPoint step = new SimplexPoint(17.31f, 29.17f, 41.93f, 53.71f);
            SimplexPoint offset = default;
            for (int axis = 0; axis < dimensions; ++axis)
            {
                offset[axis] = step[axis] * (seed + index);
            }
            return offset;
        }

        // swissTurbulence( p, seed, octaves, lacunarity, gain, warp ) of Scape (Giliam de Carpentier), for any field and any number of dimensions (the sum of the
        // gradients, dsum, has one component per coordinate):
        //
        //     n = f( ( q + warp dsum ) freq + seed plane );  sum += amp ( 1 - |n| );  dsum += amp grad f( ... ) ( -n );  freq *= lacunarity;  amp *= gain saturate( sum )
        //
        // The gradient of the sum by q follows the chain rule through the warp: the point of an octave moves with q as freq ( I + warp d dsum / d q ), the
        // gradient of the field at it is moved the same way by the Hessian of the field, and amp has the gradient of the saturate of the running sum.
        public static float SwissTurbulence(SimplexField field, TextureEvalContext ctx, SimplexPoint q, int dimensions, int octaves, float lacunarity, float gain,
                                            float warp, float seed, bool wantGradient, out SimplexPoint gradient)
        {
            gradient = default;
            float sum = 0f;
            float frequency = 1f;
            float amplitude = 1f;
            SimplexPoint dsum = default;
            // The gradients by q of the sum and of the amplitude, and the Jacobian of dsum (a row per component)
            SimplexPoint amplitudeGradient = default;
            Span<SimplexPoint> dsumJacobian = stackalloc SimplexPoint[4];
            Span<SimplexPoint> pointJacobian = stackalloc SimplexPoint[4];
            for (int octave = 0; octave < octaves; ++octave)
            {
                SimplexPoint at = (q + dsum * warp) * frequency + OctaveOffset(seed, octave, dimensions);
                float n;
                SimplexPoint g;
                SimplexHessian h = default;
                if (wantGradient)
                {
                    n = field.ValueGradientHessian(ctx, at, out g, out h);
                }
                else
                {
                    n = field.ValueGradient(ctx, at, out g);
                }
                sum += amplitude * (1f - MathF.Abs(n));
                if (wantGradient)
                {
                    // The Jacobian of the point of the octave by q: freq ( I + warp d dsum / d q )
                    for (int row = 0; row < dimensions; ++row)
                    {
                        pointJacobian[row] = dsumJacobian[row] * (warp * frequency);
                        pointJacobian[row][row] += frequency;
                    }
                    SimplexPoint nGradient = default;
                    for (int row = 0; row < dimensions; ++row)
                    {
                        nGradient = nGradient + pointJacobian[row] * g[row];
                    }
                    gradient = gradient + amplitudeGradient * (1f - MathF.Abs(n)) + nGradient * (-amplitude * (n < 0f ? -1f : 1f));
                    // dsum += amp g ( -n ): its Jacobian
                    for (int row = 0; row < dimensions; ++row)
                    {
                        SimplexPoint gRow = default;
                        for (int column = 0; column < dimensions; ++column)
                        {
                            gRow = gRow + pointJacobian[column] * h[row, column];
                        }
                        dsumJacobian[row] = dsumJacobian[row] + (amplitudeGradient * (n * g[row]) + nGradient * (amplitude * g[row]) + gRow * (n * amplitude)) * -1f;
                    }
                }
                for (int axis = 0; axis < dimensions; ++axis)
                {
                    dsum[axis] += amplitude * g[axis] * -n;
                }
                frequency *= lacunarity;
                float saturated = Math.Clamp(sum, 0f, 1f);
                if (wantGradient)
                {
                    float slope = sum > 0f && sum < 1f ? 1f : 0f;
                    amplitudeGradient = (amplitudeGradient * saturated + gradient * (amplitude * slope)) * gain;
                }
                amplitude *= gain * saturated;
            }
            return sum;
        }

        // jordanTurbulence( p, seed, octaves, lacunarity, gain1, gain, warp0, warp, damp0, damp, damp_scale ) of Scape, for any field and number of dimensions
        // (the two gradient sums, dsum_warp and dsum_damp, have one component per coordinate). The first octave is taken before the loop:
        //
        //     n = f( q );  sum = n^2;  dsum_warp = warp0 n grad f;  dsum_damp = damp0 n grad f;  amp = gain1;  freq = lacunarity;  damped_amp = amp gain
        //     loop:  n = f( q freq + dsum_warp + seed plane );  sum += damped_amp n^2;  dsum_warp += warp n grad f;  dsum_damp += damp n grad f;
        //            freq *= lacunarity;  amp *= gain;  damped_amp = amp ( 1 - damp_scale / ( 1 + |dsum_damp|^2 ) )
        //
        // (n.x * n.yz of the original is n grad f, the gradient of n^2 / 2; the gradient of the sum by q follows the chain rule through both sums, with the
        // Hessian of the field.)
        public static float JordanTurbulence(SimplexField field, TextureEvalContext ctx, SimplexPoint q, int dimensions, int octaves, float lacunarity, float gain1,
                                             float gain, float warp0, float warp, float damp0, float damp, float dampScale, float seed, bool wantGradient,
                                             out SimplexPoint gradient)
        {
            gradient = default;
            SimplexPoint warpSum = default, dampSum = default;
            Span<SimplexPoint> warpJacobian = stackalloc SimplexPoint[4];
            Span<SimplexPoint> dampJacobian = stackalloc SimplexPoint[4];
            Span<SimplexPoint> pointJacobian = stackalloc SimplexPoint[4];
            float sum = 0f;
            float amplitude = gain1;
            float frequency = 1f;
            float dampedAmplitude = 0f;
            SimplexPoint dampedAmplitudeGradient = default;
            for (int octave = 0; octave < octaves; ++octave)
            {
                SimplexPoint at;
                if (octave == 0)
                {
                    at = q + OctaveOffset(seed, 0, dimensions);
                }
                else
                {
                    at = q * frequency + warpSum + OctaveOffset(seed, octave, dimensions);
                }
                float n;
                SimplexPoint g;
                SimplexHessian h = default;
                if (wantGradient)
                {
                    n = field.ValueGradientHessian(ctx, at, out g, out h);
                }
                else
                {
                    n = field.ValueGradient(ctx, at, out g);
                }
                SimplexPoint nGradient = default;
                if (wantGradient)
                {
                    // The Jacobian of the point of the octave by q: freq I + d dsum_warp / d q (the first octave's point is q)
                    for (int row = 0; row < dimensions; ++row)
                    {
                        if (octave == 0)
                        {
                            pointJacobian[row] = default;
                            pointJacobian[row][row] = 1f;
                        }
                        else
                        {
                            pointJacobian[row] = warpJacobian[row];
                            pointJacobian[row][row] += frequency;
                        }
                    }
                    for (int row = 0; row < dimensions; ++row)
                    {
                        nGradient = nGradient + pointJacobian[row] * g[row];
                    }
                }
                float octaveWarp, octaveDamp;
                if (octave == 0)
                {
                    sum = n * n;
                    if (wantGradient)
                    {
                        gradient = nGradient * (2f * n);
                    }
                    octaveWarp = warp0;
                    octaveDamp = damp0;
                }
                else
                {
                    sum += dampedAmplitude * n * n;
                    if (wantGradient)
                    {
                        gradient = gradient + dampedAmplitudeGradient * (n * n) + nGradient * (2f * n * dampedAmplitude);
                    }
                    octaveWarp = warp;
                    octaveDamp = damp;
                }
                if (wantGradient)
                {
                    // dsum += k n grad f
                    for (int row = 0; row < dimensions; ++row)
                    {
                        SimplexPoint gRow = default;
                        for (int column = 0; column < dimensions; ++column)
                        {
                            gRow = gRow + pointJacobian[column] * h[row, column];
                        }
                        SimplexPoint term = nGradient * g[row] + gRow * n;
                        warpJacobian[row] = warpJacobian[row] + term * octaveWarp;
                        dampJacobian[row] = dampJacobian[row] + term * octaveDamp;
                    }
                }
                for (int axis = 0; axis < dimensions; ++axis)
                {
                    warpSum[axis] += octaveWarp * n * g[axis];
                    dampSum[axis] += octaveDamp * n * g[axis];
                }
                if (octave == 0)
                {
                    frequency = lacunarity;
                    dampedAmplitude = amplitude * gain;
                    dampedAmplitudeGradient = default;
                }
                else
                {
                    frequency *= lacunarity;
                    amplitude *= gain;
                    float squared = 0f;
                    for (int axis = 0; axis < dimensions; ++axis)
                    {
                        squared += dampSum[axis] * dampSum[axis];
                    }
                    dampedAmplitude = amplitude * (1f - dampScale / (1f + squared));
                    if (wantGradient)
                    {
                        // d / dq ( 1 - s / ( 1 + D ) ) = s / ( 1 + D )^2 dD / dq, dD / dq = 2 sum_a dsum_a d dsum_a / dq
                        SimplexPoint squaredGradient = default;
                        for (int axis = 0; axis < dimensions; ++axis)
                        {
                            squaredGradient = squaredGradient + dampJacobian[axis] * (2f * dampSum[axis]);
                        }
                        dampedAmplitudeGradient = squaredGradient * (amplitude * dampScale / ((1f + squared) * (1f + squared)));
                    }
                }
                // (the first octave's amplitude 1 is not in the loop's sum: octave 0 adds n^2 with weight 1)
            }
            return sum;
        }

        public static void Amplitudes(int octaves, float gain, out float sumOfAbsolute, out float sum)
        {
            sumOfAbsolute = 0f;
            sum = 0f;
            float amplitude = 0.5f;
            for (int octave = 0; octave < octaves; ++octave)
            {
                sumOfAbsolute += MathF.Abs(amplitude);
                sum += amplitude;
                amplitude *= gain;
            }
        }
    }
}
