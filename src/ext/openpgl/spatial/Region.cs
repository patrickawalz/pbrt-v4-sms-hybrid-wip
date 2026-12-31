// Port of Intel Open Path Guiding Library (Open PGL), openpgl/spatial/Region.h and IRegion.h, as the instance
// Region<ParallaxAwareVonMisesFisherMixture<8, 32, true>, AdaptiveSplitAndMergeFactory<...>::Statistics>
// Copyright 2020 Intel Corporation
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.IO;
using static openpgl.Common;

namespace openpgl
{
    public class IRegion
    {
        public bool valid = true;
        public bool initialized = false;
    }

    public class Region : IRegion
    {
        public ParallaxAwareVonMisesFisherMixture distribution = ParallaxAwareVonMisesFisherMixture.Create();
        public BBox regionBounds;
        public AdaptiveSplitAndMergeFactory.Statistics trainingStatistics = AdaptiveSplitAndMergeFactory.Statistics.Create();
        public SampleStatistics sampleStatistics = SampleStatistics.Create();
        public Vector3 regionPivot;
        public ulong numZeroValueSamples = 0;
        public uint numSplits = 0;
        // (illumination-aware subdivision, SignatureSTreeBuilder.cs) this region is a result of which kind of split, and its lookahead cells
        public PGL_SPATIAL_SPLIT_KIND splitKind = PGL_SPATIAL_SPLIT_KIND.PGL_SPATIAL_SPLIT_NONE;
        public SubdivisionData candidate = SubdivisionData.Create();
        // (OPENPGL_RADIANCE_CACHES)
        public OutgoingRadianceHistogram outRadianceHist;

        public Vector3 getOutgoingRadiance(Vector3 dir)
        {
            return outRadianceHist.getOugoingRadiance(dir);
        }

        // (the copy of a region: a value in the C++; all the members are values)
        public Region copy()
        {
            return (Region)MemberwiseClone();
        }

        public BBox getRegionBounds()
        {
            return regionBounds;
        }

        public ref ParallaxAwareVonMisesFisherMixture getDistribution(Vector3 samplePosition)
        {
            return ref distribution;
        }

        public void serialize(BinaryWriter stream)
        {
            stream.Write(valid);
            stream.Write(initialized);
            distribution.serialize(stream);
            write(stream, regionBounds);
            write(stream, regionPivot);
            trainingStatistics.serialize(stream);
            sampleStatistics.serialize(stream);
            outRadianceHist.serialize(stream);
            stream.Write(numZeroValueSamples);
            stream.Write(numSplits);
        }

        public void deserialize(BinaryReader stream)
        {
            valid = stream.ReadBoolean();
            initialized = stream.ReadBoolean();
            distribution.deserialize(stream);
            regionBounds = readBBox(stream);
            regionPivot = readVector3(stream);
            trainingStatistics.deserialize(stream);
            sampleStatistics.deserialize(stream);
            outRadianceHist.deserialize(stream);
            numZeroValueSamples = stream.ReadUInt64();
            numSplits = stream.ReadUInt32();
        }

        public bool isValid()
        {
            bool valid = true;
            if (initialized)
            {
                valid = valid && distribution.isValid();
                valid = valid && trainingStatistics.isValid();
            }
            return valid;
        }

        public string toString()
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            string ss = "Region:\n";
            ss += "\t regionBounds: [(" + regionBounds.lower.x.ToString("G5", c) + ", " + regionBounds.lower.y.ToString("G5", c) + ", " + regionBounds.lower.z.ToString("G5", c) + "); (" +
                  regionBounds.upper.x.ToString("G5", c) + ", " + regionBounds.upper.y.ToString("G5", c) + ", " + regionBounds.upper.z.ToString("G5", c) + ")]\n";
            ss += "\t distribution: " + distribution.toString() + "\n";
            ss += "\t trainingStatistics: " + trainingStatistics.toString() + "\n";
            ss += "\t sampleStatistics: " + sampleStatistics.toString() + "\n";
            ss += "\t numSplits: " + numSplits + "\n";
            ss += "\t valid: " + (valid ? "1" : "0") + "\n";
            return ss;
        }

        public bool Equals(Region b)
        {
            bool equal = true;
            if (!sampleStatistics.Equals(b.sampleStatistics) || numSplits != b.numSplits)
            {
                equal = false;
            }
            if (!distribution.Equals(b.distribution))
            {
                equal = false;
            }
            if (!trainingStatistics.Equals(b.trainingStatistics))
            {
                equal = false;
            }
            if (!(regionBounds.lower.x == b.regionBounds.lower.x && regionBounds.lower.y == b.regionBounds.lower.y && regionBounds.lower.z == b.regionBounds.lower.z &&
                  regionBounds.upper.x == b.regionBounds.upper.x && regionBounds.upper.y == b.regionBounds.upper.y && regionBounds.upper.z == b.regionBounds.upper.z))
            {
                equal = false;
            }
            return equal;
        }
    }
}
