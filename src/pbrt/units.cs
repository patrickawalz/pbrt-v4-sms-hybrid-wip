// (not in pbrt-v4) The unit system of the renderer: where the luminous efficacy K_cd = 683.002 lm/W sits.
//
// "nits" (the default, as in Magi so far and in pbrt-v4): the radiance of an emitter is in W m^-2 sr^-1 nm^-1 times 683.002, so that the Y of
// the film is cd/m^2; the sensor has no K_cd in it. A light that is given by a colour is divided by the luminance of its spectrum, so that
// a colour of one is a luminance of one nit.
//
// "radiometric" (PhysLight, Langlands and Fascione, Weta Digital): the radiance of an emitter is in W m^-2 sr^-1 nm^-1, and K_cd is in the
// imaging constant of the sensor (the paper's k_i = 4 K_cd / C), where the physical camera of the film, `fnumber` and the others, has it as
// well. A light that is given by a colour is divided by K_cd times the luminance of its spectrum, which the sensor multiplies back.
//
// The two systems are the same film values for the same scene: an emitter or a light that has a K_cd in it or a K_cd in its normalisation asks
// pbrt.EmitterEfficacy or pbrt.PhotometricEfficacy, and the sensor asks pbrt.SensorEfficacy.
//
// Option "string unitsystem" "nits" | "radiometric", or --unit-system on the command line

namespace pbrt
{
    public static unsafe partial class pbrt
    {
        // The luminous efficacy of radiation at 555 nm in lm/W (K_cd of PhysLight)
        public const double LuminousEfficacyK = 683.002;

        public static bool RadiometricUnits()
        {
            return GetOptions().unitSystem == "radiometric";
        }

        // The multiplier of the sensor: K_cd in the radiometric system, one in nits
        public static Float SensorEfficacy()
        {
            return RadiometricUnits() ? (Float)LuminousEfficacyK : 1;
        }

        // The factor of SpectrumToPhotometric: the luminance of a spectrum in the unit that the sensor reads
        public static Float PhotometricEfficacy()
        {
            return RadiometricUnits() ? (Float)LuminousEfficacyK : 1;
        }

        // An emitter whose radiance is 683 (or another efficacy `lumensPerWatt`) times its radiance in watts: its factor in the unit system
        public static double EmitterEfficacy(double lumensPerWatt)
        {
            return RadiometricUnits() ? lumensPerWatt / LuminousEfficacyK : lumensPerWatt;
        }
    }
}
