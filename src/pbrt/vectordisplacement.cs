// (not in pbrt-v4) vectordisplacement.cs
//
// Vector displacement: the displacement is a vector V(u, v) in the tangent frame (T, B, N) of the base surface, or in object space,
// not a distance along the normal, so the displaced surface can overhang and curl back over itself (mushrooms, ears, hooks), which a
// height map cannot describe. A vector displacement is a 3 channel map: a floating point image ("string vectormap"), or three
// expressions of u and v ("string functionx", "functiony", "functionz", bounded by interval arithmetic as in shellexpression.cs).
//
// There are two implementations that displace the same surface, to be compared side by side:
//
//  * Tessellated (the way pbrt-v4 displaces a "plymesh"): the mesh is refined until its edges are shorter than "edgelength" and every
//    vertex moves by the vector. Shape "plymesh" takes "string vectormap" instead of "texture displacement".
//
//  * Tessellation free (the shell framework of displacedmesh.cs): Shape "displacedmesh" takes the same parameters. A height map has the
//    nonlinear prism traversal of Ogaki, which needs a height field over the prism, so a vector displacement cannot use it. Here every
//    base triangle is a primitive of the BVH whose box bounds its displaced surface, and the min-max pyramid of the map has a three
//    dimensional box per node: the box of the vectors under the node, carried through the frame (the point of a node is
//    P(a, b) + Vx T(a, b) + Vy B(a, b) + Vz N(a, b), which is multi-affine in (Vx, Vy, Vz, a, b), so the extremes are at the corners of
//    the box of the vectors and of the (a, b) rectangle: 32 evaluations bound a node exactly). Boxes are traversed front to back by
//    the ray; a leaf is a cell of the map whose two micro triangles are clipped to the base triangle, embedded and intersected. The
//    clip makes two triangles that share an edge produce the same polyline on the edge, so the surface is watertight. No geometry is
//    created and the BVH does not change when the map does.
//    The boxes are loose around a slanted piece of surface, so the nodes of an image map are also bounded by the slab of an affine
//    fit ("bool affine", true; "integer affinelevel", 2: the smallest level with a fit): the regression bounds of Thonat et al.,
//    "Regression multi-mipmaps for tessellation-free displacement ray tracing" (SIGGRAPH Asia 2026), which their paper leaves to
//    future work for vectors. Each node keeps, per component, the least squares plane of its vectors over the grid and the largest
//    residual; with the base point and the frame affine over the node, the displaced points lie within a slab about a parallelogram
//    (AffineSlab), and the ray is clipped to that slab after the box. A third to two fifths fewer nodes; 16 to 31% less time on a
//    flat base, 3 to 10% on a bent one; 4 bytes a vector of memory.
//
// Surface definition (identical in both): the vertices of a mesh get a frame (T, B, N): N the unit vertex normal; T the sum over the
// triangles around the vertex, weighted by the angle at the vertex, of dP/du (from the uv of the triangle), made orthogonal to N;
// B = s N x T, where s = +-1 follows the orientation of the uv map. A point of the base triangle has the frame that is the linear
// interpolation of the frames of its vertices (not renormalized, which keeps the bounds exact). The displaced point is
// P + Vx T + Vy B + Vz N, in object space. With "string vectorspace" "object" the frame is the identity: V is an object space vector.
// The vector of an image is vectorscale * (rgb - vectorbias): 0.5 is the usual bias for an 8 bit map.

using System;
using System.Collections.Generic;

namespace pbrt
{

    // VectorFrames Definition: the frame of every vertex of a mesh
    public static unsafe class VectorFrames
    {
        // The unit tangent T and the handedness s (+1 or -1) of every vertex; n must be unit length. The frame is (T, s N x T, N).
        public static void Compute(Point3f[] p, Normal3f[] n, Point2f[] uv, int[] indices, int vertexCount, out Vector3<double>[] tangents,
                                   out double[] handedness)
        {
            Vector3<double>[] sum = new Vector3<double>[vertexCount];
            double[] sign = new double[vertexCount];
            for (int t = 0; t < indices.Length / 3; ++t)
            {
                int[] v = new int[] { indices[3 * t], indices[3 * t + 1], indices[3 * t + 2] };
                Vector3<double>[] q = new Vector3<double>[3];
                for (int k = 0; k < 3; ++k)
                {
                    q[k] = new Vector3<double>(p[v[k]].x, p[v[k]].y, p[v[k]].z);
                }
                Vector3<double> e1 = q[1] - q[0], e2 = q[2] - q[0];
                double du1 = uv[v[1]].x - uv[v[0]].x, dv1 = uv[v[1]].y - uv[v[0]].y;
                double du2 = uv[v[2]].x - uv[v[0]].x, dv2 = uv[v[2]].y - uv[v[0]].y;
                double determinant = du1 * dv2 - du2 * dv1;
                if (std.abs(determinant) < 1e-300)
                {
                    continue;
                }
                Vector3<double> dpdu = (e1 * dv2 - e2 * dv1) * (1 / determinant);
                Vector3<double> dpdv = (e2 * du1 - e1 * du2) * (1 / determinant);
                Vector3<double> faceCross = Cross(dpdu, dpdv);
                if (LengthSquared(dpdu) == 0)
                {
                    continue;
                }
                Vector3<double> unitU = SafeNormalize(dpdu);
                for (int k = 0; k < 3; ++k)
                {
                    Vector3<double> a = SafeNormalize(q[(k + 1) % 3] - q[k]), b = SafeNormalize(q[(k + 2) % 3] - q[k]);
                    double angle = std.acos(std.max(-1, std.min(1, Dot(a, b))));
                    sum[v[k]] = sum[v[k]] + unitU * angle;
                    Vector3<double> unitNormal = new Vector3<double>(n[v[k]].x, n[v[k]].y, n[v[k]].z);
                    sign[v[k]] += angle * (Dot(faceCross, unitNormal) >= 0 ? 1 : -1);
                }
            }
            tangents = new Vector3<double>[vertexCount];
            handedness = new double[vertexCount];
            for (int i = 0; i < vertexCount; ++i)
            {
                Vector3<double> normal = new Vector3<double>(n[i].x, n[i].y, n[i].z);
                Vector3<double> tangent = sum[i] - normal * Dot(sum[i], normal);
                if (LengthSquared(tangent) < 1e-24)
                {
                    Vector3f s, t;
                    Vector3f nf = new Vector3f((Float)normal.x, (Float)normal.y, (Float)normal.z);
                    pbrt.CoordinateSystem(nf, &s, &t);
                    tangent = new Vector3<double>(s.x, s.y, s.z);
                }
                tangents[i] = SafeNormalize(tangent);
                handedness[i] = sign[i] >= 0 ? 1 : -1;
            }
        }
    }

    // VectorMapImage Definition: a 3 channel floating point image sampled by the texels, as the grid of a map
    public sealed class VectorMapImage
    {
        public VectorMapImage(string filename, double scale, double bias)
        {
            ImageAndMetadata loaded = Image.Read(filename, ColorEncoding.Linear);
            Image image = loaded.image;
            if (image.NChannels() < 3)
            {
                pbrt.ErrorExit("vector displacement map \"" + filename + "\" must have three channels.");
            }
            // The channels named R, G, B where the file names them (an OpenEXR file keeps its channels in the order of their names,
            // B, G, R), and the first three otherwise
            int[] channel = { 0, 1, 2 };
            ImageChannelDesc named = image.GetChannelDesc(new string[] { "R", "G", "B" });
            if (named.size() == 3)
            {
                channel[0] = named.offset[0];
                channel[1] = named.offset[1];
                channel[2] = named.offset[2];
            }
            width = image.Resolution().x;
            height = image.Resolution().y;
            values = new float[3 * width * height];
            for (int y = 0; y < height; ++y)
            {
                for (int x = 0; x < width; ++x)
                {
                    for (int c = 0; c < 3; ++c)
                    {
                        // Row 0 of the grid is v = 0, which is the last row of the image (as for the image textures of pbrt)
                        values[3 * (y * width + x) + c] = (float)(scale * (image.GetChannel(new Point2i(x, height - 1 - y), channel[c]) - bias));
                    }
                }
            }
        }

        // A map from vectors given directly (row 0 is v = 0)
        public VectorMapImage(int width, int height, float[] values)
        {
            this.width = width;
            this.height = height;
            this.values = values;
        }

        // The vector at (u, v) by bilinear interpolation of the texels; at the texel centers it is exactly the value of the texel
        public void Bilinear(double u, double v, out double x, out double y, out double z)
        {
            double fx = std.max(0, std.min(1, u)) * (width - 1), fy = std.max(0, std.min(1, v)) * (height - 1);
            int ix = std.min((int)fx, std.max(0, width - 2)), iy = std.min((int)fy, std.max(0, height - 2));
            double tx = fx - ix, ty = fy - iy;
            int ix1 = std.min(ix + 1, width - 1), iy1 = std.min(iy + 1, height - 1);
            double[] result = new double[3];
            for (int c = 0; c < 3; ++c)
            {
                double a = values[3 * (iy * width + ix) + c], b = values[3 * (iy * width + ix1) + c];
                double d = values[3 * (iy1 * width + ix) + c], e = values[3 * (iy1 * width + ix1) + c];
                result[c] = (1 - ty) * ((1 - tx) * a + tx * b) + ty * ((1 - tx) * d + tx * e);
            }
            x = result[0];
            y = result[1];
            z = result[2];
        }

        public readonly int width, height;
        public readonly float[] values;
    }

    // ShellVectorField Definition: a vector displacement on a grid of cellsX x cellsY cells, with the box of the vectors under every node
    // of a quadtree (level 0: a cell, level k: 2^k x 2^k cells)
    public abstract class ShellVectorField
    {
        protected ShellVectorField(int cellsX, int cellsY)
        {
            this.cellsX = cellsX;
            this.cellsY = cellsY;
            int levelCount = 1;
            int sizeX = cellsX, sizeY = cellsY;
            while (sizeX > 1 || sizeY > 1)
            {
                sizeX = (sizeX + 1) / 2;
                sizeY = (sizeY + 1) / 2;
                ++levelCount;
            }
            levels = levelCount;
        }

        // The vector at a grid point
        public abstract void Sample(int x, int y, out double vx, out double vy, out double vz);

        // The box of the vectors of the grid points under a node: box[0..2] the lowest and box[3..5] the highest components
        public abstract void NodeBox(int level, int i, int j, double[] box);

        // The affine bound of the vectors of the grid points under a node (the regression of Thonat et al., "Regression multi-mipmaps
        // for tessellation-free displacement ray tracing", 2026, here for the three components of a vector): with (x0, y0) the lower
        // corner of the node, the component k of the vector at the grid point (x, y) is within
        //   affine[k] + affine[3 + k] (x - x0) + affine[6 + k] (y - y0) -/+ affine[9 + k].
        // False where the field has none for the node.
        public virtual bool NodeAffine(int level, int i, int j, double[] affine)
        {
            return false;
        }

        public int LevelWidth(int level)
        {
            return ((cellsX - 1) >> level) + 1;
        }

        public int LevelHeight(int level)
        {
            return ((cellsY - 1) >> level) + 1;
        }

        public readonly int cellsX, cellsY, levels;
    }

    // ShellVectorGrid Definition: the vectors of an image, with a min-max pyramid of boxes
    public sealed class ShellVectorGrid : ShellVectorField
    {
        public ShellVectorGrid(VectorMapImage image)
            : base(image.width - 1, image.height - 1)
        {
            this.image = image;
            pyramid = new float[levels][];
            for (int level = 1; level < levels; ++level)
            {
                int nodesX = LevelWidth(level), nodesY = LevelHeight(level);
                float[] boxes = new float[6 * nodesX * nodesY];
                int size = 1 << level;
                for (int j = 0; j < nodesY; ++j)
                {
                    for (int i = 0; i < nodesX; ++i)
                    {
                        int x0 = i * size, x1 = std.min((i + 1) * size, cellsX), y0 = j * size, y1 = std.min((j + 1) * size, cellsY);
                        float[] box = new float[6];
                        for (int c = 0; c < 3; ++c)
                        {
                            box[c] = float.MaxValue;
                            box[3 + c] = float.MinValue;
                        }
                        if (level == 1)
                        {
                            for (int y = y0; y <= y1; ++y)
                            {
                                for (int x = x0; x <= x1; ++x)
                                {
                                    for (int c = 0; c < 3; ++c)
                                    {
                                        float value = image.values[3 * (y * image.width + x) + c];
                                        box[c] = std.min(box[c], value);
                                        box[3 + c] = std.max(box[3 + c], value);
                                    }
                                }
                            }
                        }
                        else
                        {
                            // The union of the children (which share the vertices on their common boundary)
                            for (int cj = 2 * j; cj <= 2 * j + 1; ++cj)
                            {
                                for (int ci = 2 * i; ci <= 2 * i + 1; ++ci)
                                {
                                    if (ci < LevelWidth(level - 1) && cj < LevelHeight(level - 1))
                                    {
                                        int child = 6 * (cj * LevelWidth(level - 1) + ci);
                                        for (int c = 0; c < 3; ++c)
                                        {
                                            box[c] = std.min(box[c], pyramid[level - 1][child + c]);
                                            box[3 + c] = std.max(box[3 + c], pyramid[level - 1][child + 3 + c]);
                                        }
                                    }
                                }
                            }
                        }
                        Array.Copy(box, 0, boxes, 6 * (j * nodesX + i), 6);
                    }
                }
                pyramid[level] = boxes;
            }
        }

        public override void Sample(int x, int y, out double vx, out double vy, out double vz)
        {
            int offset = 3 * (y * image.width + x);
            vx = image.values[offset];
            vy = image.values[offset + 1];
            vz = image.values[offset + 2];
        }

        public override bool NodeAffine(int level, int i, int j, double[] affine)
        {
            float[] levelAffine = regressions != null ? regressions[level] : null;
            if (levelAffine == null)
            {
                return false;
            }
            int at = 12 * (j * LevelWidth(level) + i);
            for (int c = 0; c < 12; ++c)
            {
                affine[c] = levelAffine[at + c];
            }
            return true;
        }

        // Fits the affine bounds of the nodes from the level `minimumLevel` up: per component the slopes and the centre by least
        // squares over the grid points of the node (on a regular grid the two slopes separate), and the error as the largest residual
        // at a grid point, around a centre that is moved to the middle of the residuals. The numbers are stored in 32 bits; the error
        // is that of the stored slopes and centre, rounded up.
        public void BuildAffine(int minimumLevel)
        {
            regressions = new float[levels][];
            for (int level = std.max(minimumLevel, 1); level < levels; ++level)
            {
                int size = 1 << level;
                int nodesX = LevelWidth(level), nodesY = LevelHeight(level);
                float[] levelAffine = new float[12 * nodesX * nodesY];
                regressions[level] = levelAffine;
                System.Threading.Tasks.Parallel.For(0, nodesY, (int j) =>
                {
                    int y0 = j * size;
                    int ny = std.min(size, cellsY - y0);
                    for (int i = 0; i < nodesX; ++i)
                    {
                        int x0 = i * size;
                        int nx = std.min(size, cellsX - x0);
                        double meanX = 0.5 * nx, meanY = 0.5 * ny;
                        double varianceX = nx * (nx + 1.0) * (nx + 2.0) / 12 * (ny + 1), varianceY = ny * (ny + 1.0) * (ny + 2.0) / 12 * (nx + 1);
                        int at = 12 * (j * nodesX + i);
                        for (int c = 0; c < 3; ++c)
                        {
                            double sum = 0, sumX = 0, sumY = 0;
                            for (int y = 0; y <= ny; ++y)
                            {
                                for (int x = 0; x <= nx; ++x)
                                {
                                    double value = image.values[3 * ((y0 + y) * image.width + x0 + x) + c];
                                    sum += value;
                                    sumX += (x - meanX) * value;
                                    sumY += (y - meanY) * value;
                                }
                            }
                            float slopeX = (float)(sumX / varianceX), slopeY = (float)(sumY / varianceY);
                            double centre = sum / ((nx + 1.0) * (ny + 1.0)) - slopeX * meanX - slopeY * meanY;
                            double low = double.MaxValue, high = double.MinValue;
                            for (int y = 0; y <= ny; ++y)
                            {
                                for (int x = 0; x <= nx; ++x)
                                {
                                    double residual = image.values[3 * ((y0 + y) * image.width + x0 + x) + c] - (centre + (double)slopeX * x + (double)slopeY * y);
                                    low = std.min(low, residual);
                                    high = std.max(high, residual);
                                }
                            }
                            float stored = (float)(centre + 0.5 * (low + high));
                            double error = 0.5 * (high - low) + std.abs(stored - (centre + 0.5 * (low + high)));
                            levelAffine[at + c] = stored;
                            levelAffine[at + 3 + c] = slopeX;
                            levelAffine[at + 6 + c] = slopeY;
                            levelAffine[at + 9 + c] = std.nextafter((float)(error * (1 + 1e-6)), float.PositiveInfinity);
                        }
                    }
                });
            }
        }

        public override void NodeBox(int level, int i, int j, double[] box)
        {
            if (level == 0)
            {
                for (int c = 0; c < 3; ++c)
                {
                    box[c] = double.MaxValue;
                    box[3 + c] = double.MinValue;
                }
                for (int y = j; y <= j + 1; ++y)
                {
                    for (int x = i; x <= i + 1; ++x)
                    {
                        int offset = 3 * (y * image.width + x);
                        for (int c = 0; c < 3; ++c)
                        {
                            box[c] = std.min(box[c], image.values[offset + c]);
                            box[3 + c] = std.max(box[3 + c], image.values[offset + c]);
                        }
                    }
                }
                return;
            }
            int index = 6 * (j * LevelWidth(level) + i);
            for (int c = 0; c < 6; ++c)
            {
                box[c] = pyramid[level][index + c];
            }
        }

        public int ByteCount()
        {
            long total = 4L * image.values.Length;
            for (int level = 1; level < levels; ++level)
            {
                total += 4L * pyramid[level].Length;
            }
            return (int)std.min(total, int.MaxValue);
        }

        private readonly VectorMapImage image;
        private readonly float[][] pyramid;
        private float[][] regressions;
    }

    // ShellVectorProcedural Definition: three expressions of (u, v), bounded with interval arithmetic
    public sealed class ShellVectorProcedural : ShellVectorField
    {
        public ShellVectorProcedural(ShellExpression x, ShellExpression y, ShellExpression z, int depth, double scale)
            : base(1 << depth, 1 << depth)
        {
            expressions = new ShellExpression[] { x, y, z };
            this.scale = scale;
        }

        public override void Sample(int x, int y, out double vx, out double vy, out double vz)
        {
            double u = (double)x / cellsX, v = (double)y / cellsY;
            vx = scale * expressions[0].Evaluate(u, v);
            vy = scale * expressions[1].Evaluate(u, v);
            vz = scale * expressions[2].Evaluate(u, v);
        }

        public override unsafe void NodeBox(int level, int i, int j, double[] box)
        {
            int size = 1 << level;
            double u0 = (double)(i * size) / cellsX, u1 = (double)std.min((i + 1) * size, cellsX) / cellsX;
            double v0 = (double)(j * size) / cellsY, v1 = (double)std.min((j + 1) * size, cellsY) / cellsY;
            for (int c = 0; c < 3; ++c)
            {
                double high;
                double low;
                expressions[c].Bounds(u0, u1, v0, v1, &low, &high);
                double a = scale * low, b = scale * high;
                box[c] = std.min(a, b);
                box[3 + c] = std.max(a, b);
            }
        }

        private readonly ShellExpression[] expressions;
        private readonly double scale;
    }

    // VectorDisplacedMesh Definition: the base triangles of a mesh, in object space, with their frames and the field
    public sealed class VectorDisplacedMesh
    {
        public VectorDisplacedMesh(Transform renderFromObject, bool reverseOrientation, int[] indices, Point3f[] p, Normal3f[] n,
                                   Point2f[] uv, ShellVectorField field, bool tangentSpace, bool smoothNormals)
        {
            this.renderFromObject = renderFromObject;
            this.objectFromRender = pbrt.Inverse(renderFromObject);
            this.indices = indices;
            this.uv = uv;
            this.field = field;
            this.reverseOrientation = reverseOrientation;
            this.smoothNormals = smoothNormals;
            int vertexCount = p.Length;
            objectP = new Vector3<double>[vertexCount];
            frameT = new Vector3<double>[vertexCount];
            frameB = new Vector3<double>[vertexCount];
            frameN = new Vector3<double>[vertexCount];
            Normal3f[] unit = new Normal3f[vertexCount];
            for (int i = 0; i < vertexCount; ++i)
            {
                unit[i] = pbrt.Normalize(n[i]);
                objectP[i] = new Vector3<double>(p[i].x, p[i].y, p[i].z);
            }
            if (tangentSpace)
            {
                VectorFrames.Compute(p, unit, uv, indices, vertexCount, out Vector3<double>[] tangents, out double[] handedness);
                for (int i = 0; i < vertexCount; ++i)
                {
                    frameN[i] = new Vector3<double>(unit[i].x, unit[i].y, unit[i].z);
                    frameT[i] = tangents[i];
                    frameB[i] = Cross(frameN[i], frameT[i]) * handedness[i];
                }
            }
            else
            {
                for (int i = 0; i < vertexCount; ++i)
                {
                    frameT[i] = new Vector3<double>(1, 0, 0);
                    frameB[i] = new Vector3<double>(0, 1, 0);
                    frameN[i] = new Vector3<double>(0, 0, 1);
                }
            }
            int triangleCount = indices.Length / 3;
            gridCorners = new double[6 * triangleCount];
            tileU = new double[triangleCount];
            tileV = new double[triangleCount];
            normalSign = new double[triangleCount];
            for (int t = 0; t < triangleCount; ++t)
            {
                Point2f t0 = uv[indices[3 * t]], t1 = uv[indices[3 * t + 1]], t2 = uv[indices[3 * t + 2]];
                tileU[t] = std.floor(((double)t0.x + t1.x + t2.x) / 3);
                tileV[t] = std.floor(((double)t0.y + t1.y + t2.y) / 3);
                gridCorners[6 * t] = (t0.x - tileU[t]) * field.cellsX;
                gridCorners[6 * t + 1] = (t0.y - tileV[t]) * field.cellsY;
                gridCorners[6 * t + 2] = (t1.x - tileU[t]) * field.cellsX;
                gridCorners[6 * t + 3] = (t1.y - tileV[t]) * field.cellsY;
                gridCorners[6 * t + 4] = (t2.x - tileU[t]) * field.cellsX;
                gridCorners[6 * t + 5] = (t2.y - tileV[t]) * field.cellsY;
                // The uv are single precision: a corner that is meant to be on a grid point (a tile of an atlas ends exactly on one) is
                // off it by up to 1e-4 of a cell, which would leave a sliver between two faces whose tiles meet there. Snap it.
                for (int k = 0; k < 6; ++k)
                {
                    double rounded = std.rint(gridCorners[6 * t + k]);
                    if (std.abs(gridCorners[6 * t + k] - rounded) < 1e-3)
                    {
                        gridCorners[6 * t + k] = rounded;
                    }
                }
                // The sign that makes the cross product of the tangents of the grid point to the side of the base normal
                double determinant = (gridCorners[6 * t + 2] - gridCorners[6 * t]) * (gridCorners[6 * t + 5] - gridCorners[6 * t + 1]) -
                                     (gridCorners[6 * t + 4] - gridCorners[6 * t]) * (gridCorners[6 * t + 3] - gridCorners[6 * t + 1]);
                Vector3<double>[] q = new Vector3<double>[3];
                Vector3<double> sumN = new Vector3<double>(0, 0, 0);
                for (int k = 0; k < 3; ++k)
                {
                    q[k] = objectP[indices[3 * t + k]];
                    sumN = sumN + frameN[indices[3 * t + k]];
                }
                double side = Dot(Cross(q[1] - q[0], q[2] - q[0]), sumN) >= 0 ? 1 : -1;
                // dX/dx x dX/dy = det(d(a, b)/d(x, y)) (P1 - P0) x (P2 - P0) for V = 0, and det(d(a, b)/d(x, y)) = 1 / determinant
                normalSign[t] = (determinant >= 0 ? 1 : -1) * side;
            }
        }

        public int TriangleCount()
        {
            return indices.Length / 3;
        }

        public readonly Transform renderFromObject, objectFromRender;
        public readonly int[] indices;
        public readonly Point2f[] uv;
        public readonly ShellVectorField field;
        public readonly bool reverseOrientation, smoothNormals;
        // The nodes are also bounded with the slab of their affine fit (ShellVectorField.NodeAffine), where the field has one
        public bool affineBounds = true;
        public readonly Vector3<double>[] objectP, frameT, frameB, frameN;
        public readonly double[] gridCorners, tileU, tileV, normalSign;
    }

    // VectorDisplacedTriangle Definition: one base triangle of a vector displaced mesh
    public sealed unsafe class VectorDisplacedTriangle : Shape
    {
        public VectorDisplacedTriangle(VectorDisplacedMesh mesh, int triIndex)
        {
            this.mesh = mesh;
            this.triIndex = triIndex;
            int i0 = mesh.indices[3 * triIndex], i1 = mesh.indices[3 * triIndex + 1], i2 = mesh.indices[3 * triIndex + 2];
            // The base point and the frame as affine functions of (a, b): X0 + a dX1 + b dX2
            p0 = mesh.objectP[i0];
            dp1 = mesh.objectP[i1] - p0;
            dp2 = mesh.objectP[i2] - p0;
            t0 = mesh.frameT[i0];
            dt1 = mesh.frameT[i1] - t0;
            dt2 = mesh.frameT[i2] - t0;
            binormal0 = mesh.frameB[i0];
            dbinormal1 = mesh.frameB[i1] - binormal0;
            dbinormal2 = mesh.frameB[i2] - binormal0;
            n0 = mesh.frameN[i0];
            dn1 = mesh.frameN[i1] - n0;
            dn2 = mesh.frameN[i2] - n0;
            constantFrame = LengthSquared(dt1) + LengthSquared(dt2) + LengthSquared(dbinormal1) + LengthSquared(dbinormal2) + LengthSquared(dn1) +
                            LengthSquared(dn2) < 1e-24;
            Array.Copy(mesh.gridCorners, 6 * triIndex, corners, 0, 6);
            double ex1 = corners[2] - corners[0], ey1 = corners[3] - corners[1], ex2 = corners[4] - corners[0], ey2 = corners[5] - corners[1];
            double determinant = ex1 * ey2 - ex2 * ey1;
            // (a, b) from the grid point: a = (dx ey2 - dy ex2) / det, b = (ex1 dy - ey1 dx) / det
            aX = ey2 / determinant;
            aY = -ex2 / determinant;
            bX = -ey1 / determinant;
            bY = ex1 / determinant;
            footprintX0 = std.max(0, (int)std.floor(std.min(corners[0], std.min(corners[2], corners[4])) + 1e-9));
            footprintX1 = std.min(mesh.field.cellsX, (int)std.ceil(std.max(corners[0], std.max(corners[2], corners[4])) - 1e-9));
            footprintY0 = std.max(0, (int)std.floor(std.min(corners[1], std.min(corners[3], corners[5])) + 1e-9));
            footprintY1 = std.min(mesh.field.cellsY, (int)std.ceil(std.max(corners[1], std.max(corners[3], corners[5])) - 1e-9));
            bounds = ComputeBounds();
        }

        public override Bounds3f Bounds()
        {
            return bounds;
        }

        public override DirectionCone NormalBounds()
        {
            return DirectionCone.EntireSphere();
        }

        public override pstd.optional<ShapeIntersection> Intersect(Ray ray, Float tMax = Infinity)
        {
            if (!Trace(ray, tMax, false, out VectorHit hit))
            {
                return default;
            }
            SurfaceInteraction intr = InteractionFromHit(ray, hit);
            return new ShapeIntersection(intr, (Float)hit.t);
        }

        public override bool IntersectP(Ray ray, Float tMax = Infinity)
        {
            return Trace(ray, tMax, true, out VectorHit hit);
        }

        public override Float Area()
        {
            int i0 = mesh.indices[3 * triIndex], i1 = mesh.indices[3 * triIndex + 1], i2 = mesh.indices[3 * triIndex + 2];
            Point3f a = mesh.renderFromObject.Apply(new Point3f((Float)mesh.objectP[i0].x, (Float)mesh.objectP[i0].y, (Float)mesh.objectP[i0].z));
            Point3f b = mesh.renderFromObject.Apply(new Point3f((Float)mesh.objectP[i1].x, (Float)mesh.objectP[i1].y, (Float)mesh.objectP[i1].z));
            Point3f c = mesh.renderFromObject.Apply(new Point3f((Float)mesh.objectP[i2].x, (Float)mesh.objectP[i2].y, (Float)mesh.objectP[i2].z));
            return (Float)(0.5 * pbrt.Length(pbrt.Cross(b - a, c - a)));
        }

        public override pstd.optional<ShapeSample> Sample(Point2f u)
        {
            pbrt.ErrorExit("displacedmesh: area lights on a displaced mesh are not supported yet.");
            return default;
        }

        public override Float PDF(Interaction intr)
        {
            pbrt.ErrorExit("displacedmesh: area lights on a displaced mesh are not supported yet.");
            return 0;
        }

        public override pstd.optional<ShapeSample> Sample(ShapeSampleContext ctx, Point2f u)
        {
            pbrt.ErrorExit("displacedmesh: area lights on a displaced mesh are not supported yet.");
            return default;
        }

        public override Float PDF(ShapeSampleContext ctx, Vector3f wi)
        {
            pbrt.ErrorExit("displacedmesh: area lights on a displaced mesh are not supported yet.");
            return 0;
        }

        public override string ToString()
        {
            return pbrt.StringPrintf("[ VectorDisplacedTriangle triIndex: %d ]", triIndex);
        }

        // What the traversal did on the calling thread since the last reset
        public static ShellStatistics ThreadStatistics()
        {
            return Workspace().statistics;
        }

        public static void ResetThreadStatistics()
        {
            Workspace().statistics = new ShellStatistics();
        }

        // Creates the triangles of the mesh from the parameters of a "displacedmesh" shape that has a vector map or functions
        public static pstd.vector<Shape> Create(Transform renderFromObject, bool reverseOrientation, ParameterDictionary parameters,
                                                FileLoc loc)
        {
            DisplacedTriangle.MeshData(parameters.GetOneString("filename", ""), parameters.GetIntArray("indices"),
                                       parameters.GetPoint3fArray("P"), parameters.GetNormal3fArray("N"), parameters.GetPoint2fArray("uv"), loc,
                                       out int[] indices, out Point3f[] p, out Normal3f[] n, out Point2f[] uvArray);
            double scale = parameters.GetOneFloat("vectorscale", 1);
            string space = parameters.GetOneString("vectorspace", "tangent");
            if (space != "tangent" && space != "object")
            {
                pbrt.ErrorExit(loc, "displacedmesh: \"vectorspace\" must be \"tangent\" or \"object\".");
            }
            string mapName = parameters.GetOneString("vectormap", "");
            ShellVectorField field;
            if (mapName.Length != 0)
            {
                VectorMapImage image = new VectorMapImage(pbrt.ResolveFilename(mapName), scale, parameters.GetOneFloat("vectorbias", 0));
                ShellVectorGrid grid = new ShellVectorGrid(image);
                if (parameters.GetOneBool("affine", true))
                {
                    grid.BuildAffine(std.max(1, parameters.GetOneInt("affinelevel", 2)));
                }
                field = grid;
            }
            else
            {
                int resolution = std.max(2, parameters.GetOneInt("resolution", 1024));
                int depth = 1;
                while ((1 << depth) < resolution - 1 && depth < 24)
                {
                    ++depth;
                }
                try
                {
                    field = new ShellVectorProcedural(ShellExpression.Parse(parameters.GetOneString("functionx", "0")),
                                                      ShellExpression.Parse(parameters.GetOneString("functiony", "0")),
                                                      ShellExpression.Parse(parameters.GetOneString("functionz", "0")), depth, scale);
                }
                catch (FormatException e)
                {
                    pbrt.ErrorExit(loc, "displacedmesh: \"string functionx/y/z\": " + e.Message);
                    return null;
                }
            }
            VectorDisplacedMesh mesh = new VectorDisplacedMesh(renderFromObject, reverseOrientation, indices, p, n, uvArray, field,
                                                               space == "tangent", parameters.GetOneBool("smoothnormals", true));
            pstd.vector<Shape> shapes = new pstd.vector<Shape>();
            for (int i = 0; i < mesh.TriangleCount(); ++i)
            {
                shapes.push_back(new VectorDisplacedTriangle(mesh, i));
            }
            return shapes;
        }

        // The result of a trace: the closest hit
        private struct VectorHit
        {
            public double t;
            // The three vertices of the triangle that was hit, embedded in object space, and their grid coordinates
            public Vector3<double> x0, x1, x2;
            public double gx0, gy0, gx1, gy1, gx2, gy2;
            public double hitX, hitY;
            public int cellX, cellY;
        }

        [ThreadStatic]
        private static VectorWorkspace workspace;

        private static VectorWorkspace Workspace()
        {
            if (workspace == null)
            {
                workspace = new VectorWorkspace();
            }
            return workspace;
        }

        // The scratch memory of a thread
        private sealed class VectorWorkspace
        {
            public readonly int[] stackLevel = new int[512], stackI = new int[512], stackJ = new int[512];
            public readonly double[] stackT = new double[512];
            public readonly double[] box = new double[6], cellVectors = new double[12], affine = new double[12];
            public readonly Vector3<double>[] embedded = new Vector3<double>[8];
            public readonly int[] childLevel = new int[4], childI = new int[4], childJ = new int[4];
            public readonly double[] childT = new double[4];
            public ShellStatistics statistics = new ShellStatistics();
            // Polygons of a clipped micro triangle: 8 vertices of (x, y, a, b, vx, vy, vz)
            public readonly double[] polygonA = new double[8 * 7], polygonB = new double[8 * 7];
        }

        // The point of the displaced surface at (a, b) with the vector (vx, vy, vz), in object space
        private Vector3<double> Embed(double a, double b, double vx, double vy, double vz)
        {
            return (p0 + dp1 * a + dp2 * b) + (t0 + dt1 * a + dt2 * b) * vx + (binormal0 + dbinormal1 * a + dbinormal2 * b) * vy + (n0 + dn1 * a + dn2 * b) * vz;
        }

        // (a, b) of a grid point
        private void GridToBarycentric(double x, double y, double* a, double* b)
        {
            double dx = x - corners[0], dy = y - corners[1];
            *a = dx * aX + dy * aY;
            *b = dx * bX + dy * bY;
        }

        // The box of the displaced surface of the triangle in render space
        private Bounds3f ComputeBounds()
        {
            ShellVectorField field = mesh.field;
            double[] boxLow = new double[3], boxHigh = new double[3];
            for (int c = 0; c < 3; ++c)
            {
                boxLow[c] = double.MaxValue;
                boxHigh[c] = double.MinValue;
            }
            double[] nodeBox = new double[6];
            // The union of the vectors of the nodes (down to 16 x 16 cells) that touch the triangle
            int rootLevel = field.levels - 1;
            Stack<(int, int, int)> stack = new Stack<(int, int, int)>();
            stack.Push((rootLevel, 0, 0));
            while (stack.Count > 0)
            {
                (int level, int i, int j) = stack.Pop();
                int size = 1 << level;
                if (!RectangleTouchesTriangle(i * size, j * size, (i + 1) * size, (j + 1) * size))
                {
                    continue;
                }
                if (level > 4)
                {
                    for (int cj = 2 * j; cj <= 2 * j + 1; ++cj)
                    {
                        for (int ci = 2 * i; ci <= 2 * i + 1; ++ci)
                        {
                            if (ci < field.LevelWidth(level - 1) && cj < field.LevelHeight(level - 1))
                            {
                                stack.Push((level - 1, ci, cj));
                            }
                        }
                    }
                    continue;
                }
                field.NodeBox(level, i, j, nodeBox);
                for (int c = 0; c < 3; ++c)
                {
                    boxLow[c] = std.min(boxLow[c], nodeBox[c]);
                    boxHigh[c] = std.max(boxHigh[c], nodeBox[3 + c]);
                }
            }
            Bounds3f result = new Bounds3f();
            if (boxLow[0] > boxHigh[0])
            {
                // The triangle touches no cell: its base triangle
                boxLow = new double[] { 0, 0, 0 };
                boxHigh = new double[] { 0, 0, 0 };
            }
            bool first = true;
            for (int corner = 0; corner < 3; ++corner)
            {
                double a = corner == 1 ? 1 : 0, b = corner == 2 ? 1 : 0;
                for (int mask = 0; mask < 8; ++mask)
                {
                    Vector3<double> q = Embed(a, b, (mask & 1) != 0 ? boxHigh[0] : boxLow[0], (mask & 2) != 0 ? boxHigh[1] : boxLow[1],
                                        (mask & 4) != 0 ? boxHigh[2] : boxLow[2]);
                    Point3f point = mesh.renderFromObject.Apply(new Point3f((Float)q.x, (Float)q.y, (Float)q.z));
                    result = first ? new Bounds3f(point) : pbrt.Union(result, point);
                    first = false;
                }
            }
            float extent = std.max(std.max(std.abs(result.pMin.x), std.abs(result.pMax.x)),
                                    std.max(std.max(std.abs(result.pMin.y), std.abs(result.pMax.y)),
                                             std.max(std.abs(result.pMin.z), std.abs(result.pMax.z))));
            float amount = 1e-5f * std.max(1f, extent);
            Vector3f pad = new Vector3f(amount, amount, amount);
            return new Bounds3f(result.pMin - pad, result.pMax + pad);
        }

        // Does the rectangle [x0, x1] x [y0, y1] (grid units) touch the uv triangle of this base triangle?
        private bool RectangleTouchesTriangle(double x0, double y0, double x1, double y1)
        {
            double[] g = corners;
            double minX = std.min(g[0], std.min(g[2], g[4])), maxX = std.max(g[0], std.max(g[2], g[4]));
            double minY = std.min(g[1], std.min(g[3], g[5])), maxY = std.max(g[1], std.max(g[3], g[5]));
            if (maxX < x0 || minX > x1 || maxY < y0 || minY > y1)
            {
                return false;
            }
            // Separating axes of the edges of the triangle
            for (int e = 0; e < 3; ++e)
            {
                double ax = g[2 * e], ay = g[2 * e + 1], bx = g[2 * ((e + 1) % 3)], by = g[2 * ((e + 1) % 3) + 1];
                double cx = g[2 * ((e + 2) % 3)], cy = g[2 * ((e + 2) % 3) + 1];
                double nx = by - ay, ny = ax - bx;
                if (nx * (cx - ax) + ny * (cy - ay) < 0)
                {
                    nx = -nx;
                    ny = -ny;
                }
                // The triangle is on the positive side; the rectangle is outside when all of its corners are on the negative side
                double best = std.max(std.max(nx * (x0 - ax) + ny * (y0 - ay), nx * (x1 - ax) + ny * (y0 - ay)),
                                       std.max(nx * (x0 - ax) + ny * (y1 - ay), nx * (x1 - ax) + ny * (y1 - ay)));
                if (best < 0)
                {
                    return false;
                }
            }
            return true;
        }

        // The box of the displaced surface under a node, in object space: the multi-affine extremes over the corners of the box of the
        // vectors and of the rectangle of (a, b) of the node (clamped to the triangle)
        private void NodeSpace(VectorWorkspace ws, int level, int i, int j, Vector3<double>* low, Vector3<double>* high)
        {
            ShellVectorField field = mesh.field;
            field.NodeBox(level, i, j, ws.box);
            int size = 1 << level;
            double x0 = i * size, x1 = std.min((i + 1) * size, field.cellsX), y0 = j * size, y1 = std.min((j + 1) * size, field.cellsY);
            double a0 = double.MaxValue, a1 = double.MinValue, b0 = double.MaxValue, b1 = double.MinValue;
            for (int corner = 0; corner < 4; ++corner)
            {
                double b;
                double a;
                GridToBarycentric((corner & 1) != 0 ? x1 : x0, (corner & 2) != 0 ? y1 : y0, &a, &b);
                a0 = std.min(a0, a);
                a1 = std.max(a1, a);
                b0 = std.min(b0, b);
                b1 = std.max(b1, b);
            }
            a0 = std.max(0, a0);
            b0 = std.max(0, b0);
            a1 = std.min(1, a1);
            b1 = std.min(1, b1);
            if (constantFrame)
            {
                // The frame is one matrix: the point is P(a, b) + F V with P affine in (a, b), so every component is the sum of the
                // ranges of the terms
                double[] vb = ws.box;
                double rx = p0.x + std.min(dp1.x * a0, dp1.x * a1) + std.min(dp2.x * b0, dp2.x * b1);
                double sx = p0.x + std.max(dp1.x * a0, dp1.x * a1) + std.max(dp2.x * b0, dp2.x * b1);
                double ry = p0.y + std.min(dp1.y * a0, dp1.y * a1) + std.min(dp2.y * b0, dp2.y * b1);
                double sy = p0.y + std.max(dp1.y * a0, dp1.y * a1) + std.max(dp2.y * b0, dp2.y * b1);
                double rz = p0.z + std.min(dp1.z * a0, dp1.z * a1) + std.min(dp2.z * b0, dp2.z * b1);
                double sz = p0.z + std.max(dp1.z * a0, dp1.z * a1) + std.max(dp2.z * b0, dp2.z * b1);
                double fx0 = rx + std.min(t0.x * vb[0], t0.x * vb[3]) + std.min(binormal0.x * vb[1], binormal0.x * vb[4]) + std.min(n0.x * vb[2], n0.x * vb[5]);
                double fx1 = sx + std.max(t0.x * vb[0], t0.x * vb[3]) + std.max(binormal0.x * vb[1], binormal0.x * vb[4]) + std.max(n0.x * vb[2], n0.x * vb[5]);
                double fy0 = ry + std.min(t0.y * vb[0], t0.y * vb[3]) + std.min(binormal0.y * vb[1], binormal0.y * vb[4]) + std.min(n0.y * vb[2], n0.y * vb[5]);
                double fy1 = sy + std.max(t0.y * vb[0], t0.y * vb[3]) + std.max(binormal0.y * vb[1], binormal0.y * vb[4]) + std.max(n0.y * vb[2], n0.y * vb[5]);
                double fz0 = rz + std.min(t0.z * vb[0], t0.z * vb[3]) + std.min(binormal0.z * vb[1], binormal0.z * vb[4]) + std.min(n0.z * vb[2], n0.z * vb[5]);
                double fz1 = sz + std.max(t0.z * vb[0], t0.z * vb[3]) + std.max(binormal0.z * vb[1], binormal0.z * vb[4]) + std.max(n0.z * vb[2], n0.z * vb[5]);
                double fastPad = 1e-9 * (std.abs(fx0) + std.abs(fy0) + std.abs(fz0) + std.abs(fx1) + std.abs(fy1) + std.abs(fz1) + 1);
                *low = new Vector3<double>(fx0 - fastPad, fy0 - fastPad, fz0 - fastPad);
                *high = new Vector3<double>(fx1 + fastPad, fy1 + fastPad, fz1 + fastPad);
                return;
            }
            double lx = double.MaxValue, ly = double.MaxValue, lz = double.MaxValue;
            double hx = double.MinValue, hy = double.MinValue, hz = double.MinValue;
            for (int corner = 0; corner < 4; ++corner)
            {
                double a = (corner & 1) != 0 ? a1 : a0, b = (corner & 2) != 0 ? b1 : b0;
                Vector3<double> point = p0 + dp1 * a + dp2 * b;
                Vector3<double> frameT = t0 + dt1 * a + dt2 * b;
                Vector3<double> frameB = binormal0 + dbinormal1 * a + dbinormal2 * b;
                Vector3<double> frameN = n0 + dn1 * a + dn2 * b;
                // For a fixed (a, b) the point is affine in the vector, so every component is extreme at the ends of the box of the
                // vectors: P + sum over the three frame axes of the smaller and the larger of axis * low and axis * high
                double[] box = ws.box;
                double tx0 = frameT.x * box[0], tx1 = frameT.x * box[3], ty0 = frameT.y * box[0], ty1 = frameT.y * box[3];
                double tz0 = frameT.z * box[0], tz1 = frameT.z * box[3];
                double bx0 = frameB.x * box[1], bx1 = frameB.x * box[4], by0 = frameB.y * box[1], by1 = frameB.y * box[4];
                double bz0 = frameB.z * box[1], bz1 = frameB.z * box[4];
                double nx0 = frameN.x * box[2], nx1 = frameN.x * box[5], ny0 = frameN.y * box[2], ny1 = frameN.y * box[5];
                double nz0 = frameN.z * box[2], nz1 = frameN.z * box[5];
                lx = std.min(lx, point.x + std.min(tx0, tx1) + std.min(bx0, bx1) + std.min(nx0, nx1));
                hx = std.max(hx, point.x + std.max(tx0, tx1) + std.max(bx0, bx1) + std.max(nx0, nx1));
                ly = std.min(ly, point.y + std.min(ty0, ty1) + std.min(by0, by1) + std.min(ny0, ny1));
                hy = std.max(hy, point.y + std.max(ty0, ty1) + std.max(by0, by1) + std.max(ny0, ny1));
                lz = std.min(lz, point.z + std.min(tz0, tz1) + std.min(bz0, bz1) + std.min(nz0, nz1));
                hz = std.max(hz, point.z + std.max(tz0, tz1) + std.max(bz0, bz1) + std.max(nz0, nz1));
            }
            double pad = 1e-9 * (std.abs(lx) + std.abs(ly) + std.abs(lz) + std.abs(hx) + std.abs(hy) + std.abs(hz) + 1);
            *low = new Vector3<double>(lx - pad, ly - pad, lz - pad);
            *high = new Vector3<double>(hx + pad, hy + pad, hz + pad);
        }

        // The ray enters the box at tEnter and leaves at tExit (inside [0, tMax]); false when it misses
        private static bool Slab(Vector3<double> o, Vector3<double> w, Vector3<double> low, Vector3<double> high, double tMax, double* tEnter, double* tExit)
        {
            double t0 = 0, t1 = tMax;
            *tExit = 0;
            for (int axis = 0; axis < 3; ++axis)
            {
                double origin = axis == 0 ? o.x : axis == 1 ? o.y : o.z;
                double direction = axis == 0 ? w.x : axis == 1 ? w.y : w.z;
                double lo = axis == 0 ? low.x : axis == 1 ? low.y : low.z;
                double hi = axis == 0 ? high.x : axis == 1 ? high.y : high.z;
                if (direction == 0)
                {
                    if (origin < lo || origin > hi)
                    {
                        *tEnter = 0;
                        return false;
                    }
                    continue;
                }
                double inverse = 1 / direction;
                double near = (lo - origin) * inverse, far = (hi - origin) * inverse;
                if (near > far)
                {
                    double swap = near;
                    near = far;
                    far = swap;
                }
                t0 = std.max(t0, near);
                t1 = std.min(t1, far);
                if (t0 > t1)
                {
                    *tEnter = 0;
                    return false;
                }
            }
            *tEnter = t0;
            *tExit = t1;
            return true;
        }

        // The slab of the affine fit of a node: over the node the displaced point is S(dx, dy) = P + F V with the base point P and the
        // frame F affine in the grid offsets (dx, dy) from the centre of the node, and the vector V within its affine fit -/+ error.
        // The terms of first order span a parallelogram about the centre Sc with the sides Sx, Sy; across its normal n the point
        // is off the plane of the parallelogram by what is left:
        //   n . (S - Sc) = sum over the frame axes k of  n . Fm_k e_k + n . (Fx_k dx + Fy_k dy) (Vx_k dx + Vy_k dy + e_k),
        // which is at most `thickness` in size. The part of the ray [tEnter, tExit] inside that slab; false when there is none.
        private bool AffineSlab(VectorWorkspace ws, int level, int i, int j, Vector3<double> o, Vector3<double> w, double* tEnter, double* tExit)
        {
            double[] f = ws.affine;
            ShellVectorField field = mesh.field;
            int size = 1 << level;
            double x0 = i * size, y0 = j * size;
            double halfX = 0.5 * (std.min((i + 1) * size, field.cellsX) - x0), halfY = 0.5 * (std.min((j + 1) * size, field.cellsY) - y0);
            double b;
            double a;
            GridToBarycentric(x0 + halfX, y0 + halfY, &a, &b);
            // (the vector at the centre of the node)
            double v0 = f[0] + f[3] * halfX + f[6] * halfY, v1 = f[1] + f[4] * halfX + f[7] * halfY, v2 = f[2] + f[5] * halfX + f[8] * halfY;
            Vector3<double> frameT = t0, frameB = binormal0, frameN = n0;
            Vector3<double> centre, sideX, sideY;
            if (constantFrame)
            {
                centre = p0 + dp1 * a + dp2 * b + frameT * v0 + frameB * v1 + frameN * v2;
                sideX = dp1 * aX + dp2 * bX + frameT * f[3] + frameB * f[4] + frameN * f[5];
                sideY = dp1 * aY + dp2 * bY + frameT * f[6] + frameB * f[7] + frameN * f[8];
            }
            else
            {
                frameT = t0 + dt1 * a + dt2 * b;
                frameB = binormal0 + dbinormal1 * a + dbinormal2 * b;
                frameN = n0 + dn1 * a + dn2 * b;
                centre = p0 + dp1 * a + dp2 * b + frameT * v0 + frameB * v1 + frameN * v2;
                sideX = dp1 * aX + dp2 * bX + frameT * f[3] + frameB * f[4] + frameN * f[5] + (dt1 * aX + dt2 * bX) * v0 + (dbinormal1 * aX + dbinormal2 * bX) * v1 +
                        (dn1 * aX + dn2 * bX) * v2;
                sideY = dp1 * aY + dp2 * bY + frameT * f[6] + frameB * f[7] + frameN * f[8] + (dt1 * aY + dt2 * bY) * v0 + (dbinormal1 * aY + dbinormal2 * bY) * v1 +
                        (dn1 * aY + dn2 * bY) * v2;
            }
            Vector3<double> normal = Cross(sideX, sideY);
            double length = Length(normal);
            if (!(length > 1e-300))
            {
                return true;
            }
            normal = normal / length;
            double thickness = std.abs(Dot(normal, frameT)) * f[9] + std.abs(Dot(normal, frameB)) * f[10] + std.abs(Dot(normal, frameN)) * f[11];
            if (!constantFrame)
            {
                thickness += (std.abs(Dot(normal, dt1 * aX + dt2 * bX)) * halfX + std.abs(Dot(normal, dt1 * aY + dt2 * bY)) * halfY) *
                             (std.abs(f[3]) * halfX + std.abs(f[6]) * halfY + f[9]) +
                             (std.abs(Dot(normal, dbinormal1 * aX + dbinormal2 * bX)) * halfX + std.abs(Dot(normal, dbinormal1 * aY + dbinormal2 * bY)) * halfY) *
                             (std.abs(f[4]) * halfX + std.abs(f[7]) * halfY + f[10]) +
                             (std.abs(Dot(normal, dn1 * aX + dn2 * bX)) * halfX + std.abs(Dot(normal, dn1 * aY + dn2 * bY)) * halfY) *
                             (std.abs(f[5]) * halfX + std.abs(f[8]) * halfY + f[11]);
            }
            double offset = Dot(normal, o - centre), rate = Dot(normal, w);
            thickness = thickness * (1 + 1e-9) + 1e-12 * (std.abs(offset) + Length(centre) + 1);
            if (rate == 0)
            {
                return std.abs(offset) <= thickness;
            }
            double near = (-thickness - offset) / rate, far = (thickness - offset) / rate;
            if (near > far)
            {
                double swap = near;
                near = far;
                far = swap;
            }
            *tEnter = std.max(*tEnter, near);
            *tExit = std.min(*tExit, far);
            return *tEnter <= *tExit;
        }

        // Intersects the two micro triangles of cell (i, j), clipped to the base triangle, with the ray; updates the hit when one is
        // closer than hit.t
        private bool IntersectCell(VectorWorkspace ws, Vector3<double> o, Vector3<double> w, int i, int j, ref VectorHit hit)
        {
            ShellVectorField field = mesh.field;
            double[] vv = ws.cellVectors;
            for (int corner = 0; corner < 4; ++corner)
            {
                field.Sample(i + (corner & 1), j + ((corner >> 1) & 1), out vv[3 * corner], out vv[3 * corner + 1], out vv[3 * corner + 2]);
            }
            bool found = false;
            // Corners: 0 (i, j), 1 (i+1, j), 2 (i, j+1), 3 (i+1, j+1); triangle 0: (0, 1, 3), triangle 1: (0, 3, 2) as for the heights
            for (int m = 0; m < 2; ++m)
            {
                double[] polygon = ws.polygonA;
                bool inside = true;
                for (int k = 0; k < 3; ++k)
                {
                    int corner = m == 0 ? (k == 0 ? 0 : k == 1 ? 1 : 3) : (k == 0 ? 0 : k == 1 ? 3 : 2);
                    double x = i + (corner & 1), y = j + ((corner >> 1) & 1);
                    double b;
                    double a;
                    GridToBarycentric(x, y, &a, &b);
                    polygon[7 * k] = x;
                    polygon[7 * k + 1] = y;
                    polygon[7 * k + 2] = a;
                    polygon[7 * k + 3] = b;
                    polygon[7 * k + 4] = vv[3 * corner];
                    polygon[7 * k + 5] = vv[3 * corner + 1];
                    polygon[7 * k + 6] = vv[3 * corner + 2];
                    inside &= a >= 0 && b >= 0 && a + b <= 1;
                }
                double[] clipped = polygon;
                int count = 3;
                if (!inside)
                {
                    count = ClipToTriangle(ws, 3, out clipped);
                    if (count < 3)
                    {
                        continue;
                    }
                }
                Vector3<double>[] embedded = ws.embedded;
                for (int k = 0; k < count; ++k)
                {
                    embedded[k] = Embed(clipped[7 * k + 2], clipped[7 * k + 3], clipped[7 * k + 4], clipped[7 * k + 5], clipped[7 * k + 6]);
                }
                for (int k = 1; k + 1 < count; ++k)
                {
                    if (IntersectTriangle(o, w, embedded[0], embedded[k], embedded[k + 1], ref hit.t, out double s, out double t))
                    {
                        found = true;
                        hit.x0 = embedded[0];
                        hit.x1 = embedded[k];
                        hit.x2 = embedded[k + 1];
                        hit.gx0 = clipped[0];
                        hit.gy0 = clipped[1];
                        hit.gx1 = clipped[7 * k];
                        hit.gy1 = clipped[7 * k + 1];
                        hit.gx2 = clipped[7 * (k + 1)];
                        hit.gy2 = clipped[7 * (k + 1) + 1];
                        hit.hitX = (1 - s - t) * hit.gx0 + s * hit.gx1 + t * hit.gx2;
                        hit.hitY = (1 - s - t) * hit.gy0 + s * hit.gy1 + t * hit.gy2;
                        hit.cellX = i;
                        hit.cellY = j;
                    }
                }
            }
            return found;
        }

        // Sutherland-Hodgman against a >= 0, b >= 0 and 1 - a - b >= 0 of a polygon of (x, y, a, b, vx, vy, vz); the result is in
        // ws.polygonA or ws.polygonB
        private static int ClipToTriangle(VectorWorkspace ws, int count, out double[] result)
        {
            double[] source = ws.polygonA, target = ws.polygonB;
            for (int plane = 0; plane < 3; ++plane)
            {
                // Quick accept: all inside
                int outputCount = 0;
                for (int k = 0; k < count; ++k)
                {
                    int next = (k + 1) % count;
                    double dk = PlaneDistance(source, k, plane), dn = PlaneDistance(source, next, plane);
                    if (dk >= 0)
                    {
                        Array.Copy(source, 7 * k, target, 7 * outputCount, 7);
                        ++outputCount;
                    }
                    if ((dk >= 0) != (dn >= 0))
                    {
                        double f = dk / (dk - dn);
                        for (int c = 0; c < 7; ++c)
                        {
                            target[7 * outputCount + c] = source[7 * k + c] + f * (source[7 * next + c] - source[7 * k + c]);
                        }
                        ++outputCount;
                    }
                }
                count = outputCount;
                double[] swap = source;
                source = target;
                target = swap;
                if (count < 3)
                {
                    result = source;
                    return 0;
                }
            }
            result = source;
            return count;
        }

        private static double PlaneDistance(double[] polygon, int vertex, int plane)
        {
            double a = polygon[7 * vertex + 2], b = polygon[7 * vertex + 3];
            return plane == 0 ? a : plane == 1 ? b : 1 - a - b;
        }

        // Moller-Trumbore in double precision with a tolerance at the edges; updates tBest when the hit is closer
        private static bool IntersectTriangle(Vector3<double> o, Vector3<double> w, Vector3<double> p0, Vector3<double> p1, Vector3<double> p2, ref double tBest,
                                              out double s, out double t)
        {
            s = 0;
            t = 0;
            Vector3<double> e1 = p1 - p0, e2 = p2 - p0;
            Vector3<double> pvec = Cross(w, e2);
            double determinant = Dot(e1, pvec);
            if (std.abs(determinant) < 1e-300)
            {
                return false;
            }
            double inverse = 1 / determinant;
            Vector3<double> tvec = o - p0;
            s = Dot(tvec, pvec) * inverse;
            const double edgeTolerance = 1e-9;
            if (s < -edgeTolerance || s > 1 + edgeTolerance)
            {
                return false;
            }
            Vector3<double> qvec = Cross(tvec, e1);
            t = Dot(w, qvec) * inverse;
            if (t < -edgeTolerance || s + t > 1 + edgeTolerance)
            {
                return false;
            }
            double distance = Dot(e2, qvec) * inverse;
            if (distance <= 0 || distance >= tBest)
            {
                return false;
            }
            tBest = distance;
            return true;
        }

        private bool Trace(Ray ray, double tMaxRay, bool anyHit, out VectorHit best)
        {
            best = default;
            Point3f oo = mesh.objectFromRender.Apply(ray.o);
            Vector3f ww = mesh.objectFromRender.Apply(ray.d);
            Vector3<double> o = new Vector3<double>(oo.x, oo.y, oo.z), w = new Vector3<double>(ww.x, ww.y, ww.z);
            VectorWorkspace ws = Workspace();
            ShellVectorField field = mesh.field;
            best.t = tMaxRay;
            bool found = false;
            ws.statistics.traces++;
            int top = 0;
            ws.stackLevel[0] = field.levels - 1;
            ws.stackI[0] = 0;
            ws.stackJ[0] = 0;
            ws.stackT[0] = 0;
            top = 1;
            int[] childLevel = ws.childLevel, childI = ws.childI, childJ = ws.childJ;
            double[] childT = ws.childT;
            while (top > 0)
            {
                --top;
                int level = ws.stackLevel[top], i = ws.stackI[top], j = ws.stackJ[top];
                if (ws.stackT[top] >= best.t)
                {
                    continue;
                }
                ws.statistics.nodes++;
                if (level == 0)
                {
                    ws.statistics.leaves++;
                    if (IntersectCell(ws, o, w, i, j, ref best))
                    {
                        found = true;
                        if (anyHit)
                        {
                            return true;
                        }
                    }
                    continue;
                }
                int childCount = 0;
                for (int cj = 2 * j; cj <= 2 * j + 1; ++cj)
                {
                    for (int ci = 2 * i; ci <= 2 * i + 1; ++ci)
                    {
                        if (ci >= field.LevelWidth(level - 1) || cj >= field.LevelHeight(level - 1))
                        {
                            continue;
                        }
                        int size = 1 << (level - 1);
                        if (!RectangleTouchesTriangle(ci * size, cj * size, (ci + 1) * size, (cj + 1) * size))
                        {
                            continue;
                        }
                        Vector3<double> high;
                        Vector3<double> low;
                        NodeSpace(ws, level - 1, ci, cj, &low, &high);
                        double tExit;
                        double tEnter;
                        if (!Slab(o, w, low, high, best.t, &tEnter, &tExit))
                        {
                            continue;
                        }
                        if (mesh.affineBounds && field.NodeAffine(level - 1, ci, cj, ws.affine) && !AffineSlab(ws, level - 1, ci, cj, o, w, &tEnter, &tExit))
                        {
                            ++ws.statistics.planeRejections;
                            continue;
                        }
                        // Insertion sort by decreasing entry so that the nearest is popped first
                        int position = childCount++;
                        while (position > 0 && childT[position - 1] < tEnter)
                        {
                            childLevel[position] = childLevel[position - 1];
                            childI[position] = childI[position - 1];
                            childJ[position] = childJ[position - 1];
                            childT[position] = childT[position - 1];
                            --position;
                        }
                        childLevel[position] = level - 1;
                        childI[position] = ci;
                        childJ[position] = cj;
                        childT[position] = tEnter;
                    }
                }
                for (int k = 0; k < childCount; ++k)
                {
                    ws.stackLevel[top] = childLevel[k];
                    ws.stackI[top] = childI[k];
                    ws.stackJ[top] = childJ[k];
                    ws.stackT[top] = childT[k];
                    ++top;
                }
            }
            return found;
        }

        // The vertex normal of the displaced surface at a grid point (central differences, oriented to the side of the base normal)
        private Vector3<double> GridNormal(int x, int y)
        {
            ShellVectorField field = mesh.field;
            Vector3<double>[] neighbor = new Vector3<double>[4];
            int[] dx = new int[] { 1, -1, 0, 0 }, dy = new int[] { 0, 0, 1, -1 };
            for (int k = 0; k < 4; ++k)
            {
                // Only samples of the footprint of this triangle: an atlas has the data of other faces right next to it
                int gx = std.max(footprintX0, std.min(footprintX1, x + dx[k])), gy = std.max(footprintY0, std.min(footprintY1, y + dy[k]));
                field.Sample(gx, gy, out double vx, out double vy, out double vz);
                double b;
                double a;
                GridToBarycentric(gx, gy, &a, &b);
                neighbor[k] = Embed(a, b, vx, vy, vz);
            }
            Vector3<double> cross = Cross(neighbor[0] - neighbor[1], neighbor[2] - neighbor[3]) * mesh.normalSign[triIndex];
            return LengthSquared(cross) > 0 ? SafeNormalize(cross) : new Vector3<double>(0, 0, 0);
        }

        private SurfaceInteraction InteractionFromHit(Ray ray, VectorHit hit)
        {
            ShellVectorField field = mesh.field;
            Vector3<double> e1 = hit.x1 - hit.x0, e2 = hit.x2 - hit.x0;
            double dx1 = hit.gx1 - hit.gx0, dy1 = hit.gy1 - hit.gy0, dx2 = hit.gx2 - hit.gx0, dy2 = hit.gy2 - hit.gy0;
            double determinant = dx1 * dy2 - dx2 * dy1;
            Vector3<double> dXdx = (e1 * dy2 - e2 * dy1) * (1 / determinant), dXdy = (e2 * dx1 - e1 * dx2) * (1 / determinant);
            Vector3<double> geometric = Cross(e1, e2) * ((determinant >= 0 ? 1 : -1) * mesh.normalSign[triIndex]);
            geometric = SafeNormalize(geometric);

            // The hit point, from the ray (the triangle plane contains it)
            Vector3<double> objectPoint = new Vector3<double>(ray.o.x, ray.o.y, ray.o.z);
            {
                Point3f oo = mesh.objectFromRender.Apply(ray.o);
                Vector3f ww = mesh.objectFromRender.Apply(ray.d);
                objectPoint = new Vector3<double>(oo.x + hit.t * ww.x, oo.y + hit.t * ww.y, oo.z + hit.t * ww.z);
            }

            Vector3<double> shading = geometric;
            if (mesh.smoothNormals)
            {
                // Bilinear blend of the normals at the four corners of the cell
                double fx = hit.hitX - hit.cellX, fy = hit.hitY - hit.cellY;
                fx = std.max(0, std.min(1, fx));
                fy = std.max(0, std.min(1, fy));
                Vector3<double> blended = GridNormal(hit.cellX, hit.cellY) * ((1 - fx) * (1 - fy)) + GridNormal(hit.cellX + 1, hit.cellY) * (fx * (1 - fy)) +
                                    GridNormal(hit.cellX, hit.cellY + 1) * ((1 - fx) * fy) + GridNormal(hit.cellX + 1, hit.cellY + 1) * (fx * fy);
                if (LengthSquared(blended) > 1e-12)
                {
                    shading = SafeNormalize(blended);
                    if (Dot(shading, geometric) < 0)
                    {
                        shading = -shading;
                    }
                }
            }

            Vector3<double> dpdu = dXdx * field.cellsX, dpdv = dXdy * field.cellsY;
            Point2f uv = new Point2f((Float)(mesh.tileU[triIndex] + hit.hitX / field.cellsX), (Float)(mesh.tileV[triIndex] + hit.hitY / field.cellsY));

            Transform renderFromObject = mesh.renderFromObject;
            Point3f p = renderFromObject.Apply(new Point3f((Float)objectPoint.x, (Float)objectPoint.y, (Float)objectPoint.z));
            Vector3f pu = renderFromObject.Apply(new Vector3f((Float)dpdu.x, (Float)dpdu.y, (Float)dpdu.z));
            Vector3f pv = renderFromObject.Apply(new Vector3f((Float)dpdv.x, (Float)dpdv.y, (Float)dpdv.z));
            Normal3f ng = pbrt.Normalize(renderFromObject.Apply(new Normal3f((Float)geometric.x, (Float)geometric.y, (Float)geometric.z)));
            Normal3f ns = pbrt.Normalize(renderFromObject.Apply(new Normal3f((Float)shading.x, (Float)shading.y, (Float)shading.z)));
            if (mesh.reverseOrientation)
            {
                ng = -ng;
                ns = -ns;
            }
            Vector3f pError = pbrt.gamma(8) * pbrt.Abs(new Vector3f(p.x, p.y, p.z));
            SurfaceInteraction si = new SurfaceInteraction(new Point3fi(p, pError), uv, -ray.d, pu, pv, new Normal3f(0, 0, 0),
                                                           new Normal3f(0, 0, 0), ray.time, false);
            si.n = ng;
            si.SetShadingGeometry(ns, pu, pv, new Normal3f(0, 0, 0), new Normal3f(0, 0, 0), true);
            return si;
        }

        private readonly VectorDisplacedMesh mesh;
        private readonly int triIndex;
        private readonly Bounds3f bounds;
        // The base point, the frame and the map from the grid to (a, b) of this triangle
        private readonly Vector3<double> p0, dp1, dp2, t0, dt1, dt2, binormal0, dbinormal1, dbinormal2, n0, dn1, dn2;
        private readonly double[] corners = new double[6];
        // True when the frame does not vary over the triangle (a flat triangle with equal normals, or an object space map)
        private readonly bool constantFrame;
        // The grid points the triangle touches (the smoothing of the normals stays inside)
        private readonly int footprintX0, footprintX1, footprintY0, footprintY1;
        private readonly double aX, aY, bX, bY;
    }

    // Vector displacement of a tessellated mesh: the refined vertices move by the vector of the map in their frames
    public static class VectorTessellation
    {
        // Displaces the vertices of a refined mesh; n is replaced by the recomputed normals by the caller
        public static void Apply(TriQuadMesh mesh, VectorMapImage image, bool tangentSpace)
        {
            int vertexCount = (int)mesh.p.size();
            Point3f[] p = mesh.p.data();
            Normal3f[] n = mesh.n.data();
            Point2f[] uv = mesh.uv.data();
            Normal3f[] unit = new Normal3f[vertexCount];
            for (int i = 0; i < vertexCount; ++i)
            {
                unit[i] = pbrt.Normalize(n[i]);
            }
            Vector3<double>[] tangents = null;
            double[] handedness = null;
            if (tangentSpace)
            {
                int[] indices = mesh.triIndices.ToArray();
                VectorFrames.Compute(p, unit, uv, indices, vertexCount, out tangents, out handedness);
            }
            Point3f[] displaced = new Point3f[vertexCount];
            pbrt.ParallelFor(0, vertexCount, (int i) =>
            {
                // Tiles repeat: the fractional part of the uv would lose the map at u = 1, so only the integer tile is removed
                double u = uv[i].x - std.floor(uv[i].x), v = uv[i].y - std.floor(uv[i].y);
                if (uv[i].x == std.floor(uv[i].x) && uv[i].x > 0)
                {
                    u = 1;
                }
                if (uv[i].y == std.floor(uv[i].y) && uv[i].y > 0)
                {
                    v = 1;
                }
                image.Bilinear(u, v, out double vx, out double vy, out double vz);
                Vector3<double> delta;
                if (tangentSpace)
                {
                    Vector3<double> normal = new Vector3<double>(unit[i].x, unit[i].y, unit[i].z);
                    Vector3<double> bitangent = Cross(normal, tangents[i]) * handedness[i];
                    delta = tangents[i] * vx + bitangent * vy + normal * vz;
                }
                else
                {
                    delta = new Vector3<double>(vx, vy, vz);
                }
                displaced[i] = new Point3f((Float)(p[i].x + delta.x), (Float)(p[i].y + delta.y), (Float)(p[i].z + delta.z));
            });
            for (int i = 0; i < vertexCount; ++i)
            {
                p[i] = displaced[i];
            }
        }
    }

}  // namespace pbrt
