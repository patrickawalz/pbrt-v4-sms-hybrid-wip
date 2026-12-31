// (not in pbrt-v4) Tests of the polarising sheets: polariser (optical slab with a dichroic axis), photoelastic plate and Faraday rotator.

using System;
using testing;

namespace pbrt
{
    public static unsafe class PolarisingSheetsTests
    {
        const string Header = "LookAt 0 -6 0  0 0 0  0 0 1\nCamera \"perspective\" \"float fov\" 12\nSampler \"independent\"\n" +
                              "Integrator \"INTEGRATOR\" \"integer maxdepth\" 12 \"bool polarised\" true\n" +
                              "Film \"rgb\" \"float iso\" 100 \"integer xresolution\" 12 \"integer yresolution\" 12 \"string filename\" \"out.exr\"\nWorldBegin\n" +
                              "LightSource \"infinite\" \"rgb L\" [1 1 1]\n";

        // A sheet in front of the camera at the depth y: the material is the parameters of the scene file
        static string Sheet(float y, string type, string parameters)
        {
            return "AttributeBegin\n  Material \"" + type + "\" " + parameters + "\n  Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point2 uv\" [0 0 1 0 1 1 0 1] \"point3 P\" [-3 " + y + " -3 3 " + y + " -3 3 " + y + " 3 -3 " + y + " 3]\nAttributeEnd\n";
        }

        // The polariser: the light along its first axis (at the angle) passes, the one along the second is absorbed
        static string Polariser(float y, float angle)
        {
            return Sheet(y, "opticalslab", "\"float thickness\" 1 \"float eta\" 1.0 \"float absorption1\" 0 \"float absorption2\" 10 \"float axis\" " + angle);
        }

        static double Mean(string name, string integrator, string scene, int spp)
        {
            OslRender render = OslRenderTools.Render(name, Header.Replace("INTEGRATOR", integrator) + scene, spp, 3);
            ASSERT_TRUE(render != null);
            double[] means = render.ChannelMeans();
            return (means[0] + means[1] + means[2]) / 3;
        }

        // Two polarisers: parallel passes half the light of one, crossed blocks it, at 45 degrees the quarter of the unpolarised light
        [TEST("Polarising", "PolarisersAtAngles")]
        public static void PolarisersAtAngles()
        {
            foreach (string integrator in new string[] { "volpath", "integralvolpath" })
            {
                double open = Mean("pol_open_" + integrator, integrator, "", 16);
                double one = Mean("pol_one_" + integrator, integrator, Polariser(-1, 0), 16);
                double parallel = Mean("pol_parallel_" + integrator, integrator, Polariser(-1, 0) + Polariser(-0.5f, 0), 16);
                double crossed = Mean("pol_crossed_" + integrator, integrator, Polariser(-1, 0) + Polariser(-0.5f, 90), 16);
                double at45 = Mean("pol_45_" + integrator, integrator, Polariser(-1, 0) + Polariser(-0.5f, 45), 16);
                Console.WriteLine("[Polarising] " + integrator + ": open " + open.ToString("F4") + ", one " + one.ToString("F4") + ", parallel " + parallel.ToString("F4") +
                                  ", crossed " + crossed.ToString("E2") + ", 45 degrees " + at45.ToString("F4"));
                EXPECT_NEAR(one / open, 0.5, 0.01);
                EXPECT_NEAR(parallel / open, 0.5, 0.01);
                EXPECT_TRUE(crossed / open < 1e-3);
                EXPECT_NEAR(at45 / open, 0.25, 0.01);
            }
        }

        // A half-wave plate at 45 degrees between crossed polarisers lets all the light of one polariser through (the polarisation is turned
        // by ninety degrees); with its axis along the polariser nothing changes: dark. The photoelastic plate with a stress that gives half a
        // wave at 550 nm (275 nm: 72 Brewster, 1.9 MPa, 2 mm).
        [TEST("Polarising", "PhotoelasticPlateIsAWavePlate")]
        public static void PhotoelasticPlateIsAWavePlate()
        {
            double parallel = Mean("pe_parallel", "integralvolpath", Polariser(-1, 0) + Polariser(-0.5f, 0), 16);
            string crossed = Polariser(-1, 0) + Polariser(-0.5f, 90);
            double dark = Mean("pe_dark", "integralvolpath", crossed, 16);
            double axisAlong = Mean("pe_along", "integralvolpath", Polariser(-1, 0) + Sheet(-0.75f, "photoelastic", "\"float retardation\" 275 \"float eta\" 1.0 \"float thickness\" 1") + Polariser(-0.5f, 90), 16);
            double at45 = Mean("pe_45", "integralvolpath", Polariser(-1, 0) + Sheet(-0.75f, "photoelastic", "\"float retardation\" 275 \"float eta\" 1.0 \"float thickness\" 1 \"float stressangle\" 45") + Polariser(-0.5f, 90), 16);
            // the stress: 72 B * 1.91 MPa * 2 mm = 275 nm
            double stressed = Mean("pe_stress", "integralvolpath", Polariser(-1, 0) + Sheet(-0.75f, "photoelastic", "\"float stress\" 1.9097 \"float eta\" 1.0 \"float thickness\" 2 \"float stressangle\" 45") + Polariser(-0.5f, 90), 16);
            Console.WriteLine("[Polarising] parallel " + parallel.ToString("F4") + " crossed " + dark.ToString("E2") + " plate along an axis " + axisAlong.ToString("E2") +
                              " half wave at 45: " + at45.ToString("F4") + " by stress " + stressed.ToString("F4"));
            EXPECT_TRUE(axisAlong / parallel < 1e-3);
            // (550 nm is the centre of the visible: the other wavelengths are off the half wave, the mean over the spectrum is a little less than the parallel one)
            EXPECT_TRUE(at45 / parallel > 0.85 && at45 / parallel < 1.02);
            EXPECT_NEAR(stressed / at45, 1.0, 0.01);
        }

        // The Faraday rotator in front of a mirror: the polariser, the rotator that turns 45 degrees, the mirror, back through the rotator and
        // the polariser. The rotation of the Faraday cell adds on the way back (the activity of quartz undoes itself). 45 degrees there and back
        // is 90: dark; with an optical activity of 45 degrees the light comes back as it went: bright.
        [TEST("Polarising", "FaradayIsolator")]
        public static void FaradayIsolator()
        {
            string mirror = "AttributeBegin\n  Material \"conductor\" \"spectrum eta\" \"metal-Ag-eta\" \"spectrum k\" \"metal-Ag-k\" \"float roughness\" 0\n" +
                            "  Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point3 P\" [-3 1 -3 3 1 -3 3 1 3 -3 1 3]\nAttributeEnd\n";
            // (45 degrees at 633 nm for a 1 mm cell: V B = 0.7854 rad/mm: V 785.4 rad/(T m) at 1 T; the sheet is at 589 nm of a different rotation: use verdet with the wavelength dispersion off: a spectrum gives it per wavelength)
            string faraday = Sheet(-0.75f, "opticalslab", "\"float thickness\" 1 \"float eta\" 1.0 \"float verdet\" 785.4 \"float field\" 1");
            string activity = Sheet(-0.75f, "opticalslab", "\"float thickness\" 1 \"float eta\" 1.0 \"float rotation\" 45 \"float rotationresonance\" 0");
            string nothing = "";
            string pol = Polariser(-1, 0);
            double through = Mean("far_none", "volpath", pol + nothing + mirror, 64);
            double blocked = Mean("far_faraday", "volpath", pol + faraday + mirror, 64);
            double returned = Mean("far_activity", "volpath", pol + activity + mirror, 64);
            double blockedBdpt = Mean("far_faraday_bdpt", "integralbdpt", pol + faraday + mirror, 64);
            Console.WriteLine("[Polarising] mirror behind a polariser: no cell " + through.ToString("F4") + ", Faraday cell " + blocked.ToString("F4") + " (bdpt " + blockedBdpt.ToString("F4") +
                              "), activity " + returned.ToString("F4"));
            // (the cell turns 45 degrees at 633 nm; at the other wavelengths a little more or less, so the isolation is partial over the spectrum)
            EXPECT_TRUE(blocked / through < 0.45 && blocked < 0.5 * returned);
            EXPECT_TRUE(returned / through > 0.6);
            EXPECT_NEAR(blockedBdpt / blocked, 1.0, 0.15);
        }
    }
}
