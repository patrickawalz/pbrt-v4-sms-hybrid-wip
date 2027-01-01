// (not in pbrt-v4) glazematerial.cs
//
// A ceramic glaze: a layer of glass over a body, with its crackle.
//
//   MakeNamedMaterial "clay" "string type" "diffuse" "rgb reflectance" [0.75 0.65 0.5]
//   Material "glaze" "string base" "clay" "rgb absorption" [0.9 0.4 0.05] "texture thickness" "pools" "float cracklescale" 14 "float crackfraction" 0.6
//
// The glaze is the wet material's film (wetmaterial.cs, the layer stack of layerstack.cs) with the glass of a glaze in it: a dielectric of index 1.5 (an
// enamel 1.55) over the "base", with the thickness of the glaze (a float texture) and its "absorption" tint (a spectrum texture between 0 and 1 per unit of thickness, the wet material's: the light is taken as exp(-absorption thickness), so that
// the glaze is deeper in colour where it has pooled, in the hollows and the runs: give a noise texture to "thickness" for the pools). The base is any named
// material: a clay body (diffuse), a metal (a lustre or a metallic glaze: a copper or gold conductor under the glass), a thin film (an iridescent lustre
// glaze: the "thinfilm" material), a glossy one.
// The crackle (crazing: the fine network of cracks of a glaze that has shrunk more than its body) is the edges of a Voronoi pattern of the uv of the surface:
// "cracklescale" (0: none; the number of cells per unit of uv), "crackwidth" (0.03, the width of a crack in that pattern), "crackfraction" (0.6: the share of the
// edges that are cracks, as the network is not closed) and "crackcolor" (the stain of the crack, 0.18 0.13 0.08: tea or ink in the cracks of a crazed glaze,
// which is how it is made visible). In a crack the surface is the bare diffuse stain, without the glass. The default "roughness" (0.02), "thickness" (1: the glaze is one unit of absorption deep),
// "absorption" (0) and "eta" (1.5), "remaproughness", "polarisedinside", "maxdepth", "nsamples", "displacement" are those of the wet material.
// The polarised light is the wet material's (the glass reflection polarises it, the body depolarises it).

using System;

namespace pbrt
{
    // GlazeMaterial Definition
    public sealed unsafe class GlazeMaterial : LuxMaterial
    {
        private GlazeMaterial(WetMaterial film, Float crackleScale, Float crackWidth, Float crackFraction, SpectrumTexture crackColor, FloatTexture displacement, Image normalMap)
            : base(displacement, normalMap)
        {
            this.film = film;
            this.crackleScale = crackleScale;
            this.crackWidth = crackWidth;
            this.crackFraction = crackFraction;
            this.crackColor = crackColor;
        }

        public static string Name()
        {
            return "GlazeMaterial";
        }

        protected override Material VolumeSource()
        {
            return film;
        }

        // A hash of two cell indices and the seed to [0, 1)
        private static Float Hash(int x, int y, uint salt)
        {
            uint h = (uint)x * 0x9E3779B1u ^ ((uint)y * 0x85EBCA6Bu + salt * 0xC2B2AE35u);
            h ^= h >> 15;
            h *= 0x2C1B3C6Du;
            h ^= h >> 12;
            h *= 0x297A2D39u;
            h ^= h >> 15;
            return (h >> 8) * (1f / 16777216f);
        }

        // Whether the uv is in a crack: the nearest two points of a jittered grid and the hash of the edge that they share
        public static bool InCrack(Float u, Float v, Float scale, Float width, Float fraction)
        {
            if (scale <= 0)
            {
                return false;
            }
            Float x = u * scale, y = v * scale;
            int cx = (int)std.floor(x), cy = (int)std.floor(y);
            Float best1 = Float.MaxValue, best2 = Float.MaxValue;
            int id1x = 0, id1y = 0, id2x = 0, id2y = 0;
            for (int j = -1; j <= 1; ++j)
            {
                for (int i = -1; i <= 1; ++i)
                {
                    int nx = cx + i, ny = cy + j;
                    Float px = nx + 0.15f + 0.7f * Hash(nx, ny, 1), py = ny + 0.15f + 0.7f * Hash(nx, ny, 2);
                    Float d = (Float)std.sqrt((x - px) * (x - px) + (y - py) * (y - py));
                    if (d < best1)
                    {
                        best2 = best1; id2x = id1x; id2y = id1y;
                        best1 = d; id1x = nx; id1y = ny;
                    }
                    else if (d < best2)
                    {
                        best2 = d; id2x = nx; id2y = ny;
                    }
                }
            }
            if (best2 - best1 >= width)
            {
                return false;
            }
            int ax = std.min(id1x, id2x), bx = std.max(id1x, id2x);
            int ay = id1x <= id2x ? id1y : id2y, by = id1x <= id2x ? id2y : id1y;
            return Hash(ax * 31 + ay, bx * 17 + by, 3) < fraction;
        }

        public override BSDF GetBSDF(MaterialEvalContext ctx, ref SampledWavelengths lambda)
        {
            if (InCrack(ctx.uv.x, ctx.uv.y, crackleScale, crackWidth, crackFraction))
            {
                SampledSpectrum r = pbrt.Clamp(crackColor.Evaluate(ctx, lambda), 0, 1);
                return new BSDF(ctx.n, ctx.ns, ctx.dpdus, new DiffuseBxDF(r));
            }
            return film.GetBSDF(ctx, ref lambda);
        }

        public override string ToString()
        {
            return "[ GlazeMaterial ]";
        }

        public static GlazeMaterial Create(System.Collections.Generic.IDictionary<string, Material> namedMaterials, TextureParameterDictionary parameters, Image normalMap,
                                           FileLoc loc)
        {
            WetMaterial film = WetMaterial.CreateGlaze(namedMaterials, parameters, normalMap, loc);
            Float scale = parameters.GetOneFloat("cracklescale", 0f), width = parameters.GetOneFloat("crackwidth", 0.03f), fraction = parameters.GetOneFloat("crackfraction", 0.6f);
            if (scale < 0 || width < 0 || fraction < 0 || fraction > 1)
            {
                ErrorExit(loc, "\"glaze\": \"cracklescale\" and \"crackwidth\" are not negative and \"crackfraction\" is between 0 and 1.");
            }
            return new GlazeMaterial(film, scale, width, fraction, SpectrumParameter(parameters, "crackcolor", 0.18f, 0.13f, 0.08f), parameters.GetFloatTextureOrNull("displacement"), normalMap);
        }

        private WetMaterial film;
        private Float crackleScale, crackWidth, crackFraction;
        private SpectrumTexture crackColor;
    }
}
