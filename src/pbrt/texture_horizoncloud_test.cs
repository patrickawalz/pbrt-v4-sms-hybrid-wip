// (not in pbrt-v4) texture_horizoncloud_test.cs
//
// The Perlin-Worley noise and the cloud density of Horizon Zero Dawn (texture_horizoncloud.cs): the noise is the remap that the chapter gives, the
// density the steps of SampleCloudDensity() (checked at the points where the textures are constants), the closed form derivatives against differences,
// and the bounds of a region against the values in it.

using System;
using testing;

namespace pbrt
{
    using static pbrt;
    using static testing.Gtest;

    public static unsafe class HorizonCloudTests
    {
        private static Transform CloudFromTexture()
        {
            return Translate(new Vector3f(-1.8f, -1.7f, -1.9f)) * Scale(4f, 3.5f, 4.5f);
        }

        private static HorizonCloudTexture MakeCloud(Float coverage, Float cloudType, Float curlDistortion)
        {
            Transform renderFromTexture = CloudFromTexture();
            CloudNoiseSource perlin = new CloudNoiseSource(CloudNoiseSource.SourceKind.Perlin, null, renderFromTexture);
            CloudNoiseSource worley = new CloudNoiseSource(CloudNoiseSource.SourceKind.InvertedWorley, null, renderFromTexture);
            CloudNoiseSource curl = new CloudNoiseSource(CloudNoiseSource.SourceKind.SignedPerlin, null, renderFromTexture);
            Float[] frequencies = { 1, 2, 4 };
            PerlinWorleyNoise noise = new PerlinWorleyNoise(perlin, worley, 4, frequencies);
            Float[][] gradients = new Float[][]
            {
                new Float[] { 0, 0.07f, 0.08f, 0.15f },
                new Float[] { 0, 0.2f, 0.42f, 0.6f },
                new Float[] { 0, 0.08f, 0.75f, 0.98f }
            };
            return new HorizonCloudTexture(renderFromTexture, noise, worley, curl, new FloatConstantTexture(coverage), new FloatConstantTexture(cloudType), 1f, 3f, 9f,
                                           frequencies, gradients, HorizonCloudTexture.HeightAxis.Y, new Point3f(0, 0, 0), 0f, 1f, curlDistortion, 6f);
        }

        // Perlin-Worley with textures that are constants: Remap( perlin, worley, 1, 0, 1 ), the worley fBm being the constant (the weights sum to one)
        [TEST("HorizonCloud", "PerlinWorleyRemap")]
        public static void PerlinWorleyRemap()
        {
            Float[] frequencies = { 1, 2, 4 };
            FloatPerlinWorleyTexture noise = new FloatPerlinWorleyTexture(new Transform(), new FloatConstantTexture(0.8f), new FloatConstantTexture(0.2f), 4, frequencies, 4f);
            TextureEvalContext ctx = new TextureEvalContext();
            ctx.p = new Point3f(0.3f, 0.4f, 0.5f);
            EXPECT_LT(Math.Abs(noise.Evaluate(ctx) - (0.8f - 0.2f) / (1f - 0.2f)), 1e-6f);
            FloatPerlinWorleyTexture below = new FloatPerlinWorleyTexture(new Transform(), new FloatConstantTexture(0.1f), new FloatConstantTexture(0.4f), 4, frequencies, 4f);
            EXPECT_EQ(below.Evaluate(ctx), 0f);
        }

        // The steps of the density at a point where the noise textures are constants: the density follows the formulas by hand
        [TEST("HorizonCloud", "DensitySteps")]
        public static void DensitySteps()
        {
            Transform renderFromTexture = new Transform();
            FloatConstantTexture perlinConstant = new FloatConstantTexture(0.9f), worleyConstant = new FloatConstantTexture(0.3f), curlConstant = new FloatConstantTexture(0f);
            CloudNoiseSource perlin = new CloudNoiseSource(CloudNoiseSource.SourceKind.Texture, perlinConstant, renderFromTexture);
            CloudNoiseSource worley = new CloudNoiseSource(CloudNoiseSource.SourceKind.Texture, worleyConstant, renderFromTexture);
            CloudNoiseSource curl = new CloudNoiseSource(CloudNoiseSource.SourceKind.Texture, curlConstant, renderFromTexture);
            Float[] frequencies = { 1, 2, 4 };
            PerlinWorleyNoise noise = new PerlinWorleyNoise(perlin, worley, 4, frequencies);
            Float[][] gradients = new Float[][]
            {
                new Float[] { 0, 0.07f, 0.08f, 0.15f },
                new Float[] { 0, 0.2f, 0.42f, 0.6f },
                new Float[] { 0, 0.08f, 0.75f, 0.98f }
            };
            Float coverage = 0.4f;
            HorizonCloudTexture cloud = new HorizonCloudTexture(renderFromTexture, noise, worley, curl, new FloatConstantTexture(coverage), new FloatConstantTexture(1f), 1f, 3f, 9f,
                                                                frequencies, gradients, HorizonCloudTexture.HeightAxis.Y, new Point3f(0, 0, 0), 0f, 1f, 0.1f, 6f);
            TextureEvalContext ctx = new TextureEvalContext();
            ctx.p = new Point3f(0.2f, 0.5f, 0.7f);
            // By hand: r = (0.9 - 0.3) / (1 - 0.3), g b a and the detail are 0.3 (the weights sum to one)
            Float r = (0.9f - 0.3f) / (1f - 0.3f);
            Float lowFrequency = 0.3f;
            Float baseCloud = (r + 1 - lowFrequency) / (2 - lowFrequency);
            Float h = 0.5f;
            Float gradient = Math.Max(0, Smoothstep(0, 0.08f, h) - Smoothstep(0.75f, 0.98f, h));   // type 1: cumulus only
            baseCloud *= gradient;
            Float withCoverage = (baseCloud - coverage) / (1 - coverage) * coverage;
            Float detail = 0.3f;
            Float modifier = 1 - detail;    // h * 10 saturates
            Float expected = Math.Min(1, Math.Max(0, (withCoverage - modifier * 0.2f) / (1 - modifier * 0.2f)));
            EXPECT_LT(Math.Abs(cloud.Evaluate(ctx) - expected), 1e-5f);
        }

        private static Float Smoothstep(Float low, Float high, Float x)
        {
            Float t = Math.Min(1, Math.Max(0, (x - low) / (high - low)));
            return t * t * (3 - 2 * t);
        }

        [TEST("HorizonCloud", "Derivatives")]
        public static void Derivatives()
        {
            Float[] frequencies = { 1, 2, 4 };
            TextureDerivativesTests.Check("perlinworley", new FloatPerlinWorleyTexture(CloudFromTexture(), null, null, 4, frequencies, 3f), false, allowedOff: 0.002);
            TextureDerivativesTests.Check("horizoncloud", MakeCloud(0.3f, 0.5f, 0f), false, allowedOff: 0.002);
            TextureDerivativesTests.Check("horizoncloud curl", MakeCloud(0.3f, 0.7f, 0.05f), false, allowedOff: 0.005);
        }

        // The upper bound of a region holds over the points in it, and is below the largest density where the layer has nothing
        [TEST("HorizonCloud", "RegionBounds")]
        public static void RegionBounds()
        {
            HorizonCloudTexture cloud = MakeCloud(0.3f, 0.5f, 0.05f);
            RNG rng = new RNG(7);
            int zeroBounds = 0;
            for (int i = 0; i < 400; ++i)
            {
                Point3f corner = new Point3f(-1.8f + 4f * rng.Uniform<Float>(), -1.7f + 5.2f * rng.Uniform<Float>(), -1.9f + 4.5f * rng.Uniform<Float>());
                Bounds3f region = new Bounds3f(corner, corner + new Vector3f(0.4f, 0.3f, 0.4f));
                cloud.RegionBounds(region, out Float lo, out Float hi);
                if (hi == 0)
                {
                    ++zeroBounds;
                }
                for (int j = 0; j < 40; ++j)
                {
                    TextureEvalContext ctx = new TextureEvalContext();
                    ctx.p = region.Lerp(new Point3f(rng.Uniform<Float>(), rng.Uniform<Float>(), rng.Uniform<Float>()));
                    Float value = cloud.Evaluate(ctx);
                    EXPECT_LE(value, hi + 1e-6f);
                    EXPECT_GE(value, lo - 1e-6f);
                }
            }
            EXPECT_GT(zeroBounds, 20);
        }

        private static PyroclasticTexture MakePyroclastic(bool pyroclastic, bool pyroclastic2D, bool absoluteNoise, Float gamma)
        {
            return new PyroclasticTexture(CloudFromTexture(), 0.45f, 6.5f, 0.5f, 1.92f, 0.5f, gamma, 3, pyroclastic, pyroclastic2D, absoluteNoise, 0.3f, 1f);
        }

        // The pyroclastic sphere: one inside, zero beyond the largest displacement, and the closed form derivatives
        [TEST("HorizonCloud", "Pyroclastic")]
        public static void Pyroclastic()
        {
            PyroclasticTexture sphere = MakePyroclastic(true, true, true, 1f);
            Transform textureFromRender = Inverse(CloudFromTexture());
            TextureEvalContext ctx = new TextureEvalContext();
            // The centre (texture space 0 0 0, where the noise is of the normalised direction of a point that is the zero vector: the sphere is inside)
            ctx.p = CloudFromTexture().Apply(new Point3f(0.001f, 0f, 0f));
            EXPECT_EQ(sphere.Evaluate(ctx), 1f);
            ctx.p = CloudFromTexture().Apply(new Point3f(5f, 0f, 0f));
            EXPECT_EQ(sphere.Evaluate(ctx), 0f);
            TextureDerivativesTests.Check("pyroclastic 2d", sphere, false, allowedOff: 0.005, minimumCompared: 1500);
            TextureDerivativesTests.Check("pyroclastic 3d gamma", MakePyroclastic(true, false, false, 2f), false, allowedOff: 0.005, minimumCompared: 1500);
            TextureDerivativesTests.Check("pyroclastic off", MakePyroclastic(false, true, true, 1f), false, allowedOff: 0.005, minimumCompared: 1500);
            // The bounds
            RNG rng = new RNG(11);
            for (int i = 0; i < 300; ++i)
            {
                Point3f corner = new Point3f(-1.8f + 4f * rng.Uniform<Float>(), -1.7f + 3.5f * rng.Uniform<Float>(), -1.9f + 4.5f * rng.Uniform<Float>());
                Bounds3f region = new Bounds3f(corner, corner + new Vector3f(0.4f, 0.3f, 0.4f));
                for (int mode = 0; mode < 2; ++mode)
                {
                    PyroclasticTexture texture = MakePyroclastic(mode == 0, true, true, 1f);
                    texture.RegionBounds(region, out Float lo, out Float hi);
                    for (int j = 0; j < 20; ++j)
                    {
                        TextureEvalContext at = new TextureEvalContext();
                        at.p = region.Lerp(new Point3f(rng.Uniform<Float>(), rng.Uniform<Float>(), rng.Uniform<Float>()));
                        EXPECT_LE(texture.Evaluate(at), hi + 1e-5f);
                    }
                }
            }
        }
    }
}
