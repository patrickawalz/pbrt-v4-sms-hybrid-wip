// (not in pbrt-v4) texture_turbulence_test.cs: the Swiss and Jordan turbulence of Scape against the loops of the original (written out here as they are given, over
// the field's value and gradient), and their closed-form gradients against differences, over the noises of the library and over a field that has only a value
// and a gradient (the Hessian then comes by differences).

using System;
using testing;

namespace pbrt
{
    using static pbrt;
    using static testing.Gtest;

    public static unsafe class TurbulenceTests
    {
        // A field with a value and a gradient and nothing else (the Hessian is the default one, by differences of the gradient)
        private sealed class TrigonometricField : SimplexField
        {
            public override int Dimensions
            {
                get { return 3; }
            }

            public override float Value(TextureEvalContext ctx, SimplexPoint q)
            {
                return ValueGradient(ctx, q, out _);
            }

            public override float ValueGradient(TextureEvalContext ctx, SimplexPoint q, out SimplexPoint gradient)
            {
                float a = 1.3f * q.x + 0.4f * q.y + 0.2f * q.z;
                float b = 0.7f * q.y - 0.5f * q.z + 0.1f * q.x;
                float sa = MathF.Sin(a), ca = MathF.Cos(a), sb = MathF.Sin(b), cb = MathF.Cos(b);
                gradient = new SimplexPoint(0.9f * (ca * 1.3f * cb - sa * sb * 0.1f), 0.9f * (ca * 0.4f * cb - sa * sb * 0.7f), 0.9f * (ca * 0.2f * cb + sa * sb * 0.5f), 0f);
                return 0.9f * sa * cb;
            }

            public override void ValueBounds(out float low, out float high)
            {
                low = -0.9f;
                high = 0.9f;
            }

            public override float GradientBound()
            {
                return 2f;
            }
        }

        private static SimplexField FieldOf(int kind, int dimensions)
        {
            if (kind == 0)
            {
                return new TrigonometricField();
            }
            SimplexNoiseKind[] kinds = { SimplexNoiseKind.DNoise, SimplexNoiseKind.Noise, SimplexNoiseKind.Flow };
            return new SimplexNoiseField(new SimplexNoiseLibrary(), kinds[kind - 1], dimensions, 0.8f, 3f);
        }

        private static SimplexPoint OctavePlane(float seed, float index, int dimensions)
        {
            SimplexPoint step = new SimplexPoint(17.31f, 29.17f, 41.93f, 53.71f);
            SimplexPoint offset = default;
            for (int axis = 0; axis < dimensions; ++axis)
            {
                offset[axis] = step[axis] * (seed + index);
            }
            return offset;
        }

        // swissTurbulence as given: n is ( value, gradient )
        private static float SwissAsGiven(SimplexField field, SimplexPoint p, int dimensions, int octaves, float lacunarity, float gain, float warp, float seed)
        {
            TextureEvalContext ctx = new TextureEvalContext();
            float sum = 0f, freq = 1f, amp = 1f;
            SimplexPoint dsum = default;
            for (int i = 0; i < octaves; ++i)
            {
                float n = field.ValueGradient(ctx, (p + dsum * warp) * freq + OctavePlane(seed, i, dimensions), out SimplexPoint g);
                sum += amp * (1f - MathF.Abs(n));
                dsum = dsum + g * (amp * -n);
                freq *= lacunarity;
                amp *= gain * Math.Clamp(sum, 0f, 1f);
            }
            return sum;
        }

        // jordanTurbulence as given
        private static float JordanAsGiven(SimplexField field, SimplexPoint p, int dimensions, int octaves, float lacunarity, float gain1, float gain, float warp0,
                                           float warp, float damp0, float damp, float dampScale, float seed)
        {
            TextureEvalContext ctx = new TextureEvalContext();
            float n = field.ValueGradient(ctx, p + OctavePlane(seed, 0, dimensions), out SimplexPoint g);
            float sum = n * n;
            SimplexPoint dsumWarp = g * (warp0 * n);
            SimplexPoint dsumDamp = g * (damp0 * n);
            float amp = gain1;
            float freq = lacunarity;
            float dampedAmp = amp * gain;
            for (int i = 1; i < octaves; ++i)
            {
                n = field.ValueGradient(ctx, p * freq + dsumWarp + OctavePlane(seed, i, dimensions), out g);
                sum += dampedAmp * n * n;
                dsumWarp = dsumWarp + g * (warp * n);
                dsumDamp = dsumDamp + g * (damp * n);
                freq *= lacunarity;
                amp *= gain;
                dampedAmp = amp * (1f - dampScale / (1f + dsumDamp.Dot(dsumDamp)));
            }
            return sum;
        }

        private static SimplexPoint RandomPoint(ref uint state)
        {
            float[] c = new float[4];
            for (int i = 0; i < 4; ++i)
            {
                state = state * 1664525u + 1013904223u;
                c[i] = ((state >> 8) & 0xffff) / 65536f * 6f - 3f;
            }
            return new SimplexPoint(c[0], c[1], c[2], c[3]);
        }

        [TEST("Turbulence", "TheOperatorsAreTheLoopsOfTheOriginal")]
        public static void TheOperatorsAreTheLoopsOfTheOriginal()
        {
            uint state = 4242u;
            TextureEvalContext ctx = new TextureEvalContext();
            int compared = 0;
            for (int kind = 0; kind <= 3; ++kind)
            {
                foreach (int dimensions in new int[] { 2, 3, 4 })
                {
                    if (kind == 0 && dimensions != 3)
                    {
                        continue;
                    }
                    SimplexField field = FieldOf(kind, dimensions);
                    for (int trial = 0; trial < 12; ++trial)
                    {
                        SimplexPoint p = RandomPoint(ref state);
                        float seed = trial % 3 == 0 ? 0f : 0.7f * trial;
                        float swiss = SimplexOperators.SwissTurbulence(field, ctx, p, dimensions, 6, 2.1f, 0.55f, 0.15f, seed, false, out _);
                        EXPECT_NEAR(swiss, SwissAsGiven(field, p, dimensions, 6, 2.1f, 0.55f, 0.15f, seed), 1e-4f);
                        float jordan = SimplexOperators.JordanTurbulence(field, ctx, p, dimensions, 6, 2.1f, 0.8f, 0.5f, 0.4f, 0.35f, 1f, 0.8f, 1f, seed, false, out _);
                        EXPECT_NEAR(jordan, JordanAsGiven(field, p, dimensions, 6, 2.1f, 0.8f, 0.5f, 0.4f, 0.35f, 1f, 0.8f, 1f, seed), 1e-4f);
                        compared += 2;
                    }
                }
            }
            EXPECT_TRUE(compared > 100);
        }

        [TEST("Turbulence", "TheGradientsAreTheDerivativesOfTheValues")]
        public static void TheGradientsAreTheDerivativesOfTheValues()
        {
            uint state = 99u;
            TextureEvalContext ctx = new TextureEvalContext();
            float step = 2e-4f;
            int compared = 0;
            for (int kind = 0; kind <= 3; ++kind)
            {
                foreach (int dimensions in new int[] { 2, 3, 4 })
                {
                    if (kind == 0 && dimensions != 3)
                    {
                        continue;
                    }
                    SimplexField field = FieldOf(kind, dimensions);
                    for (int variant = 0; variant < 2; ++variant)
                    {
                        for (int trial = 0; trial < 10; ++trial)
                        {
                            SimplexPoint p = RandomPoint(ref state);
                            for (int which = 0; which < 2; ++which)
                            {
                                SimplexPoint analytic;
                                float value;
                                if (which == 0)
                                {
                                    float warp = variant == 0 ? 0.15f : 0.4f;
                                    value = SimplexOperators.SwissTurbulence(field, ctx, p, dimensions, 5, 2f, 0.6f, warp, 0f, true, out analytic);
                                }
                                else
                                {
                                    float damp = variant == 0 ? 0.8f : 1.5f;
                                    value = SimplexOperators.JordanTurbulence(field, ctx, p, dimensions, 5, 2f, 0.8f, 0.5f, 0.4f, 0.35f, 1f, damp, 1f, 0f, true, out analytic);
                                }
                                for (int axis = 0; axis < dimensions; ++axis)
                                {
                                    SimplexPoint plus = p, minus = p;
                                    plus[axis] += step;
                                    minus[axis] -= step;
                                    float valuePlus, valueMinus;
                                    if (which == 0)
                                    {
                                        float warp = variant == 0 ? 0.15f : 0.4f;
                                        valuePlus = SimplexOperators.SwissTurbulence(field, ctx, plus, dimensions, 5, 2f, 0.6f, warp, 0f, false, out _);
                                        valueMinus = SimplexOperators.SwissTurbulence(field, ctx, minus, dimensions, 5, 2f, 0.6f, warp, 0f, false, out _);
                                    }
                                    else
                                    {
                                        float damp = variant == 0 ? 0.8f : 1.5f;
                                        valuePlus = SimplexOperators.JordanTurbulence(field, ctx, plus, dimensions, 5, 2f, 0.8f, 0.5f, 0.4f, 0.35f, 1f, damp, 1f, 0f, false, out _);
                                        valueMinus = SimplexOperators.JordanTurbulence(field, ctx, minus, dimensions, 5, 2f, 0.8f, 0.5f, 0.4f, 0.35f, 1f, damp, 1f, 0f, false, out _);
                                    }
                                    float forward = (valuePlus - value) / step;
                                    float backward = (value - valueMinus) / step;
                                    // (a kink: the |n| of the Swiss sum at n = 0, the saturate, a cell of the noise)
                                    if (Math.Abs(forward - backward) > 0.004f * (1f + Math.Abs(forward)))
                                    {
                                        continue;
                                    }
                                    float central = (valuePlus - valueMinus) / (2f * step);
                                    float tolerance = 0.02f + 0.02f * Math.Abs(central);
                                    if (Math.Abs(central - analytic[axis]) > tolerance)
                                    {
                                        Console.WriteLine("turbulence gradient mismatch field " + kind + " dims " + dimensions + " " + (which == 0 ? "swiss" : "jordan") + " variant " +
                                                          variant + " axis " + axis + ": " + analytic[axis] + " vs " + central);
                                    }
                                    EXPECT_NEAR(analytic[axis], central, tolerance);
                                    ++compared;
                                }
                            }
                        }
                    }
                }
            }
            Console.WriteLine("turbulence gradients compared " + compared);
            EXPECT_TRUE(compared > 150);
        }

        // With no warp and no damping the Jordan sum is the sum of the squares of the octaves, and the Swiss sum with no warp is the ridged sum with its amplitude
        // fed by the running sum
        [TEST("Turbulence", "WithoutWarpAndDampingTheSumsAreThePlainOnes")]
        public static void WithoutWarpAndDampingTheSumsAreThePlainOnes()
        {
            TextureEvalContext ctx = new TextureEvalContext();
            SimplexField field = FieldOf(1, 3);
            SimplexPoint p = new SimplexPoint(0.31f, -1.2f, 2.2f, 0f);
            float jordan = SimplexOperators.JordanTurbulence(field, ctx, p, 3, 4, 2f, 0.8f, 0.5f, 0f, 0f, 0f, 0f, 0f, 0f, false, out _);
            float expected = 0f;
            float amplitude = 1f;
            float frequency = 1f;
            for (int octave = 0; octave < 4; ++octave)
            {
                float n = field.Value(ctx, p * frequency + OctavePlane(0f, octave, 3));
                expected += amplitude * n * n;
                frequency *= 2f;
                // (the weights of the original: 1, gain1 gain, gain1 gain, gain1 gain^2: the first damped amplitude is taken before the amplitude moves on)
                amplitude = octave == 0 ? 0.8f * 0.5f : (octave == 1 ? 0.8f * 0.5f : 0.8f * 0.5f * 0.5f);
            }
            EXPECT_NEAR(jordan, expected, 1e-4f);
        }
    }
}
