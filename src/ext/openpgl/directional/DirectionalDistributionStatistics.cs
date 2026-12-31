// Port of Intel Open Path Guiding Library (Open PGL), openpgl/directional/DirectionalDistributionStatistics.h
// Copyright 2023 Intel Corporation
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;

namespace openpgl
{
    public struct DirectionalDistributionStatistics
    {
        public ulong sizePerDistribution;
        public float minNumberOfComponents;
        public float maxNumberOfComponents;
        public float averageNumberOfComponents;
        public float secondMomentNumberOfComponents;

        public string headerCSVString()
        {
            const string separator = ", ";
            string ss = "DirectionalDistributionStatistics:" + separator;
            ss += "sizePerDistribution" + separator;
            ss += "minNumberOfComponents" + separator;
            ss += "maxNumberOfComponents" + separator;
            ss += "averageNumberOfComponents" + separator;
            ss += "secondMomentNumberOfComponents";
            return ss;
        }

        public string toCSVString()
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            const string separator = ", ";
            string ss = " " + separator;
            ss += sizePerDistribution + separator;
            ss += minNumberOfComponents.ToString(c) + separator;
            ss += maxNumberOfComponents.ToString(c) + separator;
            ss += averageNumberOfComponents.ToString(c) + separator;
            ss += secondMomentNumberOfComponents.ToString(c);
            return ss;
        }

        public string toString()
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            const string tab = "\t";
            string ss = "DirectionalDistributionStatistics: \n";
            ss += tab + "sizePerDistribution              = " + sizePerDistribution + " bs\n";
            ss += tab + "minNumberOfComponents            = " + minNumberOfComponents.ToString(c) + "\n";
            ss += tab + "maxNumberOfComponents            = " + maxNumberOfComponents.ToString(c) + "\n";
            ss += tab + "averageNumberOfComponents        = " + averageNumberOfComponents.ToString(c) + "\n";
            ss += tab + "secondMomentNumberOfComponents   = " + secondMomentNumberOfComponents.ToString(c) + "\n";
            return ss;
        }
    }
}
