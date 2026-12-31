// Port of Intel Open Path Guiding Library (Open PGL), openpgl/data/SampleData.h and the sample structures of openpgl/include/openpgl/data.h
// Copyright 2020 Intel Corporation
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Globalization;
using System.IO;
using static openpgl.Common;

namespace openpgl
{
    // PGLSampleData
    public struct SampleData
    {
        // the position of the sample (i.e., at which energy arrives)
        public Vector3 position;
        // a vector pointing into the direction the energy (e.g., radiance or importance) comes from
        public Vector3 direction;
        // a scalar representation of the incident radiance divide by pdf
        public float weight;
        // the PDF used for sampling direction at position
        public float pdf;
        // the distance to the source of the incident radiance
        public float distance;
        // (OPENPGL_RADIANCE_CACHES) a scalar representation of the incident radiance in RGB NOT divide by pdf but probably weighted with
        // radianceInMISWeight if the racince comes from a light source.
        public Vector3 radianceIn;
        public float radianceInMISWeight;
        public uint flags;
        // (OPENPGL_RADIANCE_CACHES) a vector pointing into the outgoing direction the energy is reflected to(e.g., towards the camera)
        public Vector3 directionOut;
        // the outgoing, reflected/scattered radiance (i.e., incident radiance time BSDF/phase divided by pdf)
        public Vector3 radianceOut;

        public void serialize(BinaryWriter stream)
        {
            write(stream, position);
            write(stream, direction);
            stream.Write(weight);
            stream.Write(pdf);
            stream.Write(distance);
            write(stream, radianceIn);
            stream.Write(radianceInMISWeight);
            stream.Write(flags);
            write(stream, directionOut);
            write(stream, radianceOut);
        }

        public void deserialize(BinaryReader stream)
        {
            position = readVector3(stream);
            direction = readVector3(stream);
            weight = stream.ReadSingle();
            pdf = stream.ReadSingle();
            distance = stream.ReadSingle();
            radianceIn = readVector3(stream);
            radianceInMISWeight = stream.ReadSingle();
            flags = stream.ReadUInt32();
            directionOut = readVector3(stream);
            radianceOut = readVector3(stream);
        }
    }

    // PGLZeroValueSampleData
    public struct ZeroValueSampleData
    {
        // the position of the invalid sample
        public Vector3 position;
        // a vector pointing into the direction the path generating the zero value sample went
        public Vector3 direction;
        // if the position is inside a volume
        public uint flags;
        // (OPENPGL_RADIANCE_CACHES) a vector pointing into the outgoing direction the energy is reflected to(e.g., towards the camera)
        public Vector3 directionOut;
        // (not in Open PGL, PathSegmentDataStorage.m_keep_scattered_contribution_of_zero_value_samples) the radiance that leaves the
        // position in directionOut: what the segment scattered of its own (its next event estimation), where the storage keeps it
        public Vector3 radianceOut;

        public void serialize(BinaryWriter stream)
        {
            write(stream, position);
            write(stream, direction);
            stream.Write(flags);
            write(stream, directionOut);
        }

        public void deserialize(BinaryReader stream)
        {
            position = readVector3(stream);
            direction = readVector3(stream);
            flags = stream.ReadUInt32();
            directionOut = readVector3(stream);
        }
    }

    [Flags]
    public enum SampleData_Flags : uint
    {
        // point does not represent any real scene intersection point
        EInsideVolume = 1 << 0,
        // if the samples represents direct light from a light source
        EDirectLight = 1 << 1,
        ENextEventVolume = 1 << 2
    }

    public static class SampleDataFunctions
    {
        public static bool isValid(in SampleData dsd)
        {
            bool valid = true;
            valid = valid && isvalid(dsd.position.x);
            valid = valid && isvalid(dsd.position.y);
            valid = valid && isvalid(dsd.position.z);
            OPENPGL_ASSERT(valid);
            Vector3 d = dsd.direction;
            valid = valid && isvalid(d.x);
            valid = valid && isvalid(d.y);
            valid = valid && isvalid(d.z);
            OPENPGL_ASSERT(valid);
            valid = valid && isvalid(dsd.weight);
            valid = valid && dsd.weight >= 0.0f;
            OPENPGL_ASSERT(valid);
            valid = valid && isvalid(dsd.pdf);
            valid = valid && dsd.pdf > 0.0f;
            OPENPGL_ASSERT(valid);
            valid = valid && isvalid(dsd.distance);
            valid = valid && dsd.distance > 0.0f;
            OPENPGL_ASSERT(valid);
            return valid;
        }

        public static bool isInsideVolume(in SampleData sd)
        {
            return (sd.flags & (uint)SampleData_Flags.EInsideVolume) != 0;
        }

        public static bool isDirectLight(in SampleData sd)
        {
            return (sd.flags & (uint)SampleData_Flags.EDirectLight) != 0;
        }

        public static bool isNextEventVolume(in SampleData sd)
        {
            return (sd.flags & (uint)SampleData_Flags.ENextEventVolume) != 0;
        }

        public static string toString(in SampleData sd)
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            string ss = "SampleData: ";
            ss += "position = " + sd.position.x.ToString(c) + "\t " + sd.position.y.ToString(c) + "\t " + sd.position.z.ToString(c) + "\t ";
            Vector3 direction = sd.direction;
            ss += "\t direction = " + direction.x.ToString(c) + "\t " + direction.y.ToString(c) + "\t " + direction.z.ToString(c) + "\t ";
            ss += "\t weight = " + sd.weight.ToString(c) + "\t ";
            ss += "\t pdf = " + sd.pdf.ToString(c) + "\t ";
            ss += "\t distance = " + sd.distance.ToString(c) + "\t ";
            ss += "\t flags = " + sd.flags.ToString(c);
            ss += "\n";
            return ss;
        }

        public static bool SampleDataEqual(in SampleData compA, in SampleData compB)
        {
            if (compA.position.x != compB.position.x || compA.position.y != compB.position.y || compA.position.z != compB.position.z ||
                compA.direction.x != compB.direction.x || compA.direction.y != compB.direction.y || compA.direction.z != compB.direction.z ||
                compA.weight != compB.weight || compA.pdf != compB.pdf || compA.distance != compB.distance || compA.flags != compB.flags)
            {
                return false;
            }
            return true;
        }

        // (the nested comparison of the C++: by weight, pdf, distance, position x, y, z, direction x, y, z)
        public static bool SampleDataLess(in SampleData compA, in SampleData compB)
        {
            if (compA.weight != compB.weight)
            {
                return compA.weight < compB.weight;
            }
            if (compA.pdf != compB.pdf)
            {
                return compA.pdf < compB.pdf;
            }
            if (compA.distance != compB.distance)
            {
                return compA.distance < compB.distance;
            }
            if (compA.position.x != compB.position.x)
            {
                return compA.position.x < compB.position.x;
            }
            if (compA.position.y != compB.position.y)
            {
                return compA.position.y < compB.position.y;
            }
            if (compA.position.z != compB.position.z)
            {
                return compA.position.z < compB.position.z;
            }
            if (compA.direction.x != compB.direction.x)
            {
                return compA.direction.x < compB.direction.x;
            }
            if (compA.direction.y != compB.direction.y)
            {
                return compA.direction.y < compB.direction.y;
            }
            return compA.direction.z < compB.direction.z;
        }

        // (std::sort with SampleDataLess)
        public static int SampleDataCompare(SampleData compA, SampleData compB)
        {
            return SampleDataLess(compA, compB) ? -1 : (SampleDataLess(compB, compA) ? 1 : 0);
        }

        public static bool ZeroValueSampleDataEqual(in ZeroValueSampleData compA, in ZeroValueSampleData compB)
        {
            if (compA.position.x != compB.position.x || compA.position.y != compB.position.y || compA.position.z != compB.position.z ||
                compA.direction.x != compB.direction.x || compA.direction.y != compB.direction.y || compA.direction.z != compB.direction.z)
            {
                return false;
            }
            return true;
        }

        // (the nested comparison of the C++: by position x, y, z, direction x, y, z)
        public static bool ZeroValueSampleDataLess(in ZeroValueSampleData compA, in ZeroValueSampleData compB)
        {
            if (compA.position.x != compB.position.x)
            {
                return compA.position.x < compB.position.x;
            }
            if (compA.position.y != compB.position.y)
            {
                return compA.position.y < compB.position.y;
            }
            if (compA.position.z != compB.position.z)
            {
                return compA.position.z < compB.position.z;
            }
            if (compA.direction.x != compB.direction.x)
            {
                return compA.direction.x < compB.direction.x;
            }
            if (compA.direction.y != compB.direction.y)
            {
                return compA.direction.y < compB.direction.y;
            }
            return compA.direction.z < compB.direction.z;
        }

        public static int ZeroValueSampleDataCompare(ZeroValueSampleData compA, ZeroValueSampleData compB)
        {
            return ZeroValueSampleDataLess(compA, compB) ? -1 : (ZeroValueSampleDataLess(compB, compA) ? 1 : 0);
        }

        public static bool isInsideVolume(in ZeroValueSampleData zvsd)
        {
            return (zvsd.flags & (uint)SampleData_Flags.EInsideVolume) != 0;
        }

        public static bool isNextEventVolume(in ZeroValueSampleData zvsd)
        {
            return (zvsd.flags & (uint)SampleData_Flags.ENextEventVolume) != 0;
        }

        public static SampleData[] LoadSampleData(string fileName, out ulong numData)
        {
            using (BinaryReader file = new BinaryReader(File.OpenRead(fileName)))
            {
                numData = file.ReadUInt64();
                SampleData[] data = new SampleData[numData];
                for (ulong i = 0; i < numData; i++)
                {
                    data[i].deserialize(file);
                }
                return data;
            }
        }

        public static void StoreSampleData(string fileName, SampleData[] data, ulong numData)
        {
            using (BinaryWriter file = new BinaryWriter(File.Create(fileName)))
            {
                file.Write(numData);
                for (ulong i = 0; i < numData; i++)
                {
                    data[i].serialize(file);
                }
            }
        }
    }
}
