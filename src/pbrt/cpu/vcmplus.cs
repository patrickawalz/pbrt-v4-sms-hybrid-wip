// (not in pbrt-v4) cpu/vcmplus.cs
//
// The radius of the vertex merging of "vcm" by a hypothesis test: VCM+ of Lin, Hu, Jia and Li, "Hypothesis testing for progressive kernel
// estimation and VCM framework" (IEEE TVCG 30(8), 2024, DOI 10.1109/TVCG.2023.3274595).
//
// This file is a port of parts of the authors' implementation (https://github.com/bacTlink/mitsuba-PPM, src/integrators/vcm/fvm_handler.h,
// fvm_config.h, vcm_implement.h), which is based on the Mitsuba renderer 0.6 (Copyright (c) 2007-2014 by Wenzel Jakob and others) and is free
// software under the GNU General Public License version 3:
//
//     This program is free software; you can redistribute it and/or modify it under the terms of the GNU General Public License Version 3 as
//     published by the Free Software Foundation. This program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without
//     even the implied warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU General Public License for more details.
//     You should have received a copy of the GNU General Public License along with this program. If not, see <http://www.gnu.org/licenses/>.
//
// What is ported: the statistics of the analysis of variance that a pixel keeps (ANOVAStructure), the F-test on them, the update of the radius of the
// pixel (VMHandler.updateRadius) and the sector of a light vertex in the disc of a camera vertex (VMQuery.getSection).
//
// The method: each pixel has its own radius. The disc around a camera vertex of the pixel is cut into sectors of equal area, and each light vertex
// merged with gives its weighed contribution (its luminance) to its sector. Under the hypothesis that the contribution does not depend on where in the
// disc the light vertex is (under which the kernel estimate has no bias), the sectors have the same mean; the F statistic compares the variance
// between the sectors with the variance within them. While the test does not reject the hypothesis the pixel keeps its radius and its statistics;
// when it rejects, the radius is multiplied by k (not below a floor that follows the schedule of the plain algorithm) and the statistics start again.
//
// Not in the authors' code, added for "vcm": a pixel has a second radius and a second set of statistics for the points of the media (the sectors
// are those of the angle around the direction of the camera subpath there, the floor follows the cube root schedule of the ball), and the number of
// samples of a sector counts the light subpaths of the set of wavelengths of each sample of the pixel.

using System;

namespace pbrt
{
    using static pbrt;

    // The statistics of the analysis of variance of a pixel (ANOVAStructure of fvm_handler.h)
    public unsafe struct VcmAnova
    {
        // (Na = 1 annulus, NsF = 10 sectors)
        public const int Sectors = 10;
        // (the quantile 0.99 of the F distribution of 9 and many degrees of freedom: "1-10 alphaF = 0.99" in fvm_handler.h)
        public const double CriticalValue = 2.407;

        public void Clear()
        {
            count = 0;
            sumSum = 0;
            sumSumSqr = 0;
            sumSqrSum = 0;
            for (int i = 0; i < Sectors; ++i)
            {
                sum[i] = 0;
            }
        }

        // The luminance of a contribution of a light vertex in the sector
        public void Put(int sector, double luminance)
        {
            double squared = luminance * luminance;
            sumSqrSum += 2 * sum[sector] * luminance + squared;
            sumSum += luminance;
            sumSumSqr += squared;
            sum[sector] += luminance;
        }

        // The samples of each sector: the light subpaths that the camera subpaths of the pixel could have merged with since the last reset (a
        // light subpath without a vertex in the sector is a sample of zero)
        public void AddSamples(long lightSubpaths)
        {
            count += lightSubpaths;
        }

        // Whether the F-test rejects that the sectors have the same mean
        public bool Rejected()
        {
            double n = Sectors;
            double m = count;
            if (!(m > 1))
            {
                return false;
            }
            double sst = (sumSqrSum - sumSum * sumSum / n) / m;
            if (sst <= 0)
            {
                return false;
            }
            double sse = sumSumSqr - sumSqrSum / m;
            double degreesBetween = n - 1;
            double degreesWithin = n * (m - 1);
            double meanSquareBetween = sst / degreesBetween;
            double meanSquareWithin = sse / degreesWithin;
            double f = meanSquareBetween / meanSquareWithin;
            return f >= CriticalValue;
        }

        fixed double sum[Sectors];
        double sumSqrSum, sumSumSqr, sumSum;
        long count;
    }

    // The radii of a pixel and their statistics (VMHandler of fvm_handler.h, once for the surfaces and once for the media)
    public struct VcmPixelRadius
    {
        public Float surfaceRadius, mediumRadius;
        // (what Update found: the radii of the pixel from the next pass on. All the weights of a pass have the same radius for a pixel.)
        public Float nextSurfaceRadius, nextMediumRadius;
        public VcmAnova surface, medium;

        public void Initialize(Float surface, Float medium)
        {
            surfaceRadius = surface;
            mediumRadius = medium;
            nextSurfaceRadius = surface;
            nextMediumRadius = medium;
            this.surface.Clear();
            this.medium.Clear();
        }

        // Before a pass
        public void StartPass()
        {
            surfaceRadius = nextSurfaceRadius;
            mediumRadius = nextMediumRadius;
        }

        // After a sample of the pixel (VMHandler.updateRadius): where the test rejects, the radius times k, not below a thousandth of the first radius
        // on the schedule of the plain algorithm, and new statistics. `iteration` is the number of the pass, from 1.
        public void Update(long lightSubpaths, Float k, Float initialSurfaceRadius, Float initialMediumRadius, Float alpha, int iteration)
        {
            surface.AddSamples(lightSubpaths);
            if (surface.Rejected())
            {
                surface.Clear();
                nextSurfaceRadius = std.max(nextSurfaceRadius * k, (Float)(initialSurfaceRadius * 0.001 * std.pow(iteration, (alpha - 1) * 0.5)));
            }
            medium.AddSamples(lightSubpaths);
            if (medium.Rejected())
            {
                medium.Clear();
                nextMediumRadius = std.max(nextMediumRadius * k, (Float)(initialMediumRadius * 0.001 * std.pow(iteration, (alpha - 1) / 3.0)));
            }
        }
    }

    public static class VcmPlus
    {
        // The sector of a light vertex in the disc of a camera vertex (VMQuery.getSection with one annulus): by its angle in the frame of the
        // camera vertex (the shading frame of a surface; for a point of a medium, a frame around the direction of the camera subpath)
        public static int Sector(Frame frame, Point3f center, Point3f lightVertex)
        {
            Vector3f local = frame.ToLocal(lightVertex - center);
            double angle = std.atan2((double)local.y, local.x);
            if (local.y < 0 || (local.y == 0 && local.x < 0))
            {
                angle += 2 * Math.PI;
            }
            int sector = (int)(VcmAnova.Sectors * angle / (2 * Math.PI)) % VcmAnova.Sectors;
            return std.clamp(sector, 0, VcmAnova.Sectors - 1);
        }
    }
}
