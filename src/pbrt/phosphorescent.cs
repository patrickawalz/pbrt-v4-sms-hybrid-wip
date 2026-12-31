// (not in pbrt-v4) phosphorescent.cs
//
// Phosphorescence: glow-in-the-dark. A phosphor takes in light while the lights are on and gives it out afterwards, for seconds or hours. It is the
// fluorescent material of fluorescent.cs (the same matrix over the wavelengths, the same Jarabo and Arellano vector transport) with a time.
//
// The material "phosphorescent" is lit like a fluorescent one while the integrator has no "afterglow". With "float afterglow" t on the integrator (seconds
// since the lights went off) the render is of the afterglow: the lights give no light of their own, the elastic part of the phosphors is gone, and what
// the camera sees is the stored light coming out of the phosphors at the decay of that time, charge * decay(t), through the same matrices (so it is
// reflected by the other surfaces and lights the room). A path carries light in the afterglow only after a phosphor vertex.
//
// What it leaves out: the elastic reflection of the afterglow by the phosphor itself, and a stored light that is not the steady lit one (every point of a
// phosphor is charged as it is in the lit render: the shadow that the lights cast on it while charging is the lit render's own shading).

using System;

namespace pbrt
{
    // Phosphorescence Definition: the afterglow time of the render
    public static class Phosphorescence
    {
        public static bool Active;
        // seconds since the lights went off
        public static Float Time = -1;

        public static void Configure(ParameterDictionary parameters, FileLoc loc)
        {
            Float t = parameters.GetOneFloat("afterglow", -1f);
            Active = false;
            Time = -1;
            if (t < 0)
            {
                return;
            }
            if (!Fluorescence.Active)
            {
                ErrorExit(loc, "\"afterglow\": the scene has no \"phosphorescent\" material.");
            }
            if (Fluorescence.nonPhosphor > 0)
            {
                ErrorExit(loc, "\"afterglow\": the scene has fluorescent materials or media besides the phosphors: with the lights off they have nothing to take in, use \"phosphorescent\" for the glowing ones or leave the others out.");
            }
            Active = true;
            Time = t;
        }
    }

    // PhosphorDecay Definition: the decay of the afterglow over the lit one (1 at the moment the lights go off)
    public sealed class PhosphorDecay
    {
        // "exponential": the sum of two exponentials of weights 1 - weight2 and weight2 with the lifetimes tau and tau2 (seconds)
        // "powerlaw": 1 / (1 + t / tau) ^ alpha, the long tail of the doped aluminates (traps of many depths)
        private bool powerLaw;
        private Float tau, tau2, weight2, alpha;

        public Float At(Float t)
        {
            if (powerLaw)
            {
                return (Float)Math.Pow(1 + t / tau, -alpha);
            }
            Float d = (1 - weight2) * (Float)Math.Exp(-t / tau);
            if (tau2 > 0)
            {
                d += weight2 * (Float)Math.Exp(-t / tau2);
            }
            return d;
        }

        public static PhosphorDecay Create(ParameterDictionary parameters, FileLoc loc)
        {
            string phosphor = parameters.GetOneString("fluorophore", parameters.GetOneString("phosphor", "zincsulfide"));
            // the defaults of the named phosphors
            string model = "exponential";
            Float tau = 20, tau2 = 0, weight2 = 0, alpha = 1;
            switch (phosphor)
            {
            case "zincsulfide":
                tau = 8; tau2 = 80; weight2 = 0.35f;
                break;
            case "strontiumaluminate":
                model = "powerlaw"; tau = 40; alpha = 1.1f;
                break;
            case "calciumsulfide":
                tau = 6; tau2 = 40; weight2 = 0.3f;
                break;
            case "calciumsulfideeu":
                tau = 4; tau2 = 25; weight2 = 0.4f;
                break;
            }
            model = parameters.GetOneString("decay", model);
            if (model != "exponential" && model != "powerlaw")
            {
                ErrorExit(loc, StringPrintf("\"phosphorescent\": the decay \"%s\" is unknown (\"exponential\", \"powerlaw\").", model));
            }
            PhosphorDecay d = new PhosphorDecay();
            d.powerLaw = model == "powerlaw";
            d.tau = parameters.GetOneFloat("tau", tau);
            d.tau2 = parameters.GetOneFloat("tau2", tau2);
            d.weight2 = parameters.GetOneFloat("weight2", weight2);
            d.alpha = parameters.GetOneFloat("alpha", alpha);
            if (d.tau <= 0 || d.alpha <= 0 || d.weight2 < 0 || d.weight2 > 1 || d.tau2 < 0)
            {
                ErrorExit(loc, "\"phosphorescent\": \"tau\" and \"alpha\" are positive, \"tau2\" is not negative and \"weight2\" is between 0 and 1.");
            }
            return d;
        }
    }
}  // namespace pbrt
