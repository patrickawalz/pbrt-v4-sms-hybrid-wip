// (not in pbrt-v4) gpisinverse.cs: from a medium to a Gaussian process implicit surface.
//
// Cui, Xu, d'Eon and Jarosz, "Gaussian Process Implicit Surfaces as Participating Media" (arXiv:2609.14695, 2026), sections 8.2 and
// 8.3. A medium of the extinction chi(x) that scatters evenly is, under the local-conditioning approximation, the process of an
// isotropic stationary kernel of the deviation sigma and the correlation length l whose mean is sigma times the "void level" v(x)
// that solves
//
//        phi(v) / Phi(v) = sqrt(2 pi) l chi(x)                                                                     (their equation 57)
//
// (the left side falls from infinity to 0 as v rises, so there is one v). The match of the extinction is exact where v does not
// change, and approximate where it does: its gradient gives the normals a mean, l |grad v| of the deviation of the gradient
// (equation 60), so a shorter l is a closer match and a finer, sparser surface.
//
// The mean is a GpMean, so the process can be rendered as the medium "gpis" (gpismedium.cs) and as the surfaces themselves (the
// shape "scgpis"):
//
//   "string mean" "density"  "float density" [ nx ny nz values, x fastest ]  "integer nx" "integer ny" "integer nz"
//        "point3 p0" "point3 p1" (the box of the grid: the values are at the centres of its cells)  "float densityscale" 1
//   or a NanoVDB file: "string filename", "string gridname" "density" (the box is that of its active voxels; the map of the grid
//        is taken to be a scale and a translation)
//   One value is a homogeneous medium (section 8.2). The extinction is 0 outside of the box.
//
// An extinction of 0 has no finite void level: the level is not taken above 6 (an extinction of 6e-9 / (sqrt(2 pi) l)).

using System;

namespace pbrt
{
    // GpDensityMean Definition
    public sealed class GpDensityMean : GpMean
    {
        // GpDensityMean Public Methods
        // gradientDeviation: the deviation of the gradient of the process over that of its value, 1 / l
        public GpDensityMean(Float[] density, int nx, int ny, int nz, Vector3<double> p0, Vector3<double> p1, double scale, double sigma, double gradientDeviation)
        {
            this.nx = nx;
            this.ny = ny;
            this.nz = nz;
            this.p0 = p0;
            this.p1 = p1;
            levels = new double[nx * ny * nz];
            for (int i = 0; i < levels.Length; ++i)
            {
                levels[i] = sigma * VoidLevel(Math.Sqrt(2 * Math.PI) * scale * density[i] / gradientDeviation);
            }
            outside = sigma * LargestLevel;
            // The largest slope of the interpolated mean: the largest difference of two neighbours along each axis, over the spacing
            double dx = 0, dy = 0, dz = 0;
            for (int z = -1; z < nz; ++z)
            {
                for (int y = -1; y < ny; ++y)
                {
                    for (int x = -1; x < nx; ++x)
                    {
                        double here = Node(x, y, z);
                        dx = Math.Max(dx, Math.Abs(Node(x + 1, y, z) - here));
                        dy = Math.Max(dy, Math.Abs(Node(x, y + 1, z) - here));
                        dz = Math.Max(dz, Math.Abs(Node(x, y, z + 1) - here));
                    }
                }
            }
            Vector3<double> spacing = Spacing();
            lipschitz = Math.Sqrt(dx * dx / (spacing.x * spacing.x) + dy * dy / (spacing.y * spacing.y) + dz * dz / (spacing.z * spacing.z));
        }

        // The dense copy of a grid of a NanoVDB file over the box of its active voxels (x fastest), and that box: a voxel is a cell
        public static Float[] ReadNanoVdb(string filename, string gridName, FileLoc loc, out int nx, out int ny, out int nz, out Vector3<double> p0,
                                          out Vector3<double> p1)
        {
            nanovdb.GridHandle<NanoVDBBuffer> handle = nanovdb.io.IO.readGrid<NanoVDBBuffer>(filename, gridName, 0, new NanoVDBBuffer());
            if (!handle || handle.grid<float>().IsNull)
            {
                pbrt.ErrorExit(loc, "\"" + filename + "\": no grid of floats \"" + gridName + "\".");
            }
            nanovdb.NanoGrid<float> grid = handle.grid<float>();
            nanovdb.CoordBBox box = grid.indexBBox();
            nx = box.max()[0] - box.min()[0] + 1;
            ny = box.max()[1] - box.min()[1] + 1;
            nz = box.max()[2] - box.min()[2] + 1;
            if ((long)nx * ny * nz > int.MaxValue / 4)
            {
                pbrt.ErrorExit(loc, "\"" + filename + "\": the box of the grid has too many voxels for a dense copy.");
            }
            nanovdb.Vec3<double> low = grid.indexToWorld(new nanovdb.Vec3<double>(box.min()[0] - 0.5, box.min()[1] - 0.5, box.min()[2] - 0.5));
            nanovdb.Vec3<double> high = grid.indexToWorld(new nanovdb.Vec3<double>(box.max()[0] + 0.5, box.max()[1] + 0.5, box.max()[2] + 0.5));
            p0 = new Vector3<double>(Math.Min(low[0], high[0]), Math.Min(low[1], high[1]), Math.Min(low[2], high[2]));
            p1 = new Vector3<double>(Math.Max(low[0], high[0]), Math.Max(low[1], high[1]), Math.Max(low[2], high[2]));
            Float[] values = new Float[nx * ny * nz];
            nanovdb.ReadAccessor<float> accessor = grid.getAccessor();
            for (int z = 0; z < nz; ++z)
            {
                for (int y = 0; y < ny; ++y)
                {
                    for (int x = 0; x < nx; ++x)
                    {
                        values[x + nx * (y + ny * z)] = accessor.getValue(new nanovdb.Coord(box.min()[0] + x, box.min()[1] + y, box.min()[2] + z));
                    }
                }
            }
            return values;
        }

        // The v of phi(v) / Phi(v) = target (equation 57), by bisection: the ratio falls as v rises
        public static double VoidLevel(double target)
        {
            double low = -1e6, high = LargestLevel;
            if (!(target > Ratio(high)))
            {
                return high;
            }
            if (!(target < Ratio(low)))
            {
                return low;
            }
            for (int i = 0; i < 80; ++i)
            {
                double middle = 0.5 * (low + high);
                if (Ratio(middle) > target)
                {
                    low = middle;
                }
                else
                {
                    high = middle;
                }
            }
            return 0.5 * (low + high);
        }

        public override double Value(Vector3<double> p)
        {
            int x, y, z;
            double fx, fy, fz;
            Cell(p, out x, out y, out z, out fx, out fy, out fz);
            double c00 = Lerp(fx, Node(x, y, z), Node(x + 1, y, z)), c10 = Lerp(fx, Node(x, y + 1, z), Node(x + 1, y + 1, z));
            double c01 = Lerp(fx, Node(x, y, z + 1), Node(x + 1, y, z + 1)), c11 = Lerp(fx, Node(x, y + 1, z + 1), Node(x + 1, y + 1, z + 1));
            return Lerp(fz, Lerp(fy, c00, c10), Lerp(fy, c01, c11));
        }

        public override Vector3<double> Gradient(Vector3<double> p)
        {
            int x, y, z;
            double fx, fy, fz;
            Cell(p, out x, out y, out z, out fx, out fy, out fz);
            double v000 = Node(x, y, z), v100 = Node(x + 1, y, z), v010 = Node(x, y + 1, z), v110 = Node(x + 1, y + 1, z);
            double v001 = Node(x, y, z + 1), v101 = Node(x + 1, y, z + 1), v011 = Node(x, y + 1, z + 1), v111 = Node(x + 1, y + 1, z + 1);
            double gx = Lerp(fz, Lerp(fy, v100 - v000, v110 - v010), Lerp(fy, v101 - v001, v111 - v011));
            double gy = Lerp(fz, Lerp(fx, v010 - v000, v110 - v100), Lerp(fx, v011 - v001, v111 - v101));
            double gz = Lerp(fy, Lerp(fx, v001 - v000, v101 - v100), Lerp(fx, v011 - v010, v111 - v110));
            Vector3<double> spacing = Spacing();
            return new Vector3<double>(gx / spacing.x, gy / spacing.y, gz / spacing.z);
        }

        public override double Lipschitz()
        {
            return lipschitz;
        }

        // (the interpolated mean is between the values of the cells that the box touches, and its slope along an axis between their
        // differences along it)
        public override double LowestIn(Vector3<double> lower, Vector3<double> upper)
        {
            int x0, y0, z0, x1, y1, z1;
            double unused;
            Cell(lower, out x0, out y0, out z0, out unused, out unused, out unused);
            Cell(upper, out x1, out y1, out z1, out unused, out unused, out unused);
            double lowest = double.PositiveInfinity;
            for (int z = z0; z <= z1 + 1; ++z)
            {
                for (int y = y0; y <= y1 + 1; ++y)
                {
                    for (int x = x0; x <= x1 + 1; ++x)
                    {
                        lowest = Math.Min(lowest, Node(x, y, z));
                    }
                }
            }
            return lowest;
        }

        public override double SteepestIn(Vector3<double> lower, Vector3<double> upper)
        {
            int x0, y0, z0, x1, y1, z1;
            double unused;
            Cell(lower, out x0, out y0, out z0, out unused, out unused, out unused);
            Cell(upper, out x1, out y1, out z1, out unused, out unused, out unused);
            double dx = 0, dy = 0, dz = 0;
            for (int z = z0; z <= z1 + 1; ++z)
            {
                for (int y = y0; y <= y1 + 1; ++y)
                {
                    for (int x = x0; x <= x1 + 1; ++x)
                    {
                        double here = Node(x, y, z);
                        if (x <= x1)
                        {
                            dx = Math.Max(dx, Math.Abs(Node(x + 1, y, z) - here));
                        }
                        if (y <= y1)
                        {
                            dy = Math.Max(dy, Math.Abs(Node(x, y + 1, z) - here));
                        }
                        if (z <= z1)
                        {
                            dz = Math.Max(dz, Math.Abs(Node(x, y, z + 1) - here));
                        }
                    }
                }
            }
            Vector3<double> spacing = Spacing();
            return Math.Sqrt(dx * dx / (spacing.x * spacing.x) + dy * dy / (spacing.y * spacing.y) + dz * dz / (spacing.z * spacing.z));
        }

        // GpDensityMean Private Methods
        private static double Ratio(double v)
        {
            if (v < -30)
            {
                return -v - 1 / v;
            }
            return Math.Exp(-0.5 * v * v) / Math.Sqrt(2 * Math.PI) / (0.5 * pbrt.Erfc(-v / Math.Sqrt(2.0)));
        }

        private static double Lerp(double t, double a, double b)
        {
            return (1 - t) * a + t * b;
        }

        private Vector3<double> Spacing()
        {
            return new Vector3<double>((p1.x - p0.x) / nx, (p1.y - p0.y) / ny, (p1.z - p0.z) / nz);
        }

        // The mean at the centre of a cell; the cells around the grid are empty
        private double Node(int x, int y, int z)
        {
            if (x < 0 || y < 0 || z < 0 || x >= nx || y >= ny || z >= nz)
            {
                return outside;
            }
            return levels[x + nx * (y + ny * z)];
        }

        // The cell of centres that holds p (its lowest corner, from -1) and the position of p in it
        private void Cell(Vector3<double> p, out int x, out int y, out int z, out double fx, out double fy, out double fz)
        {
            Vector3<double> spacing = Spacing();
            double gx = Math.Clamp((p.x - p0.x) / spacing.x - 0.5, -1.0, nx), gy = Math.Clamp((p.y - p0.y) / spacing.y - 0.5, -1.0, ny);
            double gz = Math.Clamp((p.z - p0.z) / spacing.z - 0.5, -1.0, nz);
            x = Math.Min((int)Math.Floor(gx), nx - 1);
            y = Math.Min((int)Math.Floor(gy), ny - 1);
            z = Math.Min((int)Math.Floor(gz), nz - 1);
            fx = gx - x;
            fy = gy - y;
            fz = gz - z;
        }

        // GpDensityMean Private Members
        private const double LargestLevel = 6;
        private readonly int nx, ny, nz;
        private readonly Vector3<double> p0, p1;
        private readonly double[] levels;
        private readonly double outside, lipschitz;
    }
}
