// Port of Intel Open Path Guiding Library (Open PGL), openpgl/include/openpgl/config.h, types.h and the constants of common.h
// Copyright 2021 Intel Corporation
// SPDX-License-Identifier: Apache-2.0

namespace openpgl
{
    public static class Config
    {
        public const int PGL_VMM_MAX_COMPONENTS = 32;
        public const float PGL_VMM_MAX_KAPPA = 320000.0f;
        public const int PGL_TREE_MAX_SAMPLE_PER_LEAF = 32000;
    }

    public enum PGL_SPATIAL_STRUCTURE_TYPE
    {
        PGL_SPATIAL_STRUCTURE_KDTREE = 0
    }

    public enum PGL_DIRECTIONAL_DISTRIBUTION_TYPE
    {
        PGL_DIRECTIONAL_DISTRIBUTION_PARALLAX_AWARE_VMM = 0,
        PGL_DIRECTIONAL_DISTRIBUTION_QUADTREE,
        PGL_DIRECTIONAL_DISTRIBUTION_VMM
    }

    public enum PGL_DEVICE_TYPE
    {
        PGL_DEVICE_TYPE_CPU_4,
        PGL_DEVICE_TYPE_CPU_8,
        PGL_DEVICE_TYPE_NONE,
    }

    public class PGLKDTreeArguments
    {
        public bool knnLookup = true;
        public bool isKnnLookup = false;
        public ulong minSamples = 100;
        public ulong maxSamples = Config.PGL_TREE_MAX_SAMPLE_PER_LEAF;
        public ulong maxDepth = 32;
        // (illumination-aware subdivision, SignatureSTreeBuilder.cs: the fork's PGLKDTreeArguments) null: Open PGL's subdivision by
        // the number of samples
        public SignatureSTreeBuilder.Settings illuminationAware = null;
    }

    public class PGLVMMFactoryArguments
    {
        public PGLVMMFactoryArguments(ulong maxSamplesPerLeaf = Config.PGL_TREE_MAX_SAMPLE_PER_LEAF)
        {
            minSamplesForSplitting = (uint)(maxSamplesPerLeaf / 8);
            minSamplesForPartialRefitting = (uint)(maxSamplesPerLeaf / 8);
            minSamplesForMerging = (uint)(maxSamplesPerLeaf / 4);
        }

        // weighted EM arguments
        public ulong initK = Config.PGL_VMM_MAX_COMPONENTS / 2;

        public float initKappa = 5.0f;

        public ulong maxK = Config.PGL_VMM_MAX_COMPONENTS;

        public ulong maxEMIterrations = 100;

        public float maxKappa = Config.PGL_VMM_MAX_KAPPA;

        public float convergenceThreshold = 0.005f;

        // MAP prior parameters
        // weight prior
        public float weightPrior = 0.01f;

        // concentration/meanCosine prior
        public float meanCosinePriorStrength = 0.2f;

        public float meanCosinePrior = 0.0f;

        // adaptive split and merge arguments
        public bool useSplitAndMerge = true;

        public float splittingThreshold = 0.5f;
        public float mergingThreshold = 0.025f;

        public bool partialReFit = true;
        public uint maxSplitItr = 1;

        public uint32_t minSamplesForSplitting = Config.PGL_TREE_MAX_SAMPLE_PER_LEAF / 8;
        public uint32_t minSamplesForPartialRefitting = Config.PGL_TREE_MAX_SAMPLE_PER_LEAF / 8;
        public uint32_t minSamplesForMerging = Config.PGL_TREE_MAX_SAMPLE_PER_LEAF / 4;
    }

    public class PGLDebugArguments
    {
        public bool fitRegions = true;
    }

    public class PGLFieldArguments
    {
        public PGL_SPATIAL_STRUCTURE_TYPE spatialStructureType;
        public PGLKDTreeArguments spatialSturctureArguments;
        public PGL_DIRECTIONAL_DISTRIBUTION_TYPE directionalDistributionType;
        public PGLVMMFactoryArguments directionalDistributionArguments;
        // for debugging
        public bool deterministic = false;
        // (OPENPGL_VSP_GUIDING)
        public bool varianceBasedVSP = false;
        public PGLDebugArguments debugArguments = new PGLDebugArguments();

        // pglFieldArgumentsSetDefaults of openpgl/api/api.cpp. (This port has the parallax-aware VMM; PGL_DIRECTIONAL_DISTRIBUTION_QUADTREE and
        // PGL_DIRECTIONAL_DISTRIBUTION_VMM, the two other representations of the library, are not ported.)
        public static void pglFieldArgumentsSetDefaults(PGLFieldArguments fieldArguments, PGL_SPATIAL_STRUCTURE_TYPE spatialType, PGL_DIRECTIONAL_DISTRIBUTION_TYPE directionalType,
                                                        bool deterministic = false, ulong maxSamplesPerLeaf = Config.PGL_TREE_MAX_SAMPLE_PER_LEAF)
        {
            fieldArguments.spatialStructureType = PGL_SPATIAL_STRUCTURE_TYPE.PGL_SPATIAL_STRUCTURE_KDTREE;
            fieldArguments.spatialSturctureArguments = new PGLKDTreeArguments();
            fieldArguments.spatialSturctureArguments.maxSamples = maxSamplesPerLeaf;

            fieldArguments.deterministic = deterministic;
            fieldArguments.debugArguments.fitRegions = true;

            fieldArguments.directionalDistributionType = PGL_DIRECTIONAL_DISTRIBUTION_TYPE.PGL_DIRECTIONAL_DISTRIBUTION_PARALLAX_AWARE_VMM;
            fieldArguments.directionalDistributionArguments = new PGLVMMFactoryArguments(maxSamplesPerLeaf);
        }
    }
}
