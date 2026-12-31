// Port of Intel Open Path Guiding Library (Open PGL), openpgl/spatial/kdtree/KDTreeStatistics.h
// Copyright 2020 Intel Corporation
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;

namespace openpgl
{
    public struct KDTreeStatistics
    {
        public ulong maxDepth;
        public ulong numberOfNodes;
        public ulong numberOfReservedNodes;
        public ulong sizePerNode;
        public ulong sizeAllNodesReserved;
        public ulong sizeAllNodesUsed;

        public string headerCSVString()
        {
            const string separator = ", ";
            string ss = "KDTreeStatistics:" + separator;
            ss += "numberOfNodes" + separator;
            ss += "numberOfReservedNodes" + separator;
            ss += "maxDepth" + separator;
            ss += "sizePerNode" + separator;
            ss += "sizeAllNodesUsed" + separator;
            ss += "sizeAllNodesReserved";
            return ss;
        }

        public string toCSVString()
        {
            const string separator = ", ";
            string ss = " " + separator;
            ss += numberOfNodes + separator;
            ss += numberOfReservedNodes + separator;
            ss += maxDepth + separator;
            ss += sizePerNode + separator;
            ss += sizeAllNodesUsed + separator;
            ss += sizeAllNodesReserved;
            return ss;
        }

        public string toString()
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            const string tab = "\t";
            string ss = "KDTreeStatistics: \n";
            ss += tab + "numberOfNodes            = " + numberOfNodes + "\n";
            ss += tab + "numberOfReservedNodes    = " + numberOfReservedNodes + "\n";
            ss += tab + "maxDepth                 = " + maxDepth + "\n";
            ss += tab + "sizePerNode              = " + sizePerNode + " bs\n";
            ss += tab + "sizeAllNodesUsed         = " + ((float)sizeAllNodesUsed / 1024).ToString(c) + " kbs\n";
            ss += tab + "sizeAllNodesReserved     = " + ((float)sizeAllNodesReserved / 1024).ToString(c) + " kbs\n";
            return ss;
        }
    }
}
