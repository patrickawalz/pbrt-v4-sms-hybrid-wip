// Optimised Path Space Regularisation (Weier, Droske, Hanika, Weidlich, Vorba, EGSR 2021).
//
// The port of the reference implementation of the authors (the Mitsuba 2 fork: include/mitsuba/render/roughening/opsr_path.h
// and src/integrators/path_opsr_learnt.cpp, with the learnt attenuation factors of opsr_data.h in opsr_tables.cs). The
// algorithm of the paper: at each vertex of a path that is traced forward, the scattering function that next event estimation
// (and the sampling of the direction that finds a light) uses is roughened by the roughness that the path has accumulated
// (Equation 11 with the attenuation factors learnt per path type, Equations 13 and 14), while the path itself goes on with the
// unchanged scattering functions. The estimator is biased, by design, with the bias the learnt factors trade against variance
// ("opsr" below); it is made consistent by the bandwidth sequence of Section 4.2 ("opsrconsistent").
//
// Not in pbrt-v4. The options of the integrators "volpath" and "integralvolpath":
//   "string opsr"            "none" (default), "low", "moderate", "strong" or "aggressive": the learnt set of attenuation factors
//   "bool opsrall"           the reference implementation's "regularise_all": every vertex uses the regularised function for the
//                            path as well (no second sample, a little more bias)
//   "float opsrconsistent"   lambda of Section 4.2, in (0, 1/2): the roughening above the roughness of the vertex shrinks as
//                            n^-lambda with the index n of the sample of the pixel (0: off)

using System;
using System.Runtime.CompilerServices;

namespace pbrt
{
    // The set of attenuation factors and the options of the regularisation of the scene
    public sealed class OpsrSettings
    {
        public string strength;
        public bool regulariseAll;
        public Float consistentLambda;
        // The factors of the path types of 2, 3, 4 and 5 vertices
        public float[][] tables;
    }

    public static class Opsr
    {
        // The number of levels that the roughness of a vertex is quantised to (Q of Section 4.4; "roughness_res" of the reference)
        public const int RoughnessResolution = 4;

        // The longest path type that a table holds
        public const int LongestTable = 5;

        // Null where the scene does not regularise
        public static OpsrSettings settings;

        // The index (from one) of the sample of the pixel that the thread is on, for "opsrconsistent"
        [ThreadStatic]
        public static int sampleNumber;

        public static bool Active { get { return settings != null; } }

        public static void Disable()
        {
            settings = null;
        }

        public static void Configure(string integratorName, ParameterDictionary parameters, FileLoc loc)
        {
            settings = null;
            string strength = parameters.GetOneString("opsr", "none");
            if (strength == "none")
            {
                return;
            }
            OpsrSettings made = new OpsrSettings();
            made.strength = strength;
            if (strength == "low")
            {
                made.tables = new float[][] { OpsrTables.Low2d, OpsrTables.Low3d, OpsrTables.Low4d, OpsrTables.Low5d };
            }
            else if (strength == "moderate")
            {
                made.tables = new float[][] { OpsrTables.Moderate2d, OpsrTables.Moderate3d, OpsrTables.Moderate4d, OpsrTables.Moderate5d };
            }
            else if (strength == "strong")
            {
                made.tables = new float[][] { OpsrTables.Strong2d, OpsrTables.Strong3d, OpsrTables.Strong4d, OpsrTables.Strong5d };
            }
            else if (strength == "aggressive")
            {
                made.tables = new float[][] { OpsrTables.Aggressive2d, OpsrTables.Aggressive3d, OpsrTables.Aggressive4d, OpsrTables.Aggressive5d };
            }
            else
            {
                ErrorExit(loc, StringPrintf("\"opsr\": \"%s\" is unknown. The learnt sets are \"low\", \"moderate\", \"strong\" and \"aggressive\" (\"none\" is off).", strength));
            }
            if (integratorName != "volpath" && integratorName != "integralvolpath")
            {
                ErrorExit(loc, StringPrintf("\"opsr\": the integrator \"%s\" does not regularise. The paper defines the regularisation for paths that are traced forward, with next event estimation: \"volpath\" and \"integralvolpath\".", integratorName));
            }
            if (parameters.GetOneBool("regularize", false))
            {
                ErrorExit(loc, "\"opsr\" replaces \"regularize\" (pbrt-v4's clamp of the roughness after the first non-specular bounce): use one of them.");
            }
            foreach (string option in new string[] { "nnee", "snee", "omvnee", "sms", "specularnee", "proxytracing", "mnee" })
            {
                if (parameters.GetOneBool(option, false))
                {
                    ErrorExit(loc, StringPrintf("\"opsr\" cannot be combined with \"%s\": that strategy connects through other surfaces than the vertex it starts from, with the unregularised scattering functions.", option));
                }
            }
            string version = parameters.GetOneString("version", "mis");
            if (version != "mis")
            {
                ErrorExit(loc, "\"opsr\" combines next event estimation with the scattering by the MIS weights of the paper: \"version\" must be \"mis\".");
            }
            made.regulariseAll = parameters.GetOneBool("opsrall", false);
            made.consistentLambda = parameters.GetOneFloat("opsrconsistent", 0f);
            if (made.consistentLambda < 0 || made.consistentLambda >= 0.5f)
            {
                ErrorExit(loc, "\"opsrconsistent\" is lambda of Section 4.2 of the paper, in (0, 1/2) for a two dimensional mollifier (0: off).");
            }
            settings = made;
        }

        // Conversion from the roughness alpha to the index of its level, for the quantisation Q (Section 4.4, logarithmic scale):
        // min(floor((2^sqrt(alpha) - 1)(Q + 1)), Q - 1) of the smaller of the two roughnesses of the vertex
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int RoughnessToBin(Vector2f roughness)
        {
            Float smallest = std.min(roughness.x, roughness.y);
            Float level = std.floor((std.pow(2f, std.sqrt(std.max<Float>(smallest, 0f))) - 1f) * (RoughnessResolution + 1));
            return (int)std.min<Float>(level, RoughnessResolution - 1);
        }

        // The roughening of the path of the vertex that the sample number n gives: the accumulated roughness h above the roughness of
        // the vertex itself shrinks as n^-lambda (Section 4.2)
        public static Vector2f Consistent(Vector2f accumulated, Vector2f own)
        {
            if (settings.consistentLambda <= 0 || sampleNumber <= 1)
            {
                return accumulated;
            }
            Float shrink = std.pow((Float)sampleNumber, -settings.consistentLambda);
            return new Vector2f(own.x + (accumulated.x - own.x) * shrink, own.y + (accumulated.y - own.y) * shrink);
        }
    }

    // The path of one camera ray: the roughness of each vertex that scattered (Path of path_opsr_learnt.cpp). The origin of the ray is
    // not a vertex. The vertex that a path ends in is the one that next event estimation is made at.
    public sealed class OpsrPath
    {
        [ThreadStatic]
        private static OpsrPath cached;

        // The path of the thread, empty
        public static OpsrPath Begin()
        {
            if (cached == null)
            {
                cached = new OpsrPath();
            }
            cached.count = 0;
            return cached;
        }

        public int Length { get { return count; } }

        public void Append(Vector2f roughness)
        {
            if (count == vertices.Length)
            {
                Array.Resize(ref vertices, count * 2);
            }
            vertices[count] = roughness;
            count++;
        }

        // The roughness of the last vertex as the path goes on (the roughness of the sampled lobe), or of another layer of it
        public void SetLast(Vector2f roughness)
        {
            vertices[count - 1] = roughness;
        }

        // The accumulated roughness along a path of any length (Equation 14 of the paper, get_roughening_opsr of the reference): the
        // factors of the table of the first five vertices (the longest type that is learnt), then the roughness of those five as one
        // virtual vertex that starts the next five
        public Vector2f Accumulated()
        {
            // The direct illumination
            if (count == 1)
            {
                return vertices[count - 1];
            }
            // The number of vertices already processed
            int processed = 0;
            // The attenuation factor of the first subpath
            Float attenuation = Factor(count, 0, false, default);
            // The first vertex of the path is kept apart, to be updated with the virtual roughness of the paths that are longer
            Vector2f virtualRoughness = vertices[0];
            while (true)
            {
                Vector2f accumulated = new Vector2f(1, 1);
                if (count - processed <= Opsr.LongestTable)
                {
                    // The base case: the virtual roughness for the first vertex
                    accumulated = Multiply(accumulated, 1 - attenuation * virtualRoughness.x, 1 - attenuation * virtualRoughness.y);
                    for (int i = processed + 1; i < count - 1; i++)
                    {
                        accumulated = Multiply(accumulated, 1 - attenuation * vertices[i].x, 1 - attenuation * vertices[i].y);
                    }
                    accumulated = Multiply(accumulated, 1 - vertices[count - 1].x, 1 - vertices[count - 1].y);
                    return new Vector2f(1 - accumulated.x, 1 - accumulated.y);
                }
                // Five vertices are accumulated into the roughness of one that is virtual
                int lastIndex = processed + 4;
                for (int i = processed; i < lastIndex; i++)
                {
                    accumulated = Multiply(accumulated, 1 - attenuation * vertices[i].x, 1 - attenuation * vertices[i].y);
                }
                accumulated = Multiply(accumulated, 1 - vertices[lastIndex].x, 1 - vertices[lastIndex].y);
                processed += 4;
                virtualRoughness = new Vector2f(1 - accumulated.x, 1 - accumulated.y);
                // The factor of the next subpath
                attenuation = Factor(count - processed, lastIndex, true, virtualRoughness);
            }
        }

        private static Vector2f Multiply(Vector2f a, Float x, Float y)
        {
            return new Vector2f(a.x * x, a.y * y);
        }

        // The attenuation factor of the subpath that starts at a vertex, of up to five vertices (get_roughening_attenuation_factor_5d)
        private Float Factor(int size, int start, bool virtualStart, Vector2f virtualRoughness)
        {
            int length = Math.Min(size, Opsr.LongestTable);
            int index = 0;
            int weight = 1;
            for (int i = start; i < start + length; i++)
            {
                if (i == start && virtualStart)
                {
                    // The virtual roughness takes the place of the first vertex if a roughness was accumulated
                    index += Opsr.RoughnessToBin(virtualRoughness);
                }
                else
                {
                    index += weight * Opsr.RoughnessToBin(vertices[i]);
                }
                weight *= Opsr.RoughnessResolution;
            }
            return Opsr.settings.tables[length - 2][index];
        }

        private Vector2f[] vertices = new Vector2f[16];
        private int count;
    }
}
