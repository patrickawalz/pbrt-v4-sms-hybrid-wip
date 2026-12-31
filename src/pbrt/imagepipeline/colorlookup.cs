// (not in pbrt-v4) imagepipeline/colorlookup.cs
//
// Colour lookup tables as OpenColorIO reads and applies them: .cube 3D tables with tetrahedral interpolation and .spi1d 1D tables
// with linear interpolation (and the inverse of a 1D table). The tables of Blender's Filmic, AgX and Khronos PBR Neutral view
// transforms are files of these two kinds. ColorManagementData finds the directory that holds them.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace pbrt
{
    public static class ColorManagementData
    {
        private static string directory = null;
        private static readonly Dictionary<string, ColorLookup3D> tables3D = new Dictionary<string, ColorLookup3D>();
        private static readonly Dictionary<string, ColorLookup1D> tables1D = new Dictionary<string, ColorLookup1D>();

        // The directory of the tables; set it to use another one. Otherwise MAGI_COLORMANAGEMENT, else data/colormanagement found by
        // searching upwards from the executable and from the current directory.
        public static string Directory
        {
            get
            {
                if (directory == null)
                {
                    directory = Find();
                }
                return directory;
            }
            set
            {
                directory = value;
                tables3D.Clear();
                tables1D.Clear();
            }
        }

        private static string Find()
        {
            string fromEnvironment = Environment.GetEnvironmentVariable("MAGI_COLORMANAGEMENT");
            if (!string.IsNullOrEmpty(fromEnvironment) && File.Exists(Path.Combine(fromEnvironment, "AgX_Base_sRGB.cube")))
            {
                return fromEnvironment;
            }
            string[] starts = new string[] { AppContext.BaseDirectory, System.IO.Directory.GetCurrentDirectory() };
            foreach (string start in starts)
            {
                string current = start;
                while (!string.IsNullOrEmpty(current))
                {
                    string candidate = Path.Combine(current, "data", "colormanagement");
                    if (File.Exists(Path.Combine(candidate, "AgX_Base_sRGB.cube")))
                    {
                        return candidate;
                    }
                    current = Path.GetDirectoryName(current);
                }
            }
            throw new FileNotFoundException("The colour management tables (data/colormanagement) were not found. Set the environment variable MAGI_COLORMANAGEMENT to the directory that holds them.");
        }

        public static ColorLookup3D Table3D(string name)
        {
            lock (tables3D)
            {
                ColorLookup3D table;
                if (!tables3D.TryGetValue(name, out table))
                {
                    table = ColorLookup3D.Load(Path.Combine(Directory, name));
                    tables3D[name] = table;
                }
                return table;
            }
        }

        public static ColorLookup1D Table1D(string name)
        {
            lock (tables1D)
            {
                ColorLookup1D table;
                if (!tables1D.TryGetValue(name, out table))
                {
                    table = EmbeddedColorData.Has(name) ? ColorLookup1D.Parse(EmbeddedColorData.Lines(name)) : ColorLookup1D.Load(Path.Combine(Directory, name));
                    tables1D[name] = table;
                }
                return table;
            }
        }
    }

    // A .cube 3D table. The red index changes fastest.
    public sealed class ColorLookup3D
    {
        private int size;
        private double[] domainMinimum = new double[] { 0, 0, 0 };
        private double[] domainMaximum = new double[] { 1, 1, 1 };
        private float[] data;

        public static ColorLookup3D Load(string path)
        {
            ColorLookup3D table = new ColorLookup3D();
            List<float> values = new List<float>();
            foreach (string rawLine in File.ReadLines(path))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line[0] == '#' || line.StartsWith("TITLE", StringComparison.Ordinal))
                {
                    continue;
                }
                string[] parts = line.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts[0] == "LUT_3D_SIZE")
                {
                    table.size = int.Parse(parts[1], CultureInfo.InvariantCulture);
                }
                else if (parts[0] == "DOMAIN_MIN")
                {
                    for (int c = 0; c < 3; ++c)
                    {
                        table.domainMinimum[c] = double.Parse(parts[1 + c], CultureInfo.InvariantCulture);
                    }
                }
                else if (parts[0] == "DOMAIN_MAX")
                {
                    for (int c = 0; c < 3; ++c)
                    {
                        table.domainMaximum[c] = double.Parse(parts[1 + c], CultureInfo.InvariantCulture);
                    }
                }
                else if (parts[0] == "LUT_1D_SIZE")
                {
                    throw new InvalidDataException(path + " is a 1D .cube table");
                }
                else
                {
                    for (int c = 0; c < 3; ++c)
                    {
                        values.Add(float.Parse(parts[c], CultureInfo.InvariantCulture));
                    }
                }
            }
            if (table.size < 2 || values.Count != table.size * table.size * table.size * 3)
            {
                throw new InvalidDataException(path + ": the table has " + values.Count + " values for the size " + table.size);
            }
            table.data = values.ToArray();
            return table;
        }

        private double Corner(int red, int green, int blue, int channel)
        {
            return data[((blue * size + green) * size + red) * 3 + channel];
        }

        // Tetrahedral interpolation, as OpenColorIO does it; the input is clamped to the domain
        public void Apply(double[] rgb)
        {
            double[] position = new double[3];
            int[] baseIndex = new int[3];
            double[] fraction = new double[3];
            for (int c = 0; c < 3; ++c)
            {
                double normalised = (rgb[c] - domainMinimum[c]) / (domainMaximum[c] - domainMinimum[c]);
                normalised = Math.Min(Math.Max(normalised, 0.0), 1.0);
                position[c] = normalised * (size - 1);
                baseIndex[c] = Math.Min((int)position[c], size - 2);
                fraction[c] = position[c] - baseIndex[c];
            }
            int r0 = baseIndex[0];
            int g0 = baseIndex[1];
            int b0 = baseIndex[2];
            double fr = fraction[0];
            double fg = fraction[1];
            double fb = fraction[2];
            for (int c = 0; c < 3; ++c)
            {
                double c000 = Corner(r0, g0, b0, c);
                double c100 = Corner(r0 + 1, g0, b0, c);
                double c010 = Corner(r0, g0 + 1, b0, c);
                double c001 = Corner(r0, g0, b0 + 1, c);
                double c110 = Corner(r0 + 1, g0 + 1, b0, c);
                double c101 = Corner(r0 + 1, g0, b0 + 1, c);
                double c011 = Corner(r0, g0 + 1, b0 + 1, c);
                double c111 = Corner(r0 + 1, g0 + 1, b0 + 1, c);
                double result;
                if (fr > fg)
                {
                    if (fg > fb)
                    {
                        result = c000 + fr * (c100 - c000) + fg * (c110 - c100) + fb * (c111 - c110);
                    }
                    else if (fr > fb)
                    {
                        result = c000 + fr * (c100 - c000) + fb * (c101 - c100) + fg * (c111 - c101);
                    }
                    else
                    {
                        result = c000 + fb * (c001 - c000) + fr * (c101 - c001) + fg * (c111 - c101);
                    }
                }
                else
                {
                    if (fb > fg)
                    {
                        result = c000 + fb * (c001 - c000) + fg * (c011 - c001) + fr * (c111 - c011);
                    }
                    else if (fb > fr)
                    {
                        result = c000 + fg * (c010 - c000) + fb * (c011 - c010) + fr * (c111 - c011);
                    }
                    else
                    {
                        result = c000 + fg * (c010 - c000) + fr * (c110 - c010) + fb * (c111 - c110);
                    }
                }
                position[c] = result;
            }
            rgb[0] = position[0];
            rgb[1] = position[1];
            rgb[2] = position[2];
        }
    }

    // A .spi1d table of one or three components over a domain
    public sealed class ColorLookup1D
    {
        private double domainMinimum = 0;
        private double domainMaximum = 1;
        private int length;
        private int components;
        private double[][] values;

        public static ColorLookup1D Load(string path)
        {
            return Parse(File.ReadLines(path));
        }

        public static ColorLookup1D Parse(IEnumerable<string> lines)
        {
            ColorLookup1D table = new ColorLookup1D();
            List<double> numbers = new List<double>();
            bool inData = false;
            foreach (string rawLine in lines)
            {
                string line = rawLine.Trim();
                if (line.Length == 0)
                {
                    continue;
                }
                if (line == "{")
                {
                    inData = true;
                    continue;
                }
                if (line == "}")
                {
                    inData = false;
                    continue;
                }
                string[] parts = line.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (inData)
                {
                    foreach (string part in parts)
                    {
                        numbers.Add(double.Parse(part, CultureInfo.InvariantCulture));
                    }
                }
                else if (parts[0] == "From")
                {
                    table.domainMinimum = double.Parse(parts[1], CultureInfo.InvariantCulture);
                    table.domainMaximum = double.Parse(parts[2], CultureInfo.InvariantCulture);
                }
                else if (parts[0] == "Length")
                {
                    table.length = int.Parse(parts[1], CultureInfo.InvariantCulture);
                }
                else if (parts[0] == "Components")
                {
                    table.components = int.Parse(parts[1], CultureInfo.InvariantCulture);
                }
            }
            if (table.length < 2 || (table.components != 1 && table.components != 3) || numbers.Count != table.length * table.components)
            {
                throw new InvalidDataException("The 1D table: it has " + numbers.Count + " values for length " + table.length + " and " + table.components + " components");
            }
            table.values = new double[table.components][];
            for (int c = 0; c < table.components; ++c)
            {
                table.values[c] = new double[table.length];
                for (int i = 0; i < table.length; ++i)
                {
                    table.values[c][i] = numbers[i * table.components + c];
                }
            }
            return table;
        }

        public double Evaluate(int channel, double input)
        {
            double[] v = values[Math.Min(channel, components - 1)];
            double t = (input - domainMinimum) / (domainMaximum - domainMinimum);
            t = Math.Min(Math.Max(t, 0.0), 1.0) * (length - 1);
            int i = Math.Min((int)t, length - 2);
            double f = t - i;
            return v[i] + f * (v[i + 1] - v[i]);
        }

        // The input that gives the output, for a table that does not decrease; outputs beyond the table's give the ends of the domain
        public double Invert(int channel, double output)
        {
            double[] v = values[Math.Min(channel, components - 1)];
            if (output <= v[0])
            {
                return domainMinimum;
            }
            if (output >= v[length - 1])
            {
                return domainMaximum;
            }
            int low = 0;
            int high = length - 1;
            while (high - low > 1)
            {
                int mid = (low + high) / 2;
                if (v[mid] <= output)
                {
                    low = mid;
                }
                else
                {
                    high = mid;
                }
            }
            double f = v[high] > v[low] ? (output - v[low]) / (v[high] - v[low]) : 0.0;
            double t = (low + f) / (length - 1);
            return domainMinimum + t * (domainMaximum - domainMinimum);
        }

        public void Apply(double[] rgb)
        {
            for (int c = 0; c < 3; ++c)
            {
                rgb[c] = Evaluate(c, rgb[c]);
            }
        }

        public void ApplyInverse(double[] rgb)
        {
            for (int c = 0; c < 3; ++c)
            {
                rgb[c] = Invert(c, rgb[c]);
            }
        }
    }
}
