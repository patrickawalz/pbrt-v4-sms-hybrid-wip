// Port of Intel Open Path Guiding Library (Open PGL), openpgl/device/Device.h, as Device<8> (PGL_DEVICE_TYPE_CPU_8)
// Copyright 2020 Intel Corporation
// SPDX-License-Identifier: Apache-2.0
//
// The C++ device limits the threads of TBB to numThreads; here the parallel loops of the library run on the .NET thread pool, and the number is kept
// only. Of the three fields of the C++ (parallax-aware VMM, VMM without parallax compensation, directional quadtree) this port has the first, the
// default of the library.

using System;
using System.IO;

namespace openpgl
{
    public abstract class IDevice
    {
        public abstract ISurfaceVolumeField newField(PGLFieldArguments args);

        public abstract ISurfaceVolumeField newFieldFromFile(string fieldFileName);
    }

    public class Device : IDevice
    {
        ulong m_numThreads = 0;

        public Device(ulong numThreads = 0)
        {
            if (numThreads == 0)
            {
                m_numThreads = (ulong)Environment.ProcessorCount;
            }
            else
            {
                m_numThreads = Math.Min(numThreads, (ulong)Environment.ProcessorCount);
            }
        }

        public ulong getNumThreads()
        {
            return m_numThreads;
        }

        public override ISurfaceVolumeField newField(PGLFieldArguments args)
        {
            ISurfaceVolumeField gField;
            if (args.spatialStructureType == PGL_SPATIAL_STRUCTURE_TYPE.PGL_SPATIAL_STRUCTURE_KDTREE &&
                args.directionalDistributionType == PGL_DIRECTIONAL_DISTRIBUTION_TYPE.PGL_DIRECTIONAL_DISTRIBUTION_PARALLAX_AWARE_VMM)
            {
                Field.Settings gFieldSettings = new Field.Settings();
                gFieldSettings.settings.decayOnSpatialSplit = 0.25f;
                gFieldSettings.settings.deterministic = args.deterministic;
                gFieldSettings.settings.varianceBasedVSP = args.varianceBasedVSP;
                gFieldSettings.debugSettings.fitRegions = args.debugArguments.fitRegions;

                PGLKDTreeArguments spatialSturctureArguments = args.spatialSturctureArguments;
                gFieldSettings.settings.useStochasticNNLookUp = spatialSturctureArguments.knnLookup;
                gFieldSettings.settings.useISNNLookUp = spatialSturctureArguments.isKnnLookup;
                gFieldSettings.settings.spatialSubdivBuilderSettings.minSamples = spatialSturctureArguments.minSamples;
                gFieldSettings.settings.spatialSubdivBuilderSettings.maxSamples = spatialSturctureArguments.maxSamples;
                gFieldSettings.settings.spatialSubdivBuilderSettings.maxDepth = spatialSturctureArguments.maxDepth;
                gFieldSettings.settings.spatialSubdivBuilderSettings.illuminationAware = spatialSturctureArguments.illuminationAware;

                PGLVMMFactoryArguments directionalDistributionArguments = args.directionalDistributionArguments;
                gFieldSettings.distributionFactorySettings.weightedEMCfg.initK = directionalDistributionArguments.initK;
                gFieldSettings.distributionFactorySettings.weightedEMCfg.initKappa = directionalDistributionArguments.initKappa;
                gFieldSettings.distributionFactorySettings.weightedEMCfg.maxK = directionalDistributionArguments.maxK;
                gFieldSettings.distributionFactorySettings.weightedEMCfg.maxEMIterrations = directionalDistributionArguments.maxEMIterrations;
                gFieldSettings.distributionFactorySettings.weightedEMCfg.maxKappa = directionalDistributionArguments.maxKappa;
                gFieldSettings.distributionFactorySettings.weightedEMCfg.maxMeanCosine = VMM.KappaToMeanCosine(gFieldSettings.distributionFactorySettings.weightedEMCfg.maxKappa);
                gFieldSettings.distributionFactorySettings.weightedEMCfg.convergenceThreshold = directionalDistributionArguments.convergenceThreshold;
                gFieldSettings.distributionFactorySettings.weightedEMCfg.weightPrior = directionalDistributionArguments.weightPrior;
                gFieldSettings.distributionFactorySettings.weightedEMCfg.meanCosinePriorStrength = directionalDistributionArguments.meanCosinePriorStrength;
                gFieldSettings.distributionFactorySettings.weightedEMCfg.meanCosinePrior = directionalDistributionArguments.meanCosinePrior;

                gFieldSettings.distributionFactorySettings.splittingThreshold = directionalDistributionArguments.splittingThreshold;
                gFieldSettings.distributionFactorySettings.mergingThreshold = directionalDistributionArguments.mergingThreshold;
                gFieldSettings.distributionFactorySettings.partialReFit = directionalDistributionArguments.partialReFit;
                gFieldSettings.distributionFactorySettings.maxSplitItr = directionalDistributionArguments.maxSplitItr;
                gFieldSettings.distributionFactorySettings.useSplitAndMerge = directionalDistributionArguments.useSplitAndMerge;
                gFieldSettings.distributionFactorySettings.minSamplesForSplitting = directionalDistributionArguments.minSamplesForSplitting;
                gFieldSettings.distributionFactorySettings.minSamplesForPartialRefitting = directionalDistributionArguments.minSamplesForPartialRefitting;
                gFieldSettings.distributionFactorySettings.minSamplesForMerging = directionalDistributionArguments.minSamplesForMerging;

                gField = new SurfaceVolumeField(gFieldSettings);
            }
            else
            {
                throw new Exception("error: unrecognized field type");
            }
            return gField;
        }

        public override ISurfaceVolumeField newFieldFromFile(string fieldFileName)
        {
            using (BinaryReader stream = new BinaryReader(File.OpenRead(fieldFileName)))
            {
                int size = SurfaceVolumeField.FIELD_FILE_HEADER_STRING.Length + 1;
                byte[] buf = stream.ReadBytes(size);
                if (buf.Length != size)
                {
                    throw new Exception("error: invalid file header");
                }

                PGL_SPATIAL_STRUCTURE_TYPE spatialStructureType = (PGL_SPATIAL_STRUCTURE_TYPE)stream.ReadInt32();
                PGL_DIRECTIONAL_DISTRIBUTION_TYPE directionalDistributionType = (PGL_DIRECTIONAL_DISTRIBUTION_TYPE)stream.ReadInt32();

                ISurfaceVolumeField gField;
                if (spatialStructureType == PGL_SPATIAL_STRUCTURE_TYPE.PGL_SPATIAL_STRUCTURE_KDTREE &&
                    directionalDistributionType == PGL_DIRECTIONAL_DISTRIBUTION_TYPE.PGL_DIRECTIONAL_DISTRIBUTION_PARALLAX_AWARE_VMM)
                {
                    gField = new SurfaceVolumeField();
                }
                else
                {
                    throw new Exception("error: unrecognized field type");
                }
                gField.deserialize(stream);
                return gField;
            }
        }
    }
}
