// Port of Intel Open Path Guiding Library (Open PGL), openpgl/field/SurfaceVolumeField.h and ISurfaceVolumeField.h, with the parallax-aware VMM
// sampling distributions
// Copyright 2020 Intel Corporation
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.Text;

namespace openpgl
{
    public abstract class ISurfaceVolumeField
    {
        public abstract ISurfaceSamplingDistribution newSurfaceSamplingDistribution();

        public abstract bool initSurfaceSamplingDistribution(ISurfaceSamplingDistribution surfaceSamplingDistribution, Vector3 position, ref float sample1D);

        public abstract IVolumeSamplingDistribution newVolumeSamplingDistribution();

        public abstract bool initVolumeSamplingDistribution(IVolumeSamplingDistribution volumeSamplingDistribution, Vector3 position, ref float sample1D);

        public abstract void setSceneBounds(BBox sceneBounds);

        public abstract BBox getSceneBounds();

        public abstract void updateField(SampleDataStorage.SampleContainer samplesSurface, SampleDataStorage.SampleContainer samplesVolume);

        public abstract void updateFieldSurface(SampleDataStorage.SampleContainer samplesSurface);

        public abstract void updateFieldVolume(SampleDataStorage.SampleContainer samplesVolume);

        public abstract void resetField();

        public abstract PGL_SPATIAL_STRUCTURE_TYPE getSpatialStructureType();

        public abstract PGL_DIRECTIONAL_DISTRIBUTION_TYPE getDirectionalDistributionType();

        public abstract ulong getIteration();

        public abstract void serialize(BinaryWriter os);

        public abstract void deserialize(BinaryReader stream);

        public abstract bool validate(bool checkSurface, bool checkVolume);

        public abstract void storeToFile(string fieldFileName);

        public abstract bool Equals(ISurfaceVolumeField b);

        public abstract FieldStatistics getSurfaceStatistics();

        public abstract FieldStatistics getVolumeStatistics();
    }

    public class SurfaceVolumeField : ISurfaceVolumeField
    {
        public const string FIELD_FILE_HEADER_STRING = "OPENPGL_" + Version.OPENPGL_VERSION_STRING + "_FIELD";

        public SurfaceVolumeField()
        {
            m_surfaceField = new Field();
            m_volumeField = new Field();
        }

        public SurfaceVolumeField(Field.Settings settings)
        {
            m_surfaceField = new Field(settings);
            m_volumeField = new Field(settings);
            m_surfaceField.setIsSurface(true);
            m_volumeField.setIsSurface(false);
        }

        public override ISurfaceSamplingDistribution newSurfaceSamplingDistribution()
        {
            return new VMMSurfaceSamplingDistribution();
        }

        public override bool initSurfaceSamplingDistribution(ISurfaceSamplingDistribution surfaceSamplingDistribution, Vector3 position, ref float sample1D)
        {
            VMMSurfaceSamplingDistribution _surfaceSamplingDistribution = (VMMSurfaceSamplingDistribution)surfaceSamplingDistribution;
            uint id = ~0u;
            Region region = m_surfaceField.getRegion(position, ref sample1D, ref id);
            if (region == null || !region.valid || !region.initialized)
            {
                return false;
            }
            _surfaceSamplingDistribution.init(region.distribution, position);
            _surfaceSamplingDistribution.setId(id);
            _surfaceSamplingDistribution.setRegion(region);
            return true;
        }

        public override IVolumeSamplingDistribution newVolumeSamplingDistribution()
        {
            return new VMMVolumeSamplingDistribution();
        }

        public override bool initVolumeSamplingDistribution(IVolumeSamplingDistribution volumeSamplingDistribution, Vector3 position, ref float sample1D)
        {
            VMMVolumeSamplingDistribution _volumeSamplingDistribution = (VMMVolumeSamplingDistribution)volumeSamplingDistribution;
            uint id = ~0u;
            Region region = m_volumeField.getRegion(position, ref sample1D, ref id);
            if (region == null || !region.valid || !region.initialized)
            {
                return false;
            }
            _volumeSamplingDistribution.init(region.getDistribution(position), position);
            _volumeSamplingDistribution.setId(id);
            _volumeSamplingDistribution.setRegion(region);
            return true;
        }

        public override void setSceneBounds(BBox sceneBounds)
        {
            BBox scaledSceneBounds = sceneBounds;
            // (as in the C++: enlarge_by returns the enlarged box, which is not kept, so the bounds are set as given)
            scaledSceneBounds.enlarge_by(1.01f);
            m_surfaceField.setSceneBounds(scaledSceneBounds);
            m_volumeField.setSceneBounds(scaledSceneBounds);
        }

        public override BBox getSceneBounds()
        {
            BBox sceneBounds = m_surfaceField.getSceneBounds();
            sceneBounds.extend(m_volumeField.getSceneBounds());
            return sceneBounds;
        }

        public override void updateField(SampleDataStorage.SampleContainer samplesSurface, SampleDataStorage.SampleContainer samplesVolume)
        {
            if (samplesSurface.samples.size() > 0)
            {
                if (!m_surfaceField.isInitialized())
                {
                    m_surfaceField.buildField(samplesSurface);
                }
                else
                {
                    m_surfaceField.updateField(samplesSurface);
                }
            }
            if (samplesVolume.samples.size() > 0)
            {
                if (!m_volumeField.isInitialized())
                {
                    m_volumeField.buildField(samplesVolume);
                }
                else
                {
                    m_volumeField.updateField(samplesVolume);
                }
            }
            m_iteration++;
        }

        public override void updateFieldSurface(SampleDataStorage.SampleContainer samplesSurface)
        {
            if (samplesSurface.samples.size() > 0)
            {
                if (!m_surfaceField.isInitialized())
                {
                    m_surfaceField.buildField(samplesSurface);
                }
                else
                {
                    m_surfaceField.updateField(samplesSurface);
                }
            }
            m_iteration++;
        }

        public override void updateFieldVolume(SampleDataStorage.SampleContainer samplesVolume)
        {
            if (samplesVolume.samples.size() > 0)
            {
                if (!m_volumeField.isInitialized())
                {
                    m_volumeField.buildField(samplesVolume);
                }
                else
                {
                    m_volumeField.updateField(samplesVolume);
                }
            }
            m_iteration++;
        }

        public override void resetField()
        {
            m_iteration = 0;
            m_totalSPP = 0;
            m_surfaceField.resetField();
            m_volumeField.resetField();
        }

        public override PGL_SPATIAL_STRUCTURE_TYPE getSpatialStructureType()
        {
            return KDTreePartitionBuilder.SPATIAL_STRUCTURE_TYPE;
        }

        public override PGL_DIRECTIONAL_DISTRIBUTION_TYPE getDirectionalDistributionType()
        {
            return AdaptiveSplitAndMergeFactory.DIRECTIONAL_DISTRIBUTION_TYPE;
        }

        public override ulong getIteration()
        {
            return m_iteration;
        }

        public override void serialize(BinaryWriter os)
        {
            os.Write(m_iteration);
            os.Write(m_totalSPP);
            m_surfaceField.serialize(os);
            m_volumeField.serialize(os);
        }

        public override void deserialize(BinaryReader stream)
        {
            m_iteration = stream.ReadUInt64();
            m_totalSPP = stream.ReadUInt64();
            m_surfaceField.deserialize(stream);
            m_volumeField.deserialize(stream);
        }

        public override bool validate(bool checkSurface, bool checkVolume)
        {
            bool valid = true;
            if (m_surfaceField.isInitialized())
            {
                valid = valid & m_surfaceField.isValid();
            }
            if (m_volumeField.isInitialized())
            {
                valid = valid & m_volumeField.isValid();
            }
            return valid;
        }

        public override void storeToFile(string fieldFileName)
        {
            using (BinaryWriter os = new BinaryWriter(File.Create(fieldFileName)))
            {
                os.Write(Encoding.ASCII.GetBytes(FIELD_FILE_HEADER_STRING));
                os.Write((byte)0);
                os.Write((int)KDTreePartitionBuilder.SPATIAL_STRUCTURE_TYPE);
                os.Write((int)AdaptiveSplitAndMergeFactory.DIRECTIONAL_DISTRIBUTION_TYPE);
                serialize(os);
                os.Flush();
            }
        }

        public override bool Equals(ISurfaceVolumeField b)
        {
            bool equal = true;
            SurfaceVolumeField fieldB = b as SurfaceVolumeField;
            if (fieldB == null || m_iteration != fieldB.m_iteration || m_totalSPP != fieldB.m_totalSPP || !m_surfaceField.Equals(fieldB.m_surfaceField) ||
                !m_volumeField.Equals(fieldB.m_volumeField))
            {
                equal = false;
            }
            return equal;
        }

        public override FieldStatistics getSurfaceStatistics()
        {
            return m_surfaceField.getStatistics();
        }

        public override FieldStatistics getVolumeStatistics()
        {
            return m_volumeField.getStatistics();
        }

        ulong m_iteration = 0;
        ulong m_totalSPP = 0;
        Field m_surfaceField;
        Field m_volumeField;
    }
}
