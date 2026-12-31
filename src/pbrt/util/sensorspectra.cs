// (not in pbrt-v4) The named spectra of the PhysLight data: the cameras (sensordata.cs), the studio tungsten illuminant of ISO 7589 and the
// Rosco gels (geldata.cs), and the training patches of rawtoaces (sensortrainingdata.cs).

using System;
using System.Collections.Generic;

namespace pbrt
{
    public static class SensorSpectra
    {
        // Studio tungsten ISO 7589, 380 to 780 nm every 5 nm (rawtoaces-data, data/illuminant/iso7589_stutung_380_780_5.json, Apache-2.0)
        static readonly double[] StudioTungsten = new double[] {
            0.04, 0.05, 0.06, 0.07, 0.08, 0.09, 0.1, 0.11, 0.12, 0.1325, 0.145, 0.1575, 0.17, 0.18, 0.19, 0.2025, 0.215, 0.2275, 0.24, 0.2525, 0.265, 0.28, 0.295, 0.3075, 0.32, 0.335, 0.35, 0.365, 0.38, 0.3925, 0.405, 0.4225, 0.44, 0.455, 0.47, 0.485, 0.5, 0.5125, 0.525, 0.54, 0.555, 0.5675, 0.58, 0.595, 0.61, 0.6225, 0.635, 0.6475, 0.66, 0.675, 0.69, 0.7025, 0.715, 0.7275, 0.74, 0.7525, 0.765, 0.775, 0.785, 0.7975, 0.81, 0.8225, 0.835, 0.8475, 0.86, 0.87, 0.88, 0.89, 0.9, 0.91, 0.92, 0.9275, 0.935, 0.945, 0.955, 0.965, 0.975, 0.98, 0.985, 0.9925, 1.0
        };

        // The samples of a regular grid as the interleaved wavelengths and values that PiecewiseLinearSpectrum takes
        static Float[] Interleave(double[] values, float firstWavelength, float step)
        {
            Float[] interleaved = new Float[values.Length * 2];
            for (int i = 0; i < values.Length; ++i)
            {
                interleaved[2 * i] = firstWavelength + step * i;
                interleaved[2 * i + 1] = (Float)values[i];
            }
            return interleaved;
        }

        // A gel holds its first and its last transmittance outside of the measured range
        static Float[] InterleaveHeld(double[] values, float firstWavelength, float step)
        {
            Float[] interleaved = new Float[(values.Length + 2) * 2];
            interleaved[0] = 0;
            interleaved[1] = (Float)values[0];
            for (int i = 0; i < values.Length; ++i)
            {
                interleaved[2 + 2 * i] = firstWavelength + step * i;
                interleaved[2 + 2 * i + 1] = (Float)values[i];
            }
            interleaved[interleaved.Length - 2] = 1000;
            interleaved[interleaved.Length - 1] = (Float)values[values.Length - 1];
            return interleaved;
        }

        public static void Register(Dictionary<string, Spectrum> namedSpectra)
        {
            string[] channels = new string[] { "_r", "_g", "_b" };
            for (int camera = 0; camera < SensorData.CameraNames.Length; ++camera)
            {
                for (int channel = 0; channel < 3; ++channel)
                {
                    namedSpectra[SensorData.CameraNames[camera] + channels[channel]] = PiecewiseLinearSpectrum.FromInterleaved(
                        Interleave(SensorData.Curves[3 * camera + channel], SensorData.FirstWavelength, SensorData.Step), false);
                }
            }
            for (int alias = 0; alias < SensorData.Aliases.GetLength(0); ++alias)
            {
                for (int channel = 0; channel < 3; ++channel)
                {
                    namedSpectra[SensorData.Aliases[alias, 0] + channels[channel]] = namedSpectra[SensorData.Aliases[alias, 1] + channels[channel]];
                }
            }
            namedSpectra["stdillum-ISO7589"] = PiecewiseLinearSpectrum.FromInterleaved(Interleave(StudioTungsten, 380, 5), true);
            // (the equal energy illuminant E of the CIE: a constant spectrum)
            namedSpectra["stdillum-E"] = new ConstantSpectrum(1);
            for (int gel = 0; gel < GelData.Names.Length; ++gel)
            {
                namedSpectra[GelData.Names[gel]] = PiecewiseLinearSpectrum.FromInterleaved(
                    InterleaveHeld(GelData.Transmittances[gel], GelData.FirstWavelength, GelData.Step), false);
            }
        }

        // The 190 training patches of rawtoaces as reflectance spectra
        public static Spectrum[] TrainingPatches()
        {
            Spectrum[] patches = new Spectrum[SensorTrainingData.Patches.Length];
            for (int i = 0; i < patches.Length; ++i)
            {
                patches[i] = PiecewiseLinearSpectrum.FromInterleaved(
                    Interleave(SensorTrainingData.Patches[i], SensorTrainingData.FirstWavelength, SensorTrainingData.Step), false);
            }
            return patches;
        }
    }
}
