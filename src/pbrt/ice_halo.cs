// (not in pbrt-v4) ice_halo.cs
//
// Ice crystals of random orientation as a homogeneous medium: the 22 and 46 degree halos, the polarised Mueller phase function of a cloud of hexagonal
// prisms by geometric optics.
//
//   MakeNamedMedium "cirrus" "string type" "homogeneous" "string phase" "ice" "float extinction" 0.002 "float aspect" 1
//
// The table is made by tracing rays through hexagonal prisms of uniformly random orientation (a ray of fixed direction into a crystal of random orientation
// is the same as a crystal of fixed orientation and a ray of uniform random direction): every ray is split at every face into its reflection and its refraction
// (to a depth of nine faces), with the Fresnel Mueller matrices of the Magi convention (Fresnel in the frame of the plane of incidence, total
// internal reflection with its phase), the dispersion of the index of ice (the red edge of the 22 degree halo is inner, the blue edge outer), and the
// rotation of the Stokes frame between the faces. The matrix of a path is rotated into the frame of the plane of scattering and added to the table of its
// scattering angle. The tables are those of a MieSpecies (P11, P12, P33, P34 per steradian, one set per wavelength), so the medium goes through
// the AtmospherePhase of the clouds and the rainbows and every integrator that handles those.
//
// Parameters: "float extinction" (1 per scene unit, grey), "float aspect" (length over the diameter of the circle about the hexagon; 1: the column and the plate between,
// 0.2: plates, 3: columns), "float diffraction" (degrees; the Gaussian blur of the angle that stands for the diffraction at the faces of a crystal of about
// 50 micrometres, 0.3), "integer orientations" (1000000), "float wavelengthstep" (nm, 20).
//
// What it leaves out: the diffraction by the aperture of the crystal is a Gaussian of that width and not the Airy ring, the ice does not absorb, the P22 and P44
// elements of the matrix (which are not those of P11 and P33 for crystals) are taken as the mean (P11 and P33 of the sphere form of AtmospherePhase),
// and the crystals are of random orientation: the sun dogs and arcs of oriented plates and columns are not made by this medium.

using System;

namespace pbrt
{
    public static class IceHalo
    {
        // The index of refraction of ice (Warren and Brandt 2008), 360 to 830 nm
        static readonly double[] indexWavelength = { 360, 400, 450, 500, 550, 600, 650, 700, 750, 830 };
        static readonly double[] indexValue = { 1.3235, 1.3194, 1.3159, 1.3130, 1.3110, 1.3086, 1.3070, 1.3061, 1.3052, 1.3033 };

        struct Ray
        {
            public double ox, oy, oz, dx, dy, dz;
            public double ex, ey, ez;       // the x axis of the Stokes frame
            public double fx, fy, fz;       // the first frame, perpendicular to the incident direction
            public double[] m;              // the Mueller matrix of the path so far, in the frame e
            public bool inside;
            public int depth;
        }

        static double[] Multiply(double[] a, double[] b)
        {
            double[] c = new double[16];
            for (int i = 0; i < 4; ++i)
            {
                for (int j = 0; j < 4; ++j)
                {
                    double s = 0;
                    for (int k = 0; k < 4; ++k)
                    {
                        s += a[i * 4 + k] * b[k * 4 + j];
                    }
                    c[i * 4 + j] = s;
                }
            }
            return c;
        }

        // The Stokes vector in the frame turned by psi
        static double[] Rotation(double psi)
        {
            double c = Math.Cos(2 * psi), s = Math.Sin(2 * psi);
            return new double[] { 1, 0, 0, 0, 0, c, s, 0, 0, -s, c, 0, 0, 0, 0, 1 };
        }

        // The angle from the unit vector a to b about d
        static double Angle(double ax, double ay, double az, double bx, double by, double bz, double dx, double dy, double dz)
        {
            double cx = ay * bz - az * by, cy = az * bx - ax * bz, cz = ax * by - ay * bx;
            return Math.Atan2(cx * dx + cy * dy + cz * dz, ax * bx + ay * by + az * bz);
        }

        static double[] Interface(double reflectance_s, double reflectance_p, double phase, bool reflect)
        {
            double a, b, c, s;
            if (reflect)
            {
                a = 0.5 * (reflectance_s + reflectance_p);
                b = 0.5 * (reflectance_s - reflectance_p);
                double root = Math.Sqrt(reflectance_s * reflectance_p);
                c = Math.Cos(phase) * root;
                s = Math.Sin(phase) * root;
            }
            else
            {
                double ts = 1 - reflectance_s, tp = 1 - reflectance_p;
                a = 0.5 * (ts + tp);
                b = 0.5 * (ts - tp);
                c = Math.Sqrt(ts * tp);
                s = 0;
            }
            return new double[] { a, b, 0, 0, b, a, 0, 0, 0, 0, c, s, 0, 0, -s, c };
        }

        // The tables of one wavelength: the sums over the orientations of the matrices by the scattering angle in bins of binDegrees
        static void Trace(double index, double aspect, int orientations, double binDegrees, double[][] sums, int seed, OrientedSetup oriented = null)
        {
            double apothem = Math.Sqrt(3.0) / 2.0, halfLength = aspect;
            int faceCount = 8;
            double[] nx = new double[faceCount], ny = new double[faceCount], nz = new double[faceCount], offset = new double[faceCount];
            for (int k = 0; k < 6; ++k)
            {
                double angle = (30.0 + 60.0 * k) * Math.PI / 180.0;
                nx[k] = Math.Cos(angle);
                ny[k] = Math.Sin(angle);
                nz[k] = 0;
                offset[k] = apothem;
            }
            nz[6] = 1;
            offset[6] = halfLength;
            nz[7] = -1;
            offset[7] = halfLength;
            double radius = Math.Sqrt(1 + halfLength * halfLength);
            int binCount = sums.Length;
            Random random = new Random(seed);
            System.Collections.Generic.Stack<Ray> stack = new System.Collections.Generic.Stack<Ray>();
            for (int n = 0; n < orientations; ++n)
            {
                // the direction of the incident ray in the frame of the crystal, uniform on the sphere
                double z = 2 * random.NextDouble() - 1, phi = 2 * Math.PI * random.NextDouble(), r = Math.Sqrt(1 - z * z);
                double dx0 = r * Math.Cos(phi), dy0 = r * Math.Sin(phi), dz0 = z;
                double[] turn = null;
                if (oriented != null)
                {
                    // the crystal of that orientation turns the world into its own frame: its matrix is the transpose of the matrix that takes the crystal into the world
                    turn = oriented.Orientation(random);
                    dx0 = turn[0] * oriented.d0x + turn[3] * oriented.d0y + turn[6] * oriented.d0z;
                    dy0 = turn[1] * oriented.d0x + turn[4] * oriented.d0y + turn[7] * oriented.d0z;
                    dz0 = turn[2] * oriented.d0x + turn[5] * oriented.d0y + turn[8] * oriented.d0z;
                }
                // a frame of the plane perpendicular to it, and the point of entry uniform in the disc of the crystal
                double ux, uy, uz;
                if (Math.Abs(dz0) < 0.9)
                {
                    ux = -dy0; uy = dx0; uz = 0;
                }
                else
                {
                    ux = 0; uy = -dz0; uz = dy0;
                }
                double un = Math.Sqrt(ux * ux + uy * uy + uz * uz);
                ux /= un; uy /= un; uz /= un;
                double vx = dy0 * uz - dz0 * uy, vy = dz0 * ux - dx0 * uz, vz = dx0 * uy - dy0 * ux;
                double rho = radius * Math.Sqrt(random.NextDouble()), theta = 2 * Math.PI * random.NextDouble();
                double a = rho * Math.Cos(theta), b = rho * Math.Sin(theta);
                Ray start = new Ray();
                start.ox = a * ux + b * vx - 2 * radius * dx0;
                start.oy = a * uy + b * vy - 2 * radius * dy0;
                start.oz = a * uz + b * vz - 2 * radius * dz0;
                start.dx = dx0; start.dy = dy0; start.dz = dz0;
                start.ex = ux; start.ey = uy; start.ez = uz;
                start.fx = ux; start.fy = uy; start.fz = uz;
                start.m = new double[] { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };
                start.inside = false;
                start.depth = 0;
                stack.Push(start);
                while (stack.Count > 0)
                {
                    Ray ray = stack.Pop();
                    // the face that the ray meets: inside, the nearest face that it leaves by; outside, the entry of the convex solid
                    double tEnter = double.NegativeInfinity, tExit = double.PositiveInfinity;
                    int enterFace = -1, exitFace = -1;
                    for (int f = 0; f < faceCount; ++f)
                    {
                        double nd = nx[f] * ray.dx + ny[f] * ray.dy + nz[f] * ray.dz;
                        double no = nx[f] * ray.ox + ny[f] * ray.oy + nz[f] * ray.oz;
                        double t = (offset[f] - no) / (Math.Abs(nd) < 1e-14 ? 1e-14 : nd);
                        if (nd < 0)
                        {
                            if (t > tEnter)
                            {
                                tEnter = t;
                                enterFace = f;
                            }
                        }
                        else if (t < tExit)
                        {
                            tExit = t;
                            exitFace = f;
                        }
                    }
                    int face;
                    double hit;
                    if (ray.inside)
                    {
                        face = exitFace;
                        hit = tExit;
                    }
                    else
                    {
                        if (enterFace < 0 || tEnter >= tExit || tExit <= 0)
                        {
                            // misses the crystal: it keeps its direction and is not scattered
                            if (ray.depth > 0)
                            {
                                Record(ray, dx0, dy0, dz0, sums, binDegrees, binCount, oriented, turn);
                            }
                            continue;
                        }
                        face = enterFace;
                        hit = tEnter;
                    }
                    if (face < 0 || hit <= -1e-9)
                    {
                        continue;
                    }
                    // the interface
                    double px = ray.ox + hit * ray.dx, py = ray.oy + hit * ray.dy, pz = ray.oz + hit * ray.dz;
                    double sx = nx[face], sy = ny[face], sz = nz[face];
                    double against = sx * ray.dx + sy * ray.dy + sz * ray.dz;
                    if (against > 0)
                    {
                        sx = -sx; sy = -sy; sz = -sz;
                    }
                    double cosi = -(sx * ray.dx + sy * ray.dy + sz * ray.dz);
                    cosi = Math.Min(1.0, Math.Max(0.0, cosi));
                    double eta = ray.inside ? 1.0 / index : index;
                    // the axis of the plane of incidence, perpendicular s
                    double qx = ray.dy * sz - ray.dz * sy, qy = ray.dz * sx - ray.dx * sz, qz = ray.dx * sy - ray.dy * sx;
                    double ql = Math.Sqrt(qx * qx + qy * qy + qz * qz);
                    if (ql < 1e-9)
                    {
                        qx = ray.ex; qy = ray.ey; qz = ray.ez;
                    }
                    else
                    {
                        qx /= ql; qy /= ql; qz /= ql;
                    }
                    double psi = Angle(ray.ex, ray.ey, ray.ez, qx, qy, qz, ray.dx, ray.dy, ray.dz);
                    double[] turned = Multiply(Rotation(psi), ray.m);
                    float fsf, fpf, dsf, dpf;
                    pbrt.FrDielectricPolarised((float)cosi, (float)eta, out fsf, out fpf, out dsf, out dpf);
                    double fs = fsf, fp = fpf, ds = dsf, dp = dpf;
                    // reflection
                    if (fs + fp > 1e-12)
                    {
                        Ray reflected = ray;
                        reflected.ox = px; reflected.oy = py; reflected.oz = pz;
                        reflected.dx = ray.dx + 2 * cosi * sx;
                        reflected.dy = ray.dy + 2 * cosi * sy;
                        reflected.dz = ray.dz + 2 * cosi * sz;
                        reflected.ex = qx; reflected.ey = qy; reflected.ez = qz;
                        reflected.m = Multiply(Interface(fs, fp, ds - dp, true), turned);
                        reflected.depth = ray.depth + 1;
                        if (reflected.m[0] > 1e-6 && reflected.depth <= 9)
                        {
                            if (ray.inside)
                            {
                                reflected.inside = true;
                                stack.Push(reflected);
                            }
                            else
                            {
                                reflected.inside = false;
                                Record(reflected, dx0, dy0, dz0, sums, binDegrees, binCount, oriented, turn);
                            }
                        }
                    }
                    // refraction
                    double sin2t = (1 - cosi * cosi) / (eta * eta);
                    if (sin2t < 1)
                    {
                        double cost = Math.Sqrt(1 - sin2t);
                        Ray refracted = ray;
                        refracted.ox = px; refracted.oy = py; refracted.oz = pz;
                        refracted.dx = (ray.dx + cosi * sx) / eta - cost * sx;
                        refracted.dy = (ray.dy + cosi * sy) / eta - cost * sy;
                        refracted.dz = (ray.dz + cosi * sz) / eta - cost * sz;
                        refracted.ex = qx; refracted.ey = qy; refracted.ez = qz;
                        refracted.m = Multiply(Interface(fs, fp, 0, false), turned);
                        refracted.depth = ray.depth + 1;
                        refracted.inside = !ray.inside;
                        if (refracted.m[0] > 1e-6 && refracted.depth <= 9)
                        {
                            if (refracted.inside)
                            {
                                stack.Push(refracted);
                            }
                            else
                            {
                                Record(refracted, dx0, dy0, dz0, sums, binDegrees, binCount, oriented, turn);
                            }
                        }
                    }
                }
            }
        }

        // A ray that leaves the crystal: its matrix in the frame perpendicular to the plane of scattering, in the bin of its angle
        static void Record(Ray ray, double dx0, double dy0, double dz0, double[][] sums, double binDegrees, int binCount, OrientedSetup oriented, double[] turn)
        {
            int bin;
            if (oriented == null)
            {
                double cosine = Math.Min(1.0, Math.Max(-1.0, ray.dx * dx0 + ray.dy * dy0 + ray.dz * dz0));
                double degrees = Math.Acos(cosine) * 180.0 / Math.PI;
                bin = Math.Min(binCount - 1, (int)(degrees / binDegrees));
            }
            else
            {
                bin = oriented.Bin(turn[0] * ray.dx + turn[1] * ray.dy + turn[2] * ray.dz, turn[3] * ray.dx + turn[4] * ray.dy + turn[5] * ray.dz,
                                   turn[6] * ray.dx + turn[7] * ray.dy + turn[8] * ray.dz);
            }
            // the normal of the plane of scattering
            double qx = dy0 * ray.dz - dz0 * ray.dy, qy = dz0 * ray.dx - dx0 * ray.dz, qz = dx0 * ray.dy - dy0 * ray.dx;
            double ql = Math.Sqrt(qx * qx + qy * qy + qz * qz);
            double[] total;
            if (ql < 1e-9)
            {
                // forward or backward: the plane is any plane, the frame of the ray stays
                total = ray.m;
            }
            else
            {
                qx /= ql; qy /= ql; qz /= ql;
                // the incident light is given in the frame of the normal of the plane, the matrix expects the first frame; the result is turned into the normal
                double[] into = Rotation(Angle(qx, qy, qz, ray.fx, ray.fy, ray.fz, dx0, dy0, dz0));
                total = Multiply(Rotation(Angle(ray.ex, ray.ey, ray.ez, qx, qy, qz, ray.dx, ray.dy, ray.dz)), Multiply(ray.m, into));
            }
            double[] sum = sums[bin];
            for (int i = 0; i < 16; ++i)
            {
                sum[i] += total[i];
            }
        }

        // The orientations of the oriented crystals and the grid of the outgoing directions: the direction of the sun in the world (z up), the cells of
        // the polar angle from the zenith and of the azimuth from that of the sun, folded at 180 degrees (the crystals are mirror symmetric about the plane
        // of the sun and the zenith)
        public sealed class OrientedSetup
        {
            public double d0x, d0y, d0z;   // the direction of travel of the sunlight
            public string kind;            // "plate", "column" or "parry"
            public double tilt;            // radians, the standard deviation of the tilt of the axis
            public int polarCells = 180, azimuthCells = 180;
            double sunAzimuth;

            public OrientedSetup(double sunX, double sunY, double sunZ, string kind, double tiltDegrees)
            {
                double length = Math.Sqrt(sunX * sunX + sunY * sunY + sunZ * sunZ);
                d0x = -sunX / length; d0y = -sunY / length; d0z = -sunZ / length;
                this.kind = kind;
                tilt = tiltDegrees * Math.PI / 180.0;
                sunAzimuth = Math.Atan2(d0y, d0x);
            }

            // The matrix (row major) that takes the frame of the crystal into the world: the axis of the plate vertical or that of the column horizontal, the azimuth
            // about the vertical random, and the tilt of the axis
            public double[] Orientation(Random random)
            {
                double psi = 2 * Math.PI * random.NextDouble();
                double[] baseMatrix;
                if (kind == "plate")
                {
                    // the axis of the crystal along z, any rotation about it (the azimuth below covers that)
                    baseMatrix = new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 };
                }
                else
                {
                    // the axis of the crystal along the world x, a face normal (the y of the crystal) up for the Parry orientation, anywhere about the axis for a column
                    double about = kind == "parry" ? 0 : psi;
                    double c = Math.Cos(about), s = Math.Sin(about);
                    // crystal (x, y, z) -> rotate by `about` about z, then z -> x, y -> z, x -> y
                    // columns of the matrix are the images of the crystal axes
                    double[] ex = { c, s, 0 }, ey = { -s, c, 0 }, ez = { 0, 0, 1 };
                    baseMatrix = new double[]
                    {
                        // world = [ez, ex, ey] components: crystal z -> world x, crystal x -> world y, crystal y -> world z
                        0, 0, 0, 0, 0, 0, 0, 0, 0
                    };
                    // image of a crystal vector (a, b, c3): a ex + b ey + c3 ez in the intermediate frame, then (x, y, z) -> (z, x, y) of that frame
                    double[][] image = new double[3][];
                    image[0] = new double[] { ex[2], ex[0], ex[1] };
                    image[1] = new double[] { ey[2], ey[0], ey[1] };
                    image[2] = new double[] { ez[2], ez[0], ez[1] };
                    for (int col = 0; col < 3; ++col)
                    {
                        for (int row = 0; row < 3; ++row)
                        {
                            baseMatrix[row * 3 + col] = image[col][row];
                        }
                    }
                }
                // the tilt: a rotation about a horizontal axis of random direction by a half normal angle
                double u1 = Math.Max(random.NextDouble(), 1e-300), u2 = random.NextDouble();
                double angle = tilt * Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
                double axisAzimuth = 2 * Math.PI * random.NextDouble();
                double kx = Math.Cos(axisAzimuth), ky = Math.Sin(axisAzimuth);
                double ca = Math.Cos(angle), sa = Math.Sin(angle);
                // Rodrigues with the axis (kx, ky, 0)
                double[] tiltMatrix =
                {
                    ca + kx * kx * (1 - ca), kx * ky * (1 - ca), ky * sa,
                    kx * ky * (1 - ca), ca + ky * ky * (1 - ca), -kx * sa,
                    -ky * sa, kx * sa, ca
                };
                // the azimuth about the vertical
                double ap = 2 * Math.PI * random.NextDouble();
                double cp = Math.Cos(ap), sp = Math.Sin(ap);
                double[] azimuth = { cp, -sp, 0, sp, cp, 0, 0, 0, 1 };
                return Multiply3(azimuth, Multiply3(tiltMatrix, baseMatrix));
            }

            static double[] Multiply3(double[] a, double[] b)
            {
                double[] c = new double[9];
                for (int i = 0; i < 3; ++i)
                {
                    for (int j = 0; j < 3; ++j)
                    {
                        double sum = 0;
                        for (int k = 0; k < 3; ++k)
                        {
                            sum += a[i * 3 + k] * b[k * 3 + j];
                        }
                        c[i * 3 + j] = sum;
                    }
                }
                return c;
            }

            public int Count { get { return polarCells * azimuthCells; } }

            // The cell of the direction (x, y, z) of travel in the world
            public int Bin(double x, double y, double z)
            {
                double polar = Math.Acos(Math.Min(1.0, Math.Max(-1.0, z)));
                double azimuth = Math.Atan2(y, x) - sunAzimuth;
                azimuth = Math.Abs(Math.IEEERemainder(azimuth, 2 * Math.PI));
                int a = Math.Min(polarCells - 1, (int)(polar / Math.PI * polarCells));
                int b = Math.Min(azimuthCells - 1, (int)(azimuth / Math.PI * azimuthCells));
                return a * azimuthCells + b;
            }
        }

        // The tables of the sunlight through oriented crystals: P11, P12, P33 and P34 per steradian, per wavelength and cell of the outgoing direction
        public sealed class OrientedTable
        {
            public double wavelengthStart, wavelengthStep;
            public int wavelengthCount, polarCells, azimuthCells;
            public double[][] p11, p12, p33, p34;
            public double sunAzimuth, d0x, d0y, d0z;

            // The table of the file of that key in the temporary directory, or the one that make() computes
            public static OrientedTable Cached(string key, Func<OrientedTable> make)
            {
                string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "magi_ice_" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(key)), 0, 8) + ".bin");
                try
                {
                    if (System.IO.File.Exists(path))
                    {
                        using (System.IO.BinaryReader reader = new System.IO.BinaryReader(System.IO.File.OpenRead(path)))
                        {
                            OrientedTable table = new OrientedTable();
                            table.wavelengthStart = reader.ReadDouble();
                            table.wavelengthStep = reader.ReadDouble();
                            table.wavelengthCount = reader.ReadInt32();
                            table.polarCells = reader.ReadInt32();
                            table.azimuthCells = reader.ReadInt32();
                            table.d0x = reader.ReadDouble(); table.d0y = reader.ReadDouble(); table.d0z = reader.ReadDouble();
                            table.sunAzimuth = Math.Atan2(table.d0y, table.d0x);
                            double[][][] elements = new double[4][][];
                            for (int e = 0; e < 4; ++e)
                            {
                                elements[e] = new double[table.wavelengthCount][];
                                for (int w = 0; w < table.wavelengthCount; ++w)
                                {
                                    elements[e][w] = new double[table.polarCells * table.azimuthCells];
                                    for (int c = 0; c < elements[e][w].Length; ++c)
                                    {
                                        elements[e][w][c] = reader.ReadDouble();
                                    }
                                }
                            }
                            table.p11 = elements[0]; table.p12 = elements[1]; table.p33 = elements[2]; table.p34 = elements[3];
                            return table;
                        }
                    }
                }
                catch (Exception)
                {
                    // a damaged or half written file: compute it again
                }
                OrientedTable made = make();
                try
                {
                    string temporary = path + "." + Environment.ProcessId + ".tmp";
                    using (System.IO.BinaryWriter writer = new System.IO.BinaryWriter(System.IO.File.Create(temporary)))
                    {
                        writer.Write(made.wavelengthStart); writer.Write(made.wavelengthStep); writer.Write(made.wavelengthCount);
                        writer.Write(made.polarCells); writer.Write(made.azimuthCells);
                        writer.Write(made.d0x); writer.Write(made.d0y); writer.Write(made.d0z);
                        foreach (double[][] element in new double[][][] { made.p11, made.p12, made.p33, made.p34 })
                        {
                            for (int w = 0; w < made.wavelengthCount; ++w)
                            {
                                for (int c = 0; c < element[w].Length; ++c)
                                {
                                    writer.Write(element[w][c]);
                                }
                            }
                        }
                    }
                    System.IO.File.Move(temporary, path, true);
                }
                catch (Exception)
                {
                    // a temporary directory that cannot be written: no cache
                }
                return made;
            }

            public static OrientedTable Build(OrientedSetup setup, double aspect, double diffractionDegrees, int orientations, double wavelengthStep)
            {
                OrientedTable table = new OrientedTable();
                table.wavelengthStart = 360.0;
                table.wavelengthStep = wavelengthStep;
                table.wavelengthCount = (int)Math.Round((830.0 - 360.0) / wavelengthStep) + 1;
                table.polarCells = setup.polarCells;
                table.azimuthCells = setup.azimuthCells;
                table.d0x = setup.d0x; table.d0y = setup.d0y; table.d0z = setup.d0z;
                table.sunAzimuth = Math.Atan2(setup.d0y, setup.d0x);
                int count = setup.Count;
                table.p11 = new double[table.wavelengthCount][];
                table.p12 = new double[table.wavelengthCount][];
                table.p33 = new double[table.wavelengthCount][];
                table.p34 = new double[table.wavelengthCount][];
                double cell = Math.PI / setup.polarCells;
                System.Threading.Tasks.Parallel.For(0, table.wavelengthCount, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, (int w) =>
                {
                    double index = Interpolate(table.wavelengthStart + w * wavelengthStep);
                    double[][] sums = new double[count][];
                    for (int j = 0; j < count; ++j)
                    {
                        sums[j] = new double[16];
                    }
                    Trace(index, aspect, orientations, 0, sums, 20261228, setup);
                    // the Gaussian blur of the diffraction in the two angles (the azimuth blur wider by 1 / sin of the polar angle), mirrored at the edges
                    double sigmaCells = diffractionDegrees / (cell * 180.0 / Math.PI);
                    double[] smooth = new double[count * 16];
                    double[] work = new double[count * 16];
                    for (int pass = 0; pass < 2; ++pass)
                    {
                        double[] source = pass == 0 ? null : work;
                        for (int a = 0; a < setup.polarCells; ++a)
                        {
                            double sinPolar = Math.Max(Math.Sin((a + 0.5) * cell), 0.05);
                            double sigma = pass == 0 ? sigmaCells : Math.Min(sigmaCells / sinPolar, 30.0);
                            int half = Math.Max(1, (int)Math.Ceiling(4 * sigma));
                            double[] kernel = new double[2 * half + 1];
                            double kernelSum = 0;
                            for (int k = -half; k <= half; ++k)
                            {
                                kernel[k + half] = Math.Exp(-0.5 * k * k / (sigma * sigma));
                                kernelSum += kernel[k + half];
                            }
                            for (int b = 0; b < setup.azimuthCells; ++b)
                            {
                                for (int k = -half; k <= half; ++k)
                                {
                                    int aa = a, bb = b;
                                    if (pass == 0)
                                    {
                                        aa = a + k;
                                        if (aa < 0) { aa = -aa - 1; }
                                        if (aa >= setup.polarCells) { aa = 2 * setup.polarCells - aa - 1; }
                                        if (aa < 0 || aa >= setup.polarCells) { continue; }
                                    }
                                    else
                                    {
                                        bb = b + k;
                                        if (bb < 0) { bb = -bb - 1; }
                                        if (bb >= setup.azimuthCells) { bb = 2 * setup.azimuthCells - bb - 1; }
                                        if (bb < 0 || bb >= setup.azimuthCells) { continue; }
                                    }
                                    double weight = kernel[k + half] / kernelSum;
                                    int destination = (a * setup.azimuthCells + b) * 16;
                                    for (int i = 0; i < 16; ++i)
                                    {
                                        if (pass == 0)
                                        {
                                            work[destination + i] += weight * sums[aa * setup.azimuthCells + bb][i];
                                        }
                                        else
                                        {
                                            smooth[destination + i] += weight * work[(aa * setup.azimuthCells + bb) * 16 + i];
                                        }
                                    }
                                }
                            }
                        }
                    }
                    double[] a11 = new double[count], a12 = new double[count], a33 = new double[count], a34 = new double[count];
                    for (int a = 0; a < setup.polarCells; ++a)
                    {
                        // per steradian: the cell has the solid angle 2 sin(polar) dpolar dazimuth (the fold doubles it)
                        double solid = 2 * Math.Sin((a + 0.5) * cell) * cell * (Math.PI / setup.azimuthCells);
                        for (int b = 0; b < setup.azimuthCells; ++b)
                        {
                            int c = a * setup.azimuthCells + b;
                            double[] m = new double[16];
                            Array.Copy(smooth, c * 16, m, 0, 16);
                            a11[c] = m[0] / solid;
                            a12[c] = -0.5 * (m[4] + m[1]) / solid;
                            a33[c] = 0.5 * (m[10] + m[15]) / solid;
                            a34[c] = -0.5 * (m[11] - m[14]) / solid;
                        }
                    }
                    // normalised: the integral of P11 over the sphere is one
                    double total = 0;
                    for (int a = 0; a < setup.polarCells; ++a)
                    {
                        double solid = 2 * Math.Sin((a + 0.5) * cell) * cell * (Math.PI / setup.azimuthCells);
                        for (int b = 0; b < setup.azimuthCells; ++b)
                        {
                            total += a11[a * setup.azimuthCells + b] * solid;
                        }
                    }
                    for (int c = 0; c < count; ++c)
                    {
                        a11[c] /= total; a12[c] /= total; a33[c] /= total; a34[c] /= total;
                    }
                    table.p11[w] = a11; table.p12[w] = a12; table.p33[w] = a33; table.p34[w] = a34;
                });
                return table;
            }

            // The value of an array of a wavelength node at the direction (x, y, z) of travel, bilinear in the cells
            double Sample(double[] values, double x, double y, double z)
            {
                double polar = Math.Acos(Math.Min(1.0, Math.Max(-1.0, z))) / Math.PI * polarCells - 0.5;
                double azimuth = Math.Abs(Math.IEEERemainder(Math.Atan2(y, x) - sunAzimuth, 2 * Math.PI)) / Math.PI * azimuthCells - 0.5;
                int a0 = (int)Math.Floor(polar), b0 = (int)Math.Floor(azimuth);
                double fa = polar - a0, fb = azimuth - b0;
                double sum = 0;
                for (int da = 0; da < 2; ++da)
                {
                    for (int db = 0; db < 2; ++db)
                    {
                        int a = Math.Min(polarCells - 1, Math.Max(0, a0 + da));
                        int b = b0 + db;
                        if (b < 0) { b = -b - 1; }
                        if (b >= azimuthCells) { b = 2 * azimuthCells - b - 1; }
                        b = Math.Min(azimuthCells - 1, Math.Max(0, b));
                        sum += (da == 0 ? 1 - fa : fa) * (db == 0 ? 1 - fb : fb) * values[a * azimuthCells + b];
                    }
                }
                return sum;
            }

            // The element of the wavelength lambda (nm) at the direction of travel
            public double Value(double[][] element, double lambda, double x, double y, double z)
            {
                double position = (lambda - wavelengthStart) / wavelengthStep;
                position = Math.Min(Math.Max(position, 0), wavelengthCount - 1.000001);
                int w = (int)position;
                double f = position - w;
                return (1 - f) * Sample(element[w], x, y, z) + f * Sample(element[w + 1], x, y, z);
            }
        }

        // The species of random hexagonal prisms
        public static MieSpecies Build(double aspect, double diffractionDegrees, int orientations, double wavelengthStep)
        {
            double binDegrees = 0.1;
            int binCount = 1800;
            int wavelengthCount = (int)Math.Round((830.0 - 360.0) / wavelengthStep) + 1;
            double[][] p11 = new double[wavelengthCount][], p12 = new double[wavelengthCount][], p33 = new double[wavelengthCount][], p34 = new double[wavelengthCount][];
            double[] angles = new double[binCount + 2];
            angles[0] = 0;
            for (int j = 0; j < binCount; ++j)
            {
                angles[j + 1] = (j + 0.5) * binDegrees * Math.PI / 180.0;
            }
            angles[binCount + 1] = Math.PI;
            System.Threading.Tasks.Parallel.For(0, wavelengthCount, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, (int w) =>
            {
                double lambda = 360.0 + w * wavelengthStep;
                double index = Interpolate(lambda);
                double[][] sums = new double[binCount][];
                for (int j = 0; j < binCount; ++j)
                {
                    sums[j] = new double[16];
                }
                Trace(index, aspect, orientations, binDegrees, sums, 20261227);
                // the Gaussian blur of the angle, the sums mirrored at 0 and 180 degrees
                double sigmaBins = diffractionDegrees / binDegrees;
                int half = Math.Max(1, (int)Math.Ceiling(4 * sigmaBins));
                double[] kernel = new double[2 * half + 1];
                double kernelSum = 0;
                for (int k = -half; k <= half; ++k)
                {
                    kernel[k + half] = Math.Exp(-0.5 * k * k / (sigmaBins * sigmaBins));
                    kernelSum += kernel[k + half];
                }
                double[] smooth = new double[binCount * 16];
                for (int j = 0; j < binCount; ++j)
                {
                    for (int k = -half; k <= half; ++k)
                    {
                        int source = j + k;
                        if (source < 0)
                        {
                            source = -source - 1;
                        }
                        if (source >= binCount)
                        {
                            source = 2 * binCount - source - 1;
                        }
                        if (source < 0 || source >= binCount)
                        {
                            continue;
                        }
                        double weight = kernel[k + half] / kernelSum;
                        for (int i = 0; i < 16; ++i)
                        {
                            smooth[j * 16 + i] += weight * sums[source][i];
                        }
                    }
                }
                double[] a11 = new double[binCount + 2], a12 = new double[binCount + 2], a33 = new double[binCount + 2], a34 = new double[binCount + 2];
                for (int j = 0; j < binCount; ++j)
                {
                    // per steradian: the sum over the ring of the bin
                    double ring = 2 * Math.PI * Math.Sin(angles[j + 1]) * binDegrees * Math.PI / 180.0;
                    double[] m = new double[16];
                    Array.Copy(smooth, j * 16, m, 0, 16);
                    a11[j + 1] = m[0] / ring;
                    a12[j + 1] = -0.5 * (m[4] + m[1]) / ring;
                    a33[j + 1] = 0.5 * (m[10] + m[15]) / ring;
                    a34[j + 1] = -0.5 * (m[11] - m[14]) / ring;
                }
                a11[0] = a11[1]; a12[0] = a12[1]; a33[0] = a33[1]; a34[0] = a34[1];
                a11[binCount + 1] = a11[binCount]; a12[binCount + 1] = a12[binCount]; a33[binCount + 1] = a33[binCount]; a34[binCount + 1] = a34[binCount];
                p11[w] = a11; p12[w] = a12; p33[w] = a33; p34[w] = a34;
            });
            return new MieSpecies(360.0, wavelengthStep, wavelengthCount, angles, p11, p12, p33, p34);
        }

        static double Interpolate(double lambda)
        {
            if (lambda <= indexWavelength[0])
            {
                return indexValue[0];
            }
            for (int i = 1; i < indexWavelength.Length; ++i)
            {
                if (lambda <= indexWavelength[i])
                {
                    double t = (lambda - indexWavelength[i - 1]) / (indexWavelength[i] - indexWavelength[i - 1]);
                    return indexValue[i - 1] + t * (indexValue[i] - indexValue[i - 1]);
                }
            }
            return indexValue[indexValue.Length - 1];
        }
    }
}
