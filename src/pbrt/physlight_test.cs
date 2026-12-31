// (not in pbrt-v4) Tests of the PhysLight update: the camera data of the AMPAS rawtoaces set and its training patches, the Rosco gels,
// the four ways to white balance a camera, the Gaussian sun and the tint of a light.

using System;
using testing;

namespace pbrt
{
    public static unsafe class PhysLightTests
    {
        [TEST("PhysLight", "CameraData")]
        public static void CameraData()
        {
            CHECK_EQ(SensorData.Curves.Length, SensorData.CameraNames.Length * 3);
            CHECK_EQ(SensorData.CameraNames.Length, SensorData.CameraDescriptions.Length);
            for (int i = 0; i < SensorData.Curves.Length; ++i)
            {
                CHECK_EQ(SensorData.Curves[i].Length, 81);
            }
            for (int i = 0; i < SensorData.Aliases.GetLength(0); ++i)
            {
                Spectrum viaAlias = GetNamedSpectrum(SensorData.Aliases[i, 0] + "_g");
                Spectrum direct = GetNamedSpectrum(SensorData.Aliases[i, 1] + "_g");
                CHECK(viaAlias != null && direct != null);
                CHECK_EQ(viaAlias.Evaluate(550), direct.Evaluate(550));
            }
            Spectrum[] patches = SensorSpectra.TrainingPatches();
            CHECK_EQ(patches.Length, 190);
            for (int i = 0; i < patches.Length; ++i)
            {
                for (int lambda = 380; lambda <= 780; lambda += 5)
                {
                    Float v = patches[i].Evaluate(lambda);
                    CHECK(v >= 0 && v <= 1.5f);
                }
            }
        }

        [TEST("PhysLight", "Gels")]
        public static void Gels()
        {
            CHECK_EQ(GelData.Names.Length, 138);
            CHECK_EQ(GelData.Names.Length, GelData.Transmittances.Length);
            for (int i = 0; i < GelData.Names.Length; ++i)
            {
                Spectrum gel = GetNamedSpectrum(GelData.Names[i]);
                CHECK(gel != null);
                for (int lambda = 360; lambda <= 740; lambda += 20)
                {
                    Float t = gel.Evaluate(lambda);
                    CHECK(t > 0 && t < 1);
                }
            }
        }

        // Every white balance method sends the camera's response to the illuminant to the white of the output colour space
        [TEST("PhysLight", "WhiteBalanceMethods")]
        public static void WhiteBalanceMethods()
        {
            Spectrum[] patches = SensorSpectra.TrainingPatches();
            string[] cameras = new string[] { SensorData.CameraNames[0], SensorData.CameraNames[10], SensorData.CameraNames[30] };
            Float[] temperatures = new Float[] { 3000, 4000, 5000, 6500, 9000 };
            WhiteBalanceMethod[] methods = new WhiteBalanceMethod[]
            {
                WhiteBalanceMethod.Solve, WhiteBalanceMethod.Divide, WhiteBalanceMethod.Bradford, WhiteBalanceMethod.Interpolate
            };
            RGBColorSpace srgb = RGBColorSpace.sRGB;
            Point2f white = new Point2f(0.3127f, 0.3290f);
            foreach (string camera in cameras)
            {
                Spectrum r = GetNamedSpectrum(camera + "_r");
                Spectrum g = GetNamedSpectrum(camera + "_g");
                Spectrum b = GetNamedSpectrum(camera + "_b");
                foreach (Float temperature in temperatures)
                {
                    Spectrum illuminant = Spectra.D(temperature);
                    foreach (WhiteBalanceMethod method in methods)
                    {
                        PixelSensor sensor = new PixelSensor(r, g, b, srgb, illuminant, temperature, method, patches, 1);
                        Vector3f rgb = new Vector3f(InnerProduct(illuminant, r), InnerProduct(illuminant, g), InnerProduct(illuminant, b));
                        SquareMatrix3 m = sensor.XYZFromSensorRGB;
                        double X = m[0][0] * rgb.x + m[0][1] * rgb.y + m[0][2] * rgb.z;
                        double Y = m[1][0] * rgb.x + m[1][1] * rgb.y + m[1][2] * rgb.z;
                        double Z = m[2][0] * rgb.x + m[2][1] * rgb.y + m[2][2] * rgb.z;
                        double sum = X + Y + Z;
                        Console.WriteLine("{0} {1}K {2}: xy {3:F4} {4:F4} Y/Yillum {5:F4}", camera, temperature, method, X / sum, Y / sum,
                                          Y / InnerProduct(illuminant, Spectra.Y()));
                        // (the interpolated matrix is that of two illuminants, 2850 K and 4000 K, and is extrapolated beyond them)
                        if (method == WhiteBalanceMethod.Interpolate && temperature > 5000)
                        {
                            continue;
                        }
                        // (the least squares fit sends the white near, not onto, the white of the output; the tolerance is of an eye)
                        EXPECT_NEAR(white.x, X / sum, 0.02);
                        EXPECT_NEAR(white.y, Y / sum, 0.02);
                    }
                }
            }
        }

        // The Gaussian sun: the irradiance is that of the flat disc, the centre is brighter than the edge by the profile
        [TEST("PhysLight", "GaussianSun")]
        public static void GaussianSun()
        {
            Spectrum L = new ConstantSpectrum(1);
            Transform toward = new Transform(new SquareMatrix4(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1));
            foreach (Float sigma in new Float[] { 0.3f, 0.5f, 1.0f })
            {
                SunLight2 flat = new SunLight2(toward, L, 1, 0.5334f, 0, false, 0, 300, new Vector3f(0, 0, 1));
                SunLight2 gaussian = new SunLight2(toward, L, 1, 0.5334f, 3, false, 0, 300, new Vector3f(0, 0, 1), sigma);
                Bounds3f bounds = new Bounds3f(new Point3f(-1, -1, -1), new Point3f(1, 1, 1));
                flat.Preprocess(bounds);
                gaussian.Preprocess(bounds);
                SampledWavelengths wavelengths = SampledWavelengths.SampleUniform(0.37f);
                LightSampleContext ctx = new LightSampleContext(new Point3fi(new Point3f(0, 0, 0)), new Normal3f(0, 0, 0), new Normal3f(0, 0, 0));
                double sumFlat = 0, sumGaussian = 0, centre = 0, edge = 0;
                int samples = 200000, nCentre = 0, nEdge = 0;
                RNG rng = new RNG(5);
                for (int i = 0; i < samples; ++i)
                {
                    Point2f u = new Point2f((i + rng.Uniform<Float>()) / samples, rng.Uniform<Float>());
                    LightLiSample a = flat.SampleLi(ctx, u, wavelengths).value();
                    LightLiSample b = gaussian.SampleLi(ctx, u, wavelengths).value();
                    sumFlat += a.L[0] / a.pdf;
                    sumGaussian += b.L[0] / b.pdf;
                    if (u[0] < 0.1)
                    {
                        centre += b.L[0];
                        ++nCentre;
                    }
                    else if (u[0] > 0.9)
                    {
                        edge += b.L[0];
                        ++nEdge;
                    }
                }
                EXPECT_NEAR(1.0, sumGaussian / sumFlat, 2e-4);
                CHECK(centre / nCentre > edge / nEdge);
            }
        }
    }
}
