// (not in pbrt-v4) woodmaterial.cs
//
// Wood: growth rings, the silk of the grain (the sheen that moves along the board as it is tilted) and a finish.
//
//   Texture "rings" "float" "bercon_wood" "string woodtype" "linear" "float size" 3
//   Material "wood" "texture ring" "rings" "string finish" "oiled"
//
// The grain of wood is a bundle of parallel fibres (the cells of the tree), and a polished board shows what a tiger's eye shows: the light reflected by the
// fibres is a band across the board that moves as the board is tilted (chatoyance, "silk"). This is the chatoyant material (chatoyant.cs, the SGGX distribution of
// the fibres of Heitz et al. 2015) with the colours of wood: the fibres and the body are each mixed between the early wood (the pale, wide ring of the spring) and the
// late wood (the dark, narrow ring of the summer) by the float texture "ring" (0 early wood, 1 late wood; the "bercon_wood" float texture of texture_bercon_wood.cs gives
// the rings of a log, cut as the plank is), so the rings come out in the colour and in the sheen. The fibres run along dpdu of the surface unless "fibre" gives a direction.
//
//   ring                      float texture, 0 to 1 (0.5)
//   earlywood, latewood       the diffuse body of the two woods (0.78 0.56 0.32 and 0.45 0.26 0.10: oak)
//   earlyfibre, latefibre     the colour of the light that the fibres reflect (0.58 0.40 0.21 and 0.34 0.19 0.07)
//   fibre                     the direction of the grain in the scene (default: along dpdu)
//   curl                      a float texture, the angle in degrees by which the fibres wander from the grain (the curl of a curly maple or a flame figure: a noise
//                             of some 12 degrees gives the stripes across the board that change with the angle of the view)
//   fibreroughness            the spread of the fibres (0.25; 0.1 a close silky grain, 0.4 a coarse one)
//   finish                    "raw" (surface roughness 0.35), "oiled" (0.12), "varnish" (0: a polished coat), or "surfaceroughness" for any value
//   eta                       the index of the coat or the cell wall (1.53)
// Everything else is the chatoyant material's: "maxdepth", "nsamples", "remaproughness", "displacement", "normalmap". Wood does not fluoresce here, and no
// layer of varnish with its own colour is modelled (an amber shellac is the "eta" and the tint of the fibres).

using System;
using System.Collections.Generic;

namespace pbrt
{
    public static class WoodMaterial
    {
        public static Material Create(TextureParameterDictionary parameters, Image normalMap, FileLoc loc)
        {
            string finish = parameters.GetOneString("finish", "oiled");
            Float defaultRoughness;
            if (finish == "raw")
            {
                defaultRoughness = 0.35f;
            }
            else if (finish == "oiled")
            {
                defaultRoughness = 0.12f;
            }
            else if (finish == "varnish")
            {
                defaultRoughness = 0f;
            }
            else
            {
                ErrorExit(loc, "\"wood\": \"finish\" is \"raw\", \"oiled\" or \"varnish\".");
                return null;
            }
            Float eta = parameters.GetOneFloat("eta", 1.53f);
            if (!(eta >= 1))
            {
                ErrorExit(loc, "\"wood\": \"eta\" must be at least 1.");
            }
            FloatTexture ring = parameters.GetFloatTexture("ring", 0.5f);
            SpectrumTexture earlyBody = LuxMaterial.SpectrumParameter(parameters, "earlywood", 0.78f, 0.56f, 0.32f);
            SpectrumTexture lateBody = LuxMaterial.SpectrumParameter(parameters, "latewood", 0.45f, 0.26f, 0.10f);
            SpectrumTexture earlyFibre = LuxMaterial.SpectrumParameter(parameters, "earlyfibre", 0.58f, 0.40f, 0.21f);
            SpectrumTexture lateFibre = LuxMaterial.SpectrumParameter(parameters, "latefibre", 0.34f, 0.19f, 0.07f);
            List<Float> direction = parameters.GetFloatArray("fibre");
            bool hasFibre = direction.Count == 3;
            Vector3f fibre = hasFibre ? new Vector3f(direction[0], direction[1], direction[2]) : new Vector3f(1, 0, 0);
            if (hasFibre && LengthSquared(fibre) == 0)
            {
                ErrorExit(loc, "\"wood\": \"fibre\" needs a direction.");
            }
            Float surfaceRoughness = parameters.GetOneFloat("surfaceroughness", defaultRoughness);
            return new ChatoyantMaterial(eta, parameters.GetFloatTexture("fibreroughness", 0.25f), parameters.GetFloatTexture("curl", 0f),
                                         new FloatConstantTexture(surfaceRoughness), parameters.GetOneBool("remaproughness", true),
                                         new SpectrumMixTexture(earlyFibre, lateFibre, ring), new SpectrumMixTexture(earlyBody, lateBody, ring), hasFibre,
                                         hasFibre ? Normalize(fibre) : fibre, parameters.GetOneInt("maxdepth", 10), parameters.GetOneInt("nsamples", 1),
                                         parameters.GetFloatTextureOrNull("displacement"), normalMap);
        }
    }
}
