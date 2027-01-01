// (not in pbrt-v4) sdfsampling.cs
//
// Sampling the surface of a signed distance field uniformly by area, which is what an area light needs. The field is cut into a
// triangle mesh by marching tetrahedra over the cells that the surface can reach (cells are culled with the Lipschitz bound, so the
// cost follows the surface and not the volume), with the vertices on the edges moved onto the exact surface by root finding. The
// area of every triangle is measured again on a finer mesh whose points are projected onto the surface (Newton steps along the
// gradient), so the area converges as the subdivision grows and the density 1 / area is that of the true surface. A sample picks
// a triangle by its area, a point in the triangle uniformly, and projects the point onto the surface.

using System;
using System.Collections.Generic;

namespace pbrt
{

    // SdfSurfaceSampler Definition
    public sealed class SdfSurfaceSampler
    {
        // renderFromObject is the 3x4 matrix (row major, 12 values) that takes object space to the space the area is measured in
        public SdfSurfaceSampler(SdfNode field, Float lipschitz, Vector3f lower, Vector3f upper, Float[] renderFromObject,
                                 int resolution, int subdivisions, Float gradientStep, bool analyticGradient = false)
        {
            this.field = field;
            this.lipschitz = lipschitz;
            this.lower = lower;
            this.upper = upper;
            this.renderFromObject = renderFromObject;
            this.gradientStep = gradientStep;
            this.analyticGradient = analyticGradient;
            this.subdivisions = std.max(1, subdivisions);
            Tessellate(std.max(4, resolution));
            MeasureAreas();
            BuildLightTree();
        }

        public Float Area()
        {
            return totalArea;
        }

        public int TriangleCount()
        {
            return triangleAreas.Length;
        }

        // The triangles, nine object space coordinates each
        public Float[] TriangleVertices()
        {
            return triangles;
        }

        private Vector3f ToRender(Vector3f p)
        {
            Float[] m = renderFromObject;
            return new Vector3f(m[0] * p.x + m[1] * p.y + m[2] * p.z + m[3], m[4] * p.x + m[5] * p.y + m[6] * p.z + m[7],
                                 m[8] * p.x + m[9] * p.y + m[10] * p.z + m[11]);
        }

        // Moves p onto the surface by Newton steps along the gradient
        public Vector3f Project(Vector3f p)
        {
            Float tolerance = 1e-5f * domainScale;
            for (int i = 0; i < 6; ++i)
            {
                Float f = field.Evaluate(p);
                if (std.abs(f) < tolerance)
                {
                    break;
                }
                Vector3f g = field.Gradient(p, gradientStep, analyticGradient);
                Float lengthSquared = LengthSquared(g);
                if (lengthSquared == 0)
                {
                    break;
                }
                p = p - g * (f / lengthSquared);
            }
            return p;
        }

        // The point where the field vanishes between a (value fa) and b (value fb) of opposite signs (Illinois regula falsi)
        private Vector3f Crossing(Vector3f a, Float fa, Vector3f b, Float fb)
        {
            Float tolerance = 1e-6f * domainScale;
            Float ta = 0, tb = 1;
            Float fl = fa, fr = fb;
            int side = 0;
            Float t = 0.5f;
            for (int i = 0; i < 60; ++i)
            {
                t = (fl * tb - fr * ta) / (fl - fr);
                Vector3f p = a + (b - a) * t;
                Float f = field.Evaluate(p);
                if (std.abs(f) < tolerance)
                {
                    return p;
                }
                if (f * fr > 0)
                {
                    tb = t;
                    fr = f;
                    if (side == -1)
                    {
                        fl *= 0.5f;
                    }
                    side = -1;
                }
                else
                {
                    ta = t;
                    fl = f;
                    if (side == 1)
                    {
                        fr *= 0.5f;
                    }
                    side = 1;
                }
            }
            return a + (b - a) * t;
        }

        private struct Cell
        {
            public int x, y, z;
        }

        private static readonly int[][] Tetrahedra =
        {
            new int[] { 0, 1, 3, 7 }, new int[] { 0, 1, 5, 7 }, new int[] { 0, 2, 3, 7 },
            new int[] { 0, 2, 6, 7 }, new int[] { 0, 4, 5, 7 }, new int[] { 0, 4, 6, 7 }
        };

        private void Tessellate(int resolution)
        {
            Float longest = std.max(upper.x - lower.x, std.max(upper.y - lower.y, upper.z - lower.z));
            domainScale = longest;
            Float h = longest / resolution;
            int nx = std.max(1, (int)std.rint((upper.x - lower.x) / h));
            int ny = std.max(1, (int)std.rint((upper.y - lower.y) / h));
            int nz = std.max(1, (int)std.rint((upper.z - lower.z) / h));
            Float hx = (upper.x - lower.x) / nx, hy = (upper.y - lower.y) / ny, hz = (upper.z - lower.z) / nz;

            // Collect the cells the surface can reach by an octree descent over index ranges, culled by the Lipschitz bound
            List<Cell> cells = new List<Cell>();
            Stack<int[]> work = new Stack<int[]>();
            work.Push(new int[] { 0, nx, 0, ny, 0, nz });
            while (work.Count > 0)
            {
                int[] r = work.Pop();
                Float wx = (r[1] - r[0]) * hx, wy = (r[3] - r[2]) * hy, wz = (r[5] - r[4]) * hz;
                Vector3f center = new Vector3f(lower.x + r[0] * hx + 0.5f * wx, lower.y + r[2] * hy + 0.5f * wy,
                                                 lower.z + r[4] * hz + 0.5f * wz);
                Float radius = 0.5f * std.sqrt(wx * wx + wy * wy + wz * wz);
                if (std.abs(field.Evaluate(center)) > lipschitz * radius * 1.0000001f)
                {
                    continue;
                }
                if (r[1] - r[0] == 1 && r[3] - r[2] == 1 && r[5] - r[4] == 1)
                {
                    cells.Add(new Cell { x = r[0], y = r[2], z = r[4] });
                    continue;
                }
                int mx = (r[0] + r[1] + 1) / 2, my = (r[2] + r[3] + 1) / 2, mz = (r[4] + r[5] + 1) / 2;
                int[] xs = r[1] - r[0] > 1 ? new int[] { r[0], mx, r[1] } : new int[] { r[0], r[1] };
                int[] ys = r[3] - r[2] > 1 ? new int[] { r[2], my, r[3] } : new int[] { r[2], r[3] };
                int[] zs = r[5] - r[4] > 1 ? new int[] { r[4], mz, r[5] } : new int[] { r[4], r[5] };
                for (int i = 0; i + 1 < xs.Length; ++i)
                {
                    for (int j = 0; j + 1 < ys.Length; ++j)
                    {
                        for (int k = 0; k + 1 < zs.Length; ++k)
                        {
                            work.Push(new int[] { xs[i], xs[i + 1], ys[j], ys[j + 1], zs[k], zs[k + 1] });
                        }
                    }
                }
            }

            // Marching tetrahedra in every cell, in parallel; cells with strongly varying normals (a crease, a corner, a small radius
            // of curvature) are cut into eight and processed again, down to AdaptiveDepth levels
            // (the triangles of a chunk are kept in the place of the chunk, so that their order, and with it every sample drawn from
            // them, is the same whichever thread ends first)
            int chunk = 64;
            int chunks = (cells.Count + chunk - 1) / chunk;
            Float[][] pieces = new Float[chunks][];
            Vector3f cellSize = new Vector3f((upper.x - lower.x) / nx, (upper.y - lower.y) / ny, (upper.z - lower.z) / nz);
            pbrt.ParallelFor(0, chunks, (int c) =>
            {
                List<Float> output = new List<Float>();
                for (int i = c * chunk; i < std.min(cells.Count, (c + 1) * chunk); ++i)
                {
                    Cell cell = cells[i];
                    ProcessCell(new Vector3f(lower.x + cell.x * cellSize.x, lower.y + cell.y * cellSize.y, lower.z + cell.z * cellSize.z),
                                cellSize, 0, output);
                }
                pieces[c] = output.ToArray();
            });
            int total = 0;
            foreach (Float[] piece in pieces)
            {
                total += piece.Length;
            }
            triangles = new Float[total];
            int offset = 0;
            foreach (Float[] piece in pieces)
            {
                Array.Copy(piece, 0, triangles, offset, piece.Length);
                offset += piece.Length;
            }
            if (total == 0)
            {
                pbrt.ErrorExit("sdf: the surface was not found inside the bounds, so it cannot be sampled (an area light needs a surface).");
            }
        }

        private const int AdaptiveDepth = 3;
        private const Float FlatnessCosine = 0.995f;

        private void ProcessCell(Vector3f origin, Vector3f size, int depth, List<Float> output)
        {
            Vector3f[] corner = new Vector3f[8];
            Float[] value = new Float[8];
            bool anyInside = false, anyOutside = false;
            for (int k = 0; k < 8; ++k)
            {
                corner[k] = new Vector3f(origin.x + (k & 1) * size.x, origin.y + ((k >> 1) & 1) * size.y, origin.z + ((k >> 2) & 1) * size.z);
                value[k] = field.Evaluate(corner[k]);
                if (value[k] < 0)
                {
                    anyInside = true;
                }
                else
                {
                    anyOutside = true;
                }
            }
            Vector3f center = origin + size * 0.5f;
            Float centerValue = field.Evaluate(center);
            if (std.abs(centerValue) > lipschitz * 0.5f * Length(size) * 1.0000001f)
            {
                return;
            }
            if (centerValue < 0)
            {
                anyInside = true;
            }
            else
            {
                anyOutside = true;
            }
            if (!anyInside || !anyOutside)
            {
                return;
            }
            if (depth < AdaptiveDepth && !IsFlat(corner))
            {
                Vector3f half = size * 0.5f;
                for (int k = 0; k < 8; ++k)
                {
                    ProcessCell(new Vector3f(origin.x + (k & 1) * half.x, origin.y + ((k >> 1) & 1) * half.y, origin.z + ((k >> 2) & 1) * half.z),
                                half, depth + 1, output);
                }
                return;
            }
            for (int t = 0; t < 6; ++t)
            {
                EmitTetrahedron(Tetrahedra[t], corner, value, output);
            }
        }

        // Whether the normals of the field at the corners of a cell stay within a few degrees of their mean
        private bool IsFlat(Vector3f[] corner)
        {
            Vector3f[] normal = new Vector3f[8];
            Vector3f sum = new Vector3f(0, 0, 0);
            for (int k = 0; k < 8; ++k)
            {
                normal[k] = SafeNormalize(field.Gradient(corner[k], gradientStep, analyticGradient));
                sum = sum + normal[k];
            }
            Vector3f mean = SafeNormalize(sum);
            for (int k = 0; k < 8; ++k)
            {
                if (Dot(normal[k], mean) < FlatnessCosine)
                {
                    return false;
                }
            }
            return true;
        }

        private void EmitTetrahedron(int[] vertex, Vector3f[] corner, Float[] value, List<Float> output)
        {
            int insideCount = 0;
            for (int i = 0; i < 4; ++i)
            {
                if (value[vertex[i]] < 0)
                {
                    ++insideCount;
                }
            }
            if (insideCount == 0 || insideCount == 4)
            {
                return;
            }
            if (insideCount == 1 || insideCount == 3)
            {
                // The lone vertex (the inside one for 1, the outside one for 3) is cut off by one triangle
                bool loneInside = insideCount == 1;
                int lone = -1;
                for (int i = 0; i < 4; ++i)
                {
                    if ((value[vertex[i]] < 0) == loneInside)
                    {
                        lone = i;
                    }
                }
                Vector3f[] points = new Vector3f[3];
                int n = 0;
                for (int i = 0; i < 4; ++i)
                {
                    if (i != lone)
                    {
                        points[n++] = Crossing(corner[vertex[lone]], value[vertex[lone]], corner[vertex[i]], value[vertex[i]]);
                    }
                }
                Append(output, points[0], points[1], points[2]);
                return;
            }
            // Two inside, two outside: a quad between the four crossing edges
            int[] inside = new int[2], outside = new int[2];
            int a = 0, b = 0;
            for (int i = 0; i < 4; ++i)
            {
                if (value[vertex[i]] < 0)
                {
                    inside[a++] = vertex[i];
                }
                else
                {
                    outside[b++] = vertex[i];
                }
            }
            Vector3f p00 = Crossing(corner[inside[0]], value[inside[0]], corner[outside[0]], value[outside[0]]);
            Vector3f p01 = Crossing(corner[inside[0]], value[inside[0]], corner[outside[1]], value[outside[1]]);
            Vector3f p11 = Crossing(corner[inside[1]], value[inside[1]], corner[outside[1]], value[outside[1]]);
            Vector3f p10 = Crossing(corner[inside[1]], value[inside[1]], corner[outside[0]], value[outside[0]]);
            Append(output, p00, p01, p11);
            Append(output, p00, p11, p10);
        }

        private static void Append(List<Float> output, Vector3f a, Vector3f b, Vector3f c)
        {
            output.Add(a.x); output.Add(a.y); output.Add(a.z);
            output.Add(b.x); output.Add(b.y); output.Add(b.z);
            output.Add(c.x); output.Add(c.y); output.Add(c.z);
        }

        private Vector3f Vertex(int triangle, int corner)
        {
            return new Vector3f(triangles[9 * triangle + 3 * corner], triangles[9 * triangle + 3 * corner + 1],
                                 triangles[9 * triangle + 3 * corner + 2]);
        }

        // The area of every triangle as the area of its subdivision with the points projected onto the surface
        private void MeasureAreas()
        {
            int count = triangles.Length / 9;
            triangleAreas = new Float[count];
            int k = subdivisions;
            pbrt.ParallelFor(0, count, (int t) =>
            {
                Vector3f a = Vertex(t, 0), b = Vertex(t, 1), c = Vertex(t, 2);
                Vector3f[] row = new Vector3f[k + 1], next = new Vector3f[k + 1];
                Float area = 0;
                for (int j = 0; j <= k; ++j)
                {
                    // Points (i, j) of the row j with i = 0 .. k - j
                    for (int i = 0; i <= k - j; ++i)
                    {
                        Float u = (Float)i / k, v = (Float)j / k;
                        Vector3f p = a + (b - a) * u + (c - a) * v;
                        bool corner = (i == 0 && j == 0) || (i == k && j == 0) || (i == 0 && j == k);
                        next[i] = ToRender(corner ? p : Project(p));
                    }
                    if (j > 0)
                    {
                        for (int i = 0; i <= k - j; ++i)
                        {
                            area += TriangleArea(row[i], row[i + 1], next[i]);
                            if (i < k - j)
                            {
                                area += TriangleArea(row[i + 1], next[i + 1], next[i]);
                            }
                        }
                    }
                    Vector3f[] swap = row;
                    row = next;
                    next = swap;
                }
                triangleAreas[t] = area;
            });
            cumulativeAreas = new Float[count];
            Float sum = 0;
            for (int t = 0; t < count; ++t)
            {
                sum += triangleAreas[t];
                cumulativeAreas[t] = sum;
            }
            totalArea = sum;
        }

        private static Float TriangleArea(Vector3f a, Vector3f b, Vector3f c)
        {
            return 0.5f * Length(Cross(b - a, c - a));
        }

        // A point of the surface (object space) uniform by the area measured in render space, from two random numbers in [0, 1)
        public Vector3f Sample(Float u0, Float u1)
        {
            Float target = u0 * totalArea;
            int low = 0, high = cumulativeAreas.Length - 1;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (cumulativeAreas[middle] <= target)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }
            Float begin = low > 0 ? cumulativeAreas[low - 1] : 0;
            Float remapped = triangleAreas[low] > 0 ? std.min((target - begin) / triangleAreas[low], 1 - 1e-5f) : 0;
            // Uniform in the triangle
            Float root = std.sqrt(remapped);
            Float b0 = 1 - root, b1 = u1 * root;
            Vector3f p = Vertex(low, 0) * b0 + Vertex(low, 1) * b1 + Vertex(low, 2) * (1 - b0 - b1);
            return Project(p);
        }

        // The tree of the triangles in render space with their outward normals, for the importance sampling of the receiving point
        private void BuildLightTree()
        {
            int count = triangleAreas.Length;
            Float[] renderVertices = new Float[9 * count];
            Float[] renderNormals = new Float[3 * count];
            Float[] m = renderFromObject;
            Float determinant = m[0] * (m[5] * m[10] - m[6] * m[9]) - m[1] * (m[4] * m[10] - m[6] * m[8]) +
                                 m[2] * (m[4] * m[9] - m[5] * m[8]);
            Float handedness = determinant < 0 ? -1 : 1;
            pbrt.ParallelFor(0, count, (int t) =>
            {
                Vector3f a = Vertex(t, 0), b = Vertex(t, 1), c = Vertex(t, 2);
                // The side of the triangle that the gradient points to is the outside
                Vector3f gradient = field.Gradient(Project((a + b + c) / 3.0f), gradientStep, analyticGradient);
                Float orientation = Dot(Cross(b - a, c - a), gradient) >= 0 ? 1 : -1;
                Vector3f ra = ToRender(a), rb = ToRender(b), rc = ToRender(c);
                Vector3f normal = SafeNormalize(Cross(rb - ra, rc - ra)) * (orientation * handedness);
                renderVertices[9 * t] = ra.x;
                renderVertices[9 * t + 1] = ra.y;
                renderVertices[9 * t + 2] = ra.z;
                renderVertices[9 * t + 3] = rb.x;
                renderVertices[9 * t + 4] = rb.y;
                renderVertices[9 * t + 5] = rb.z;
                renderVertices[9 * t + 6] = rc.x;
                renderVertices[9 * t + 7] = rc.y;
                renderVertices[9 * t + 8] = rc.z;
                renderNormals[3 * t] = normal.x;
                renderNormals[3 * t + 1] = normal.y;
                renderNormals[3 * t + 2] = normal.z;
            });
            lightTree = new SdfLightTree(renderVertices, triangleAreas, renderNormals);
        }

        // A point of the surface (object space) chosen for the receiving point (render space) in proportion to the importance of the
        // triangles; areaDensity is the density per unit of area (render space) of the point
        public Vector3f SampleFrom(Vector3f receiver, Float u0, Float u1, out Float areaDensity)
        {
            int t = lightTree.Sample(receiver, u0, out Float probability, out Float remainder);
            Float root = std.sqrt(remainder);
            Float b0 = 1 - root, b1 = u1 * root;
            Vector3f p = Vertex(t, 0) * b0 + Vertex(t, 1) * b1 + Vertex(t, 2) * (1 - b0 - b1);
            areaDensity = triangleAreas[t] > 0 ? probability / triangleAreas[t] : 0;
            return Project(p);
        }

        // The density per unit of area of SampleFrom at a point of the surface (render space): that of the triangle closest to it
        public Float DensityFrom(Vector3f receiver, Vector3f renderPoint)
        {
            int t = lightTree.Closest(renderPoint);
            return triangleAreas[t] > 0 ? lightTree.Probability(receiver, t) / triangleAreas[t] : 0;
        }

        private readonly SdfNode field;
        private SdfLightTree lightTree;
        private readonly Float lipschitz, gradientStep;
        private readonly bool analyticGradient;
        private readonly Vector3f lower, upper;
        private readonly Float[] renderFromObject;
        private readonly int subdivisions;
        private Float domainScale;
        private Float[] triangles, triangleAreas, cumulativeAreas;
        private Float totalArea;
    }

}  // namespace pbrt
