// Port of Intel Open Path Guiding Library (Open PGL), openpgl/data/PathSegmentData.h and PGLPathSegmentData of openpgl/include/openpgl/data.h
// Copyright 2020 Intel Corporation
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Globalization;
using static openpgl.Common;

namespace openpgl
{
    // PGLPathSegmentData
    public struct PathSegmentData
    {
        // The starting position of the path segment (on a surface or inside a volume)
        public Vector3 position;
        // The direction to the starting position of the next path segment
        public Vector3 directionIn;
        // The direction to the starting position of the previous path segment
        public Vector3 directionOut;
        // The surface normal at the current position. Inside volumes normal can be an arbritray valid direction.
        public Vector3 normal;
        // If the corrent segment starts inside a volume
        public bool volumeScatter;
        // The PDF of sampling directionIn at position towards the next segment
        public float pdfDirectionIn;
        // If the scattering interaction at position was a delta Dirac (e.g., perfect mirror or glass).
        public bool isDelta;
        // The BSDF*cos or phase function evaluation at position for the out-going direction directionOut and the incoming direction directionIn divided by the sampling
        // PDF pdfDirectionIn.
        public Vector3 scatteringWeight;
        // The transmittance from the current position to the position of the next segment divided by the corresponding distance sampling PDF.
        public Vector3 transmittanceWeight;
        // the direct contribution (i.e., emission) at position into directionOut
        public Vector3 directContribution;
        // The MIS weight which would be applied to directContribution (e.g., miWeight = bsdfPDF^2/(bsdfPDF^2+neePDF^2)).
        public float miWeight;
        // The contribution which is scattered at position into directionOut. There can be multiple source us such contribution (sub-surface-scattering (dipole) or scattered
        // NEE).
        public Vector3 scatteredContribution;
        // The probability to survive Russian roulette
        public float russianRouletteSurvivalProbability;
        // BSDF information
        // The refractive index (eta) of the material at position.
        public float eta;
        // The roughness of the material (e.g., GGX roughness on surfaces and mean cosine in volumes).
        public float roughness;

        // (the default member initializers of the C++ struct)
        public static PathSegmentData Create()
        {
            PathSegmentData psd = new PathSegmentData();
            psd.position = new Vector3(0.0f, 0.0f, 0.0f);
            psd.directionIn = new Vector3(0.0f, 1.0f, 0.0f);
            psd.directionOut = new Vector3(1.0f, 0.0f, 0.0f);
            psd.normal = new Vector3(0.0f, 0.0f, 1.0f);
            psd.volumeScatter = false;
            psd.pdfDirectionIn = 1.0f;
            psd.isDelta = false;
            psd.scatteringWeight = new Vector3(1.0f, 1.0f, 1.0f);
            psd.transmittanceWeight = new Vector3(1.0f, 1.0f, 1.0f);
            psd.directContribution = new Vector3(0.0f, 0.0f, 0.0f);
            psd.miWeight = 1.0f;
            psd.scatteredContribution = new Vector3(0.0f, 0.0f, 0.0f);
            psd.russianRouletteSurvivalProbability = 1.0f;
            psd.eta = 1.0f;
            psd.roughness = 1.0f;
            return psd;
        }
    }

    public static class PathSegmentDataFunctions
    {
        public static float OPENPGL_SPECTRUM_TO_FLOAT(Vector3 spectrum)
        {
            // return (spectrum[0] + spectrum[1] + spectrum[2] ) / 3.0f;
            return MathF.Max(spectrum[0], MathF.Max(spectrum[1], spectrum[2]));
        }

        public static bool isValid(in PathSegmentData psd)
        {
            bool valid = true;
            valid = valid && isvalid(psd.position.x);
            valid = valid && isvalid(psd.position.y);
            valid = valid && isvalid(psd.position.z);
            OPENPGL_ASSERT(valid);

            valid = valid && isvalid(psd.directionIn.x);
            valid = valid && psd.directionIn.x <= 1.0f && psd.directionIn.x >= -1.0f;
            valid = valid && isvalid(psd.directionIn.y);
            valid = valid && psd.directionIn.y <= 1.0f && psd.directionIn.y >= -1.0f;
            valid = valid && isvalid(psd.directionIn.z);
            valid = valid && psd.directionIn.z <= 1.0f && psd.directionIn.z >= -1.0f;
            OPENPGL_ASSERT(valid);

            valid = valid && isvalid(psd.directionOut.x);
            valid = valid && psd.directionOut.x <= 1.0f && psd.directionOut.x >= -1.0f;
            valid = valid && isvalid(psd.directionOut.y);
            valid = valid && psd.directionOut.y <= 1.0f && psd.directionOut.y >= -1.0f;
            valid = valid && isvalid(psd.directionOut.z);
            valid = valid && psd.directionOut.z <= 1.0f && psd.directionOut.z >= -1.0f;
            OPENPGL_ASSERT(valid);

            valid = valid && isvalid(psd.normal.x);
            valid = valid && psd.normal.x <= 1.0f && psd.normal.x >= -1.0f;
            valid = valid && isvalid(psd.normal.y);
            valid = valid && psd.normal.y <= 1.0f && psd.normal.y >= -1.0f;
            valid = valid && isvalid(psd.normal.z);
            valid = valid && psd.normal.z <= 1.0f && psd.normal.z >= -1.0f;
            OPENPGL_ASSERT(valid);

            valid = valid && isvalid(psd.pdfDirectionIn);
            valid = valid && psd.pdfDirectionIn >= 0.0f;
            OPENPGL_ASSERT(valid);

            valid = valid && isvalid(psd.scatteringWeight.x);
            valid = valid && psd.scatteringWeight.x >= 0.0f;
            valid = valid && isvalid(psd.scatteringWeight.y);
            valid = valid && psd.scatteringWeight.y >= 0.0f;
            valid = valid && isvalid(psd.scatteringWeight.z);
            valid = valid && psd.scatteringWeight.z >= 0.0f;
            OPENPGL_ASSERT(valid);

            valid = valid && isvalid(psd.transmittanceWeight.x);
            valid = valid && psd.transmittanceWeight.x >= 0.0f;
            valid = valid && isvalid(psd.transmittanceWeight.y);
            valid = valid && psd.transmittanceWeight.y >= 0.0f;
            valid = valid && isvalid(psd.transmittanceWeight.z);
            valid = valid && psd.transmittanceWeight.z >= 0.0f;
            OPENPGL_ASSERT(valid);

            valid = valid && isvalid(psd.directContribution.x);
            valid = valid && psd.directContribution.x >= 0.0f;
            valid = valid && isvalid(psd.directContribution.y);
            valid = valid && psd.directContribution.y >= 0.0f;
            valid = valid && isvalid(psd.directContribution.z);
            valid = valid && psd.directContribution.z >= 0.0f;
            OPENPGL_ASSERT(valid);

            valid = valid && isvalid(psd.scatteredContribution.x);
            valid = valid && psd.scatteredContribution.x >= 0.0f;
            valid = valid && isvalid(psd.scatteredContribution.y);
            valid = valid && psd.scatteredContribution.y >= 0.0f;
            valid = valid && isvalid(psd.scatteredContribution.z);
            valid = valid && psd.scatteredContribution.z >= 0.0f;
            OPENPGL_ASSERT(valid);

            valid = valid && isvalid(psd.miWeight);
            valid = valid && psd.miWeight >= 0.0f && psd.miWeight <= 1.0f;
            OPENPGL_ASSERT(valid);

            valid = valid && isvalid(psd.russianRouletteSurvivalProbability);
            valid = valid && psd.miWeight >= 0.0f && psd.russianRouletteSurvivalProbability <= 1.0f;
            OPENPGL_ASSERT(valid);

            valid = valid && isvalid(psd.eta);
            valid = valid && psd.eta >= 0.0f;
            OPENPGL_ASSERT(valid);

            valid = valid && isvalid(psd.roughness);
            valid = valid && psd.roughness >= 0.0f && psd.roughness <= 1.0f;
            OPENPGL_ASSERT(valid);

            return valid;
        }

        static string three(Vector3 v)
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            return v.x.ToString(c) + "\t " + v.y.ToString(c) + "\t " + v.z.ToString(c) + "\t ";
        }

        public static string toString(in PathSegmentData psd)
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            string ss = "PathSegmentData: ";
            ss += "pos = " + three(psd.position);
            ss += "\t dirIn = " + three(psd.directionIn);
            ss += "\t dirOut = " + three(psd.directionOut);
            ss += "\t normal = " + three(psd.normal);
            ss += "\t volume = " + (psd.volumeScatter ? "1" : "0");
            ss += "\t pdf = " + psd.pdfDirectionIn.ToString(c);
            ss += "\t delta = " + (psd.isDelta ? "1" : "0");
            ss += "\t scatteringWeight = " + three(psd.scatteringWeight);
            ss += "\t transmittanceWeight = " + three(psd.transmittanceWeight);
            ss += "\t directContribution = " + three(psd.directContribution);
            ss += "\t miWeight = " + psd.miWeight.ToString(c);
            ss += "\t scatteredContribution = " + three(psd.scatteredContribution);
            ss += "\t russianRouletteSurvivalProbability = " + psd.russianRouletteSurvivalProbability.ToString(c);
            ss += "\t eta = " + psd.eta.ToString(c);
            ss += "\t rough = " + psd.roughness.ToString(c);
            ss += "\n";
            return ss;
        }
    }
}
