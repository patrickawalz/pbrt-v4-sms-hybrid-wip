// Port of Intel Open Path Guiding Library (Open PGL), openpgl/data/SampleDataStorage.h
// Copyright 2020 Intel Corporation
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Globalization;
using System.IO;
using System.Text;
using static openpgl.Common;
using static openpgl.SampleDataFunctions;

namespace openpgl
{
    public class SampleDataStorage
    {
        public const string SAMPLE_DATA_STORAGE_FILE_HEADER_STRING = "OPENPGL_" + Version.OPENPGL_VERSION_STRING + "_SAMPLE_STORAGE";

        public class SampleContainer
        {
            public ConcurrentVector<SampleData> samples = new ConcurrentVector<SampleData>();
            public ConcurrentVector<ZeroValueSampleData> zeroValueSamples = new ConcurrentVector<ZeroValueSampleData>();
        }

        public SampleContainer m_surfaceContainer = new SampleContainer();
        public SampleContainer m_volumeContainer = new SampleContainer();

        public static SampleDataStorage newSampleDataStorage()
        {
            return new SampleDataStorage();
        }

        public static SampleDataStorage newSampleDataStorageFromFile(string sampleDataStorageFileName)
        {
            using (BinaryReader stream = new BinaryReader(File.OpenRead(sampleDataStorageFileName)))
            {
                int size = SAMPLE_DATA_STORAGE_FILE_HEADER_STRING.Length + 1;
                OPENPGL_ASSERT(size <= 256);
                byte[] buf = stream.ReadBytes(size);
                if (buf.Length != size)
                {
                    throw new Exception("error: invalid file header");
                }
                SampleDataStorage gSampleStorage = new SampleDataStorage();
                gSampleStorage.deserialize(stream);
                return gSampleStorage;
            }
        }

        public static void storeSampleDataStorageToFile(SampleDataStorage gSampleDataStorage, string sampleDataStorageFileName)
        {
            using (BinaryWriter os = new BinaryWriter(File.Create(sampleDataStorageFileName)))
            {
                os.Write(Encoding.ASCII.GetBytes(SAMPLE_DATA_STORAGE_FILE_HEADER_STRING));
                os.Write((byte)0);
                gSampleDataStorage.serialize(os);
                os.Flush();
            }
        }

        public void addSample(in SampleData sample)
        {
            if (isInsideVolume(sample))
            {
                m_volumeContainer.samples.push_back(sample);
            }
            else
            {
                m_surfaceContainer.samples.push_back(sample);
            }
        }

        public void addSamples(SampleData[] samples, int nSamples)
        {
            for (int i = 0; i < nSamples; i++)
            {
                addSample(samples[i]);
            }
        }

        public void addZeroValueSample(in ZeroValueSampleData sample)
        {
            if (isInsideVolume(sample))
            {
                m_volumeContainer.zeroValueSamples.push_back(sample);
            }
            else
            {
                m_surfaceContainer.zeroValueSamples.push_back(sample);
            }
        }

        public void addZeroValueSamples(ZeroValueSampleData[] samples, int nSamples)
        {
            for (int i = 0; i < nSamples; i++)
            {
                addZeroValueSample(samples[i]);
            }
        }

        public void reserveSurface(ulong size)
        {
            m_surfaceContainer.samples.reserve(size);
        }

        public ulong sizeSurface()
        {
            return m_surfaceContainer.samples.size();
        }

        public SampleData getSampleSurface(uint32_t idx)
        {
            OPENPGL_ASSERT(idx < m_surfaceContainer.samples.size());
            SampleData sd = new SampleData();
            if (idx < m_surfaceContainer.samples.size())
            {
                sd = m_surfaceContainer.samples[idx];
            }
            return sd;
        }

        public void clearSurface()
        {
            m_surfaceContainer.samples.clear();
        }

        public void sortSurface()
        {
            m_surfaceContainer.samples.sort(SampleDataCompare);
        }

        public void reserveVolume(ulong size)
        {
            m_volumeContainer.samples.reserve(size);
        }

        public ulong sizeVolume()
        {
            return m_volumeContainer.samples.size();
        }

        public SampleData getSampleVolume(uint32_t idx)
        {
            OPENPGL_ASSERT(idx < m_volumeContainer.samples.size());
            SampleData sd = new SampleData();
            if (idx < m_volumeContainer.samples.size())
            {
                sd = m_volumeContainer.samples[idx];
            }
            return sd;
        }

        public void clearVolume()
        {
            m_volumeContainer.samples.clear();
        }

        public void sortVolume()
        {
            m_volumeContainer.samples.sort(SampleDataCompare);
        }

        public void reserveInvalidSurface(ulong size)
        {
            m_surfaceContainer.zeroValueSamples.reserve(size);
        }

        public ulong sizeInvalidSurface()
        {
            return m_surfaceContainer.zeroValueSamples.size();
        }

        public ZeroValueSampleData getZeroValueSampleSurface(uint32_t idx)
        {
            OPENPGL_ASSERT(idx < m_surfaceContainer.zeroValueSamples.size());
            ZeroValueSampleData isd = new ZeroValueSampleData();
            if (idx < m_surfaceContainer.zeroValueSamples.size())
            {
                isd = m_surfaceContainer.zeroValueSamples[idx];
            }
            return isd;
        }

        public void clearInvalidSurface()
        {
            m_surfaceContainer.zeroValueSamples.clear();
        }

        public void sortInvalidSurface()
        {
            m_surfaceContainer.zeroValueSamples.sort(ZeroValueSampleDataCompare);
        }

        public void reserveInvalidVolume(ulong size)
        {
            m_volumeContainer.zeroValueSamples.reserve(size);
        }

        public ulong sizeInvalidVolume()
        {
            return m_volumeContainer.zeroValueSamples.size();
        }

        public ZeroValueSampleData getZeroValueSampleVolume(uint32_t idx)
        {
            OPENPGL_ASSERT(idx < m_volumeContainer.zeroValueSamples.size());
            ZeroValueSampleData isd = new ZeroValueSampleData();
            if (idx < m_volumeContainer.zeroValueSamples.size())
            {
                isd = m_volumeContainer.zeroValueSamples[idx];
            }
            return isd;
        }

        public void clearInvalidVolume()
        {
            m_volumeContainer.zeroValueSamples.clear();
        }

        public void sortInvalidVolume()
        {
            m_volumeContainer.zeroValueSamples.sort(ZeroValueSampleDataCompare);
        }

        public void exportSurfaceSamplesToObj(string objFileName, bool pointsOnly = true)
        {
            using (StreamWriter objFile = new StreamWriter(objFileName))
            {
                exportSamplesToObj(objFile, m_surfaceContainer.samples, pointsOnly);
            }
        }

        public void exportVolumeSamplesToObj(string objFileName, bool pointsOnly = true)
        {
            using (StreamWriter objFile = new StreamWriter(objFileName))
            {
                exportSamplesToObj(objFile, m_volumeContainer.samples, pointsOnly);
            }
        }

        public void serialize(BinaryWriter stream)
        {
            ulong num_surface_samples = m_surfaceContainer.samples.size();
            stream.Write(num_surface_samples);
            for (ulong n = 0; n < num_surface_samples; n++)
            {
                m_surfaceContainer.samples[n].serialize(stream);
            }

            ulong num_volume_samples = m_volumeContainer.samples.size();
            stream.Write(num_volume_samples);
            for (ulong n = 0; n < num_volume_samples; n++)
            {
                m_volumeContainer.samples[n].serialize(stream);
            }

            ulong num_zero_value_surface_samples = m_surfaceContainer.zeroValueSamples.size();
            stream.Write(num_zero_value_surface_samples);
            for (ulong n = 0; n < num_zero_value_surface_samples; n++)
            {
                m_surfaceContainer.zeroValueSamples[n].serialize(stream);
            }

            ulong num_zero_value_volume_samples = m_volumeContainer.zeroValueSamples.size();
            stream.Write(num_zero_value_volume_samples);
            for (ulong n = 0; n < num_zero_value_volume_samples; n++)
            {
                m_volumeContainer.zeroValueSamples[n].serialize(stream);
            }
        }

        public void deserialize(BinaryReader stream)
        {
            ulong num_surface_samples = stream.ReadUInt64();
            m_surfaceContainer.samples.reserve(num_surface_samples);
            for (ulong n = 0; n < num_surface_samples; n++)
            {
                SampleData dsd = new SampleData();
                dsd.deserialize(stream);
                m_surfaceContainer.samples.push_back(dsd);
            }

            ulong num_volume_samples = stream.ReadUInt64();
            m_volumeContainer.samples.reserve(num_volume_samples);
            for (ulong n = 0; n < num_volume_samples; n++)
            {
                SampleData dsd = new SampleData();
                dsd.deserialize(stream);
                m_volumeContainer.samples.push_back(dsd);
            }

            ulong num_zero_value_surface_samples = stream.ReadUInt64();
            m_surfaceContainer.zeroValueSamples.reserve(num_zero_value_surface_samples);
            for (ulong n = 0; n < num_zero_value_surface_samples; n++)
            {
                ZeroValueSampleData isd = new ZeroValueSampleData();
                isd.deserialize(stream);
                m_surfaceContainer.zeroValueSamples.push_back(isd);
            }

            ulong num_zero_value_volume_samples = stream.ReadUInt64();
            m_volumeContainer.zeroValueSamples.reserve(num_zero_value_volume_samples);
            for (ulong n = 0; n < num_zero_value_volume_samples; n++)
            {
                ZeroValueSampleData isd = new ZeroValueSampleData();
                isd.deserialize(stream);
                m_volumeContainer.zeroValueSamples.push_back(isd);
            }
        }

        public bool validate()
        {
            bool valid = true;
            for (uint32_t i = 0; i < m_surfaceContainer.samples.size(); i++)
            {
                valid = valid && isValid(m_surfaceContainer.samples[i]);
            }

            for (uint32_t i = 0; i < m_volumeContainer.samples.size(); i++)
            {
                valid = valid && isValid(m_volumeContainer.samples[i]);
            }
            return valid;
        }

        public void merge(SampleDataStorage b)
        {
            for (uint32_t i = 0; i < b.m_surfaceContainer.samples.size(); i++)
            {
                m_surfaceContainer.samples.push_back(b.m_surfaceContainer.samples[i]);
            }

            for (uint32_t i = 0; i < b.m_volumeContainer.samples.size(); i++)
            {
                m_volumeContainer.samples.push_back(b.m_volumeContainer.samples[i]);
            }

            for (uint32_t i = 0; i < b.m_surfaceContainer.zeroValueSamples.size(); i++)
            {
                m_surfaceContainer.zeroValueSamples.push_back(b.m_surfaceContainer.zeroValueSamples[i]);
            }

            for (uint32_t i = 0; i < b.m_volumeContainer.zeroValueSamples.size(); i++)
            {
                m_volumeContainer.zeroValueSamples.push_back(b.m_volumeContainer.zeroValueSamples[i]);
            }
        }

        static SampleData[] sortedCopy(ConcurrentVector<SampleData> container)
        {
            SampleData[] copy = new SampleData[container.size()];
            for (uint i = 0; i < container.size(); i++)
            {
                copy[i] = container[i];
            }
            Array.Sort(copy, SampleDataCompare);
            return copy;
        }

        static ZeroValueSampleData[] sortedCopy(ConcurrentVector<ZeroValueSampleData> container)
        {
            ZeroValueSampleData[] copy = new ZeroValueSampleData[container.size()];
            for (uint i = 0; i < container.size(); i++)
            {
                copy[i] = container[i];
            }
            Array.Sort(copy, ZeroValueSampleDataCompare);
            return copy;
        }

        public bool Equals(SampleDataStorage b)
        {
            SampleData[] surfaceSampleDataA = sortedCopy(m_surfaceContainer.samples);
            SampleData[] volumeSampleDataA = sortedCopy(m_volumeContainer.samples);
            ZeroValueSampleData[] surfaceZeroValueSampleDataA = sortedCopy(m_surfaceContainer.zeroValueSamples);
            ZeroValueSampleData[] volumeZeroValueSampleDataA = sortedCopy(m_volumeContainer.zeroValueSamples);

            SampleData[] surfaceSampleDataB = sortedCopy(b.m_surfaceContainer.samples);
            SampleData[] volumeSampleDataB = sortedCopy(b.m_volumeContainer.samples);
            ZeroValueSampleData[] surfaceZeroValueSampleDataB = sortedCopy(b.m_surfaceContainer.zeroValueSamples);
            ZeroValueSampleData[] volumeZeroValueSampleDataB = sortedCopy(b.m_volumeContainer.zeroValueSamples);

            bool equal = true;
            uint sizeB = (uint)surfaceSampleDataB.Length;
            for (uint i = 0; i < surfaceSampleDataA.Length; i++)
            {
                if (i < sizeB && !SampleDataEqual(surfaceSampleDataA[i], surfaceSampleDataB[i]))
                {
                    equal = false;
                }
            }
            sizeB = (uint)surfaceZeroValueSampleDataB.Length;
            for (uint i = 0; i < surfaceZeroValueSampleDataA.Length; i++)
            {
                if (i < sizeB && !ZeroValueSampleDataEqual(surfaceZeroValueSampleDataA[i], surfaceZeroValueSampleDataB[i]))
                {
                    equal = false;
                }
            }
            sizeB = (uint)volumeSampleDataB.Length;
            for (uint i = 0; i < volumeSampleDataA.Length; i++)
            {
                if (i < sizeB && !SampleDataEqual(volumeSampleDataA[i], volumeSampleDataB[i]))
                {
                    equal = false;
                }
            }
            sizeB = (uint)volumeZeroValueSampleDataB.Length;
            for (uint i = 0; i < volumeZeroValueSampleDataA.Length; i++)
            {
                if (i < sizeB && !ZeroValueSampleDataEqual(volumeZeroValueSampleDataA[i], volumeZeroValueSampleDataB[i]))
                {
                    equal = false;
                }
            }
            return equal;
        }

        void exportSamplesToObj(StreamWriter objFile, ConcurrentVector<SampleData> sampleContainer, bool pointsOnly = true)
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            SampleData[] subSampledData = new SampleData[sampleContainer.size()];
            for (uint32_t i = 0; i < sampleContainer.size(); i++)
            {
                subSampledData[i] = sampleContainer[i];
            }

            foreach (SampleData sample in subSampledData)
            {
                objFile.Write("v " + sample.position.x.ToString(c) + "\t" + sample.position.y.ToString(c) + "\t" + sample.position.z.ToString(c) + "\n");
                if (!pointsOnly)
                {
                    Vector3 dir = sample.direction;
                    Vector3 samplePosition = sample.position;
                    Vector3 pos2 = samplePosition + dir * sample.distance;
                    objFile.Write("v " + pos2[0].ToString(c) + "\t" + pos2[1].ToString(c) + "\t" + pos2[2].ToString(c) + "\n");
                    objFile.Write("v " + sample.position.x.ToString(c) + "\t" + sample.position.y.ToString(c) + "\t" + sample.position.z.ToString(c) + "\n");
                }
            }

            foreach (SampleData sample in subSampledData)
            {
                Vector3 dir = sample.direction;
                objFile.Write("vn " + dir[0].ToString(c) + "\t" + dir[1].ToString(c) + "\t" + dir[2].ToString(c) + "\n");
                if (!pointsOnly)
                {
                    objFile.Write("vn " + dir[0].ToString(c) + "\t" + dir[1].ToString(c) + "\t" + dir[2].ToString(c) + "\n");
                    objFile.Write("vn " + dir[0].ToString(c) + "\t" + dir[1].ToString(c) + "\t" + dir[2].ToString(c) + "\n");
                }
            }

            if (!pointsOnly)
            {
                for (uint i = 0; i < subSampledData.Length; i++)
                {
                    objFile.Write("f " + (i * 3 + 1) + "\t" + (i * 3 + 2) + "\t" + (i * 3 + 3) + "\n");
                }
            }
        }
    }
}
