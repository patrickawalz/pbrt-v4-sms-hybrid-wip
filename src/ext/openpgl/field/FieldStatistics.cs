// Port of Intel Open Path Guiding Library (Open PGL), openpgl/field/FieldStatistics.h
// Copyright 2023 Intel Corporation
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;

namespace openpgl
{
    public class FieldStatistics
    {
        public ulong numCacheRegions = 0;
        public ulong numCacheRegionsReserved = 0;
        public ulong sizePerCacheRegions = 0;
        public ulong sizeAllCacheRegionsUsed = 0;
        public ulong sizeAllCacheRegionsReserved = 0;

        public float timeLastUpdate = 0.0f;
        public float timeLastUpdateCopySamples = 0.0f;
        public float timeLastUpdateSpatialStructureUpdate = 0.0f;
        public float timeLastUpdateDirectionalDistributionUpdate = 0.0f;

        public KDTreeStatistics spatialStructureStatistics;
        public DirectionalDistributionStatistics directionalDistributionStatistics;

        public string headerCSVString()
        {
            const string separator = ", ";
            string ss = "FieldStatistics:" + separator;
            ss += "numCacheRegions" + separator;
            ss += "numCacheRegionsReserved" + separator;
            ss += "sizePerCacheRegions(bs)" + separator;
            ss += "sizeAllCacheRegionsUsed(Mbs)" + separator;
            ss += "sizeAllCacheRegionsReserved(Mbs)" + separator;
            ss += "timeUpdate(ms)" + separator;
            ss += "timeCopySamples(ms)" + separator;
            ss += "timeSpatialStructureUpdate(ms)" + separator;
            ss += "timeDirectionalDistributionUpdate(ms)" + separator;
            ss += spatialStructureStatistics.headerCSVString() + separator;
            ss += directionalDistributionStatistics.headerCSVString();
            return ss;
        }

        public string toCSVString()
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            const string separator = ", ";
            string ss = " " + separator;
            ss += numCacheRegions + separator;
            ss += numCacheRegionsReserved + separator;
            ss += sizePerCacheRegions + separator;
            ss += ((float)sizeAllCacheRegionsUsed / 1024 / 1024).ToString(c) + separator;
            ss += ((float)sizeAllCacheRegionsReserved / 1024 / 1024).ToString(c) + separator;
            ss += timeLastUpdate.ToString(c) + separator;
            ss += timeLastUpdateCopySamples.ToString(c) + separator;
            ss += timeLastUpdateSpatialStructureUpdate.ToString(c) + separator;
            ss += timeLastUpdateDirectionalDistributionUpdate.ToString(c) + separator;
            ss += spatialStructureStatistics.toCSVString() + separator;
            ss += directionalDistributionStatistics.toCSVString();
            return ss;
        }

        public string toString()
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            const string tab = "\t";
            string ss = "FieldStatistics:\n";
            ss += tab + "numCacheRegions = " + numCacheRegions + "\n";
            ss += tab + "numCacheRegionsReserved = " + numCacheRegionsReserved + "\n";
            ss += tab + "sizePerCacheRegions = " + sizePerCacheRegions + " bs\n";
            ss += tab + "sizeAllCacheRegionsUsed = " + ((float)sizeAllCacheRegionsUsed / 1024 / 1024).ToString(c) + " Mbs\n";
            ss += tab + "sizeAllCacheRegionsReserved = " + ((float)sizeAllCacheRegionsReserved / 1024 / 1024).ToString(c) + " Mbs\n";
            ss += tab + "timeUpdate = " + timeLastUpdate.ToString(c) + " ms\n";
            ss += tab + "timeCopySamples = " + timeLastUpdateCopySamples.ToString(c) + " ms\n";
            ss += tab + "timeSpatialStructureUpdate = " + timeLastUpdateSpatialStructureUpdate.ToString(c) + " ms\n";
            ss += tab + "timeDirectionalDistributionUpdate= " + timeLastUpdateDirectionalDistributionUpdate.ToString(c) + " ms\n";
            ss += spatialStructureStatistics.toString();
            ss += directionalDistributionStatistics.toString();
            return ss;
        }
    }
}
