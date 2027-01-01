// (not in pbrt-v4) sdfmesh.cs
//
// Triangle meshes as signed distance fields (what Octane calls vectorizing a mesh). SdfMeshDistance is the exact field: the distance
// to the closest point of the mesh found with a bounding volume hierarchy, signed by the angle weighted pseudonormal of the closest
// feature (Baerentzen and Aanaes 2005), which is exact for a closed, consistently oriented mesh. SdfGrid is a field sampled on a
// regular grid (baked from the exact one, or from any other field) with a cubic or a linear reconstruction.

using System;
using System.Collections.Generic;

namespace pbrt
{

    // How the inside of a mesh is told from the outside: by the pseudonormal of the closest feature (exact for a closed mesh, wrong near
    // holes), by the generalized winding number (Jacobson et al. 2013; a hole only blurs the sign), or by the pseudonormal for a closed
    // mesh and the hybrid of the two for any other
    public enum SdfMeshSign
    {
        Pseudonormal,
        Winding,
        Automatic
    }

    // SdfMeshDistance Definition
    public sealed class SdfMeshDistance : SdfNode
    {
        // The mesh is given by its vertices and the three indices of every triangle (counter clockwise seen from outside)
        public SdfMeshDistance(Vector3f[] vertices, int[] indices, SdfMeshSign sign)
        {
            this.vertices = vertices;
            int triangleCount = indices.Length / 3;
            this.indices = indices;
            faceNormals = new Vector3f[triangleCount];
            vertexNormals = new Vector3f[vertices.Length];
            Dictionary<long, Vector3f> edgeSums = new Dictionary<long, Vector3f>();
            Dictionary<long, int> edgeUses = new Dictionary<long, int>();
            for (int t = 0; t < triangleCount; ++t)
            {
                int i0 = indices[3 * t], i1 = indices[3 * t + 1], i2 = indices[3 * t + 2];
                Vector3f p0 = vertices[i0], p1 = vertices[i1], p2 = vertices[i2];
                Vector3f n = Cross(p1 - p0, p2 - p0);
                Float length = Length(n);
                Vector3f faceNormal = length > 0 ? n / length : new Vector3f(0, 0, 0);
                faceNormals[t] = faceNormal;
                AddEdge(edgeSums, edgeUses, i0, i1, faceNormal);
                AddEdge(edgeSums, edgeUses, i1, i2, faceNormal);
                AddEdge(edgeSums, edgeUses, i2, i0, faceNormal);
                vertexNormals[i0] = vertexNormals[i0] + Angle(p1 - p0, p2 - p0) * faceNormal;
                vertexNormals[i1] = vertexNormals[i1] + Angle(p2 - p1, p0 - p1) * faceNormal;
                vertexNormals[i2] = vertexNormals[i2] + Angle(p0 - p2, p1 - p2) * faceNormal;
            }
            edgeNormals = edgeSums;
            // A closed mesh has every edge in exactly two triangles
            closed = true;
            foreach (KeyValuePair<long, int> use in edgeUses)
            {
                if (use.Value != 2)
                {
                    closed = false;
                    break;
                }
            }
            signMode = sign == SdfMeshSign.Winding ? 1 : 0;
            BuildHierarchy();
            if (sign == SdfMeshSign.Automatic)
            {
                // The pseudonormal is wrong where the shells of a closed mesh overlap or intersect themselves, and the winding number is
                // wrong (near 0.5) around the openings of a mesh that is not closed. The hybrid takes the winding number where it is
                // decisive and the pseudonormal where it is not. A closed mesh keeps the pseudonormal unless the two signs ever disagree
                // at the points of a grid.
                signMode = !closed || SignsDisagree() ? 2 : 0;
            }
        }

        // Whether the pseudonormal and the winding number give a different sign at the points of a grid over the box of the mesh
        // (points within a thousandth of the box of the surface are left out, where either can flip)
        private bool SignsDisagree()
        {
            VertexBounds(out Vector3f lowerBound, out Vector3f upperBound);
            Vector3f size = upperBound - lowerBound;
            Float tolerance = 1e-3f * Length(size);
            const int count = 14;
            int disagreements = 0;
            for (int z = 0; z < count; ++z)
            {
                for (int y = 0; y < count; ++y)
                {
                    for (int x = 0; x < count; ++x)
                    {
                        // The grid covers the box with a jitter that is the same on every run
                        Float jx = 0.5f + 0.37f * std.sin(12.9898f * x + 78.233f * y + 37.719f * z);
                        Float jy = 0.5f + 0.37f * std.sin(39.346f * x + 11.135f * y + 83.155f * z);
                        Float jz = 0.5f + 0.37f * std.sin(73.156f * x + 52.235f * y + 9.151f * z);
                        Vector3f p = new Vector3f(lowerBound.x + size.x * (x + jx) / count, lowerBound.y + size.y * (y + jy) / count,
                                                    lowerBound.z + size.z * (z + jz) / count);
                        Float byPseudonormal = Signed(p, 0);
                        if (std.abs(byPseudonormal) < tolerance)
                        {
                            continue;
                        }
                        if ((byPseudonormal < 0) != (WindingNumber(p) > 0.5f))
                        {
                            ++disagreements;
                        }
                    }
                }
            }
            return disagreements > 0;
        }

        // Whether every edge of the mesh belongs to two triangles
        public bool IsClosed()
        {
            return closed;
        }

        // Whether the winding number takes part in the sign (alone, or with the pseudonormal)
        public bool UsesWinding()
        {
            return signMode != 0;
        }

        private static Float Angle(Vector3f a, Vector3f b)
        {
            Float denominator = Length(a) * Length(b);
            if (denominator == 0)
            {
                return 0;
            }
            return std.acos(std.min(std.max(Dot(a, b) / denominator, -1), 1));
        }

        private static long EdgeKey(int i, int j)
        {
            return i < j ? (((long)i) << 32) | (uint)j : (((long)j) << 32) | (uint)i;
        }

        private static void AddEdge(Dictionary<long, Vector3f> sums, Dictionary<long, int> uses, int i, int j, Vector3f faceNormal)
        {
            long key = EdgeKey(i, j);
            sums.TryGetValue(key, out Vector3f current);
            sums[key] = current + faceNormal;
            uses.TryGetValue(key, out int count);
            uses[key] = count + 1;
        }

        // The bounds of the mesh vertices
        public void VertexBounds(out Vector3f lower, out Vector3f upper)
        {
            Float x0 = Float.MaxValue, y0 = Float.MaxValue, z0 = Float.MaxValue;
            Float x1 = Float.MinValue, y1 = Float.MinValue, z1 = Float.MinValue;
            for (int i = 0; i < vertices.Length; ++i)
            {
                x0 = std.min(x0, vertices[i].x);
                y0 = std.min(y0, vertices[i].y);
                z0 = std.min(z0, vertices[i].z);
                x1 = std.max(x1, vertices[i].x);
                y1 = std.max(y1, vertices[i].y);
                z1 = std.max(z1, vertices[i].z);
            }
            lower = new Vector3f(x0, y0, z0);
            upper = new Vector3f(x1, y1, z1);
        }

        // The hierarchy: nodes in depth first order; a leaf holds triangleCount triangles from firstTriangle of the ordered list
        private struct HierarchyNode
        {
            public Float x0, y0, z0, x1, y1, z1;
            public int secondChild;
            public int firstTriangle;
            public int triangleCount;
            // For the winding number: the area vector (the sum of the area weighted normals), the area weighted center and the
            // radius about the center of the triangles of the node
            public Float ax, ay, az, area, cx, cy, cz, radius;
        }

        private void BuildHierarchy()
        {
            int triangleCount = indices.Length / 3;
            order = new int[triangleCount];
            Vector3f[] centroids = new Vector3f[triangleCount];
            for (int t = 0; t < triangleCount; ++t)
            {
                order[t] = t;
                centroids[t] = (vertices[indices[3 * t]] + vertices[indices[3 * t + 1]] + vertices[indices[3 * t + 2]]) / 3.0f;
            }
            nodes = new List<HierarchyNode>();
            Build(0, triangleCount, centroids);
        }

        private unsafe int Build(int begin, int end, Vector3f[] centroids)
        {
            HierarchyNode node = new HierarchyNode();
            node.x0 = node.y0 = node.z0 = Float.MaxValue;
            node.x1 = node.y1 = node.z1 = Float.MinValue;
            Float cx0 = Float.MaxValue, cy0 = Float.MaxValue, cz0 = Float.MaxValue;
            Float cx1 = Float.MinValue, cy1 = Float.MinValue, cz1 = Float.MinValue;
            for (int i = begin; i < end; ++i)
            {
                int t = order[i];
                for (int k = 0; k < 3; ++k)
                {
                    Vector3f v = vertices[indices[3 * t + k]];
                    node.x0 = std.min(node.x0, v.x);
                    node.y0 = std.min(node.y0, v.y);
                    node.z0 = std.min(node.z0, v.z);
                    node.x1 = std.max(node.x1, v.x);
                    node.y1 = std.max(node.y1, v.y);
                    node.z1 = std.max(node.z1, v.z);
                }
                cx0 = std.min(cx0, centroids[t].x);
                cy0 = std.min(cy0, centroids[t].y);
                cz0 = std.min(cz0, centroids[t].z);
                cx1 = std.max(cx1, centroids[t].x);
                cy1 = std.max(cy1, centroids[t].y);
                cz1 = std.max(cz1, centroids[t].z);
            }
            int index = nodes.Count;
            nodes.Add(node);
            if (end - begin <= 4)
            {
                node.firstTriangle = begin;
                node.triangleCount = end - begin;
                AggregateLeaf(&node, begin, end);
                nodes[index] = node;
                return index;
            }
            // Split at the median of the centroids along the longest axis of the centroid bounds
            Float ex = cx1 - cx0, ey = cy1 - cy0, ez = cz1 - cz0;
            int axis = ex >= ey && ex >= ez ? 0 : (ey >= ez ? 1 : 2);
            Array.Sort(order, begin, end - begin, Comparer<int>.Create((int a, int b) =>
            {
                return centroids[a][axis].CompareTo(centroids[b][axis]);
            }));
            int middle = (begin + end) / 2;
            Build(begin, middle, centroids);
            node.secondChild = Build(middle, end, centroids);
            AggregateChildren(&node, nodes[index + 1], nodes[node.secondChild]);
            nodes[index] = node;
            return index;
        }

        private unsafe void AggregateLeaf(HierarchyNode* node, int begin, int end)
        {
            Float ax = 0, ay = 0, az = 0, area = 0, cx = 0, cy = 0, cz = 0;
            for (int i = begin; i < end; ++i)
            {
                int t = order[i];
                Vector3f p0 = vertices[indices[3 * t]], p1 = vertices[indices[3 * t + 1]], p2 = vertices[indices[3 * t + 2]];
                Vector3f areaVector = 0.5f * Cross(p1 - p0, p2 - p0);
                Float triangleArea = Length(areaVector);
                Vector3f center = (p0 + p1 + p2) / 3.0f;
                ax += areaVector.x;
                ay += areaVector.y;
                az += areaVector.z;
                area += triangleArea;
                cx += triangleArea * center.x;
                cy += triangleArea * center.y;
                cz += triangleArea * center.z;
            }
            if (area > 0)
            {
                cx /= area;
                cy /= area;
                cz /= area;
            }
            else
            {
                cx = 0.5f * (node->x0 + node->x1);
                cy = 0.5f * (node->y0 + node->y1);
                cz = 0.5f * (node->z0 + node->z1);
            }
            Float radius = 0;
            for (int i = begin; i < end; ++i)
            {
                int t = order[i];
                for (int k = 0; k < 3; ++k)
                {
                    Vector3f v = vertices[indices[3 * t + k]];
                    radius = std.max(radius, Length(new Vector3f(v.x - cx, v.y - cy, v.z - cz)));
                }
            }
            node->ax = ax;
            node->ay = ay;
            node->az = az;
            node->area = area;
            node->cx = cx;
            node->cy = cy;
            node->cz = cz;
            node->radius = radius;
        }

        private static unsafe void AggregateChildren(HierarchyNode* node, HierarchyNode first, HierarchyNode second)
        {
            node->ax = first.ax + second.ax;
            node->ay = first.ay + second.ay;
            node->az = first.az + second.az;
            node->area = first.area + second.area;
            if (node->area > 0)
            {
                node->cx = (first.area * first.cx + second.area * second.cx) / node->area;
                node->cy = (first.area * first.cy + second.area * second.cy) / node->area;
                node->cz = (first.area * first.cz + second.area * second.cz) / node->area;
            }
            else
            {
                node->cx = 0.5f * (node->x0 + node->x1);
                node->cy = 0.5f * (node->y0 + node->y1);
                node->cz = 0.5f * (node->z0 + node->z1);
            }
            Float r0 = Length(new Vector3f(first.cx - node->cx, first.cy - node->cy, first.cz - node->cz)) + first.radius;
            Float r1 = Length(new Vector3f(second.cx - node->cx, second.cy - node->cy, second.cz - node->cz)) + second.radius;
            node->radius = std.max(r0, r1);
        }

        // The signed solid angle of a triangle seen from p, divided by 4 pi (Van Oosterom and Strackee 1983): the winding number of
        // the triangle, positive when p is on the side that the counter clockwise normal points away from
        private static Float TriangleWinding(Vector3f p, Vector3f v0, Vector3f v1, Vector3f v2)
        {
            Vector3f a = v0 - p, b = v1 - p, c = v2 - p;
            Float la = Length(a), lb = Length(b), lc = Length(c);
            Float numerator = Dot(a, Cross(b, c));
            Float denominator = la * lb * lc + Dot(a, b) * lc + Dot(a, c) * lb + Dot(b, c) * la;
            return 2 * std.atan2(numerator, denominator) / (4 * Pi);
        }

        // The generalized winding number at p, 1 inside a closed mesh and 0 outside: the sum over the triangles of their solid
        // angles, where a node of the hierarchy that is far from p compared with its radius is replaced by the dipole of its area
        // vector (Barill et al. 2018, order 0 with beta = 4)
        public Float WindingNumber(Vector3f p)
        {
            Float sum = 0;
            Span<int> stack = stackalloc int[64];
            int stackSize = 0;
            stack[stackSize++] = 0;
            while (stackSize > 0)
            {
                int nodeIndex = stack[--stackSize];
                HierarchyNode node = nodes[nodeIndex];
                Float dx = node.cx - p.x, dy = node.cy - p.y, dz = node.cz - p.z;
                Float distanceSquared = dx * dx + dy * dy + dz * dz;
                Float reach = 4 * node.radius;
                if (distanceSquared > reach * reach)
                {
                    Float distance = std.sqrt(distanceSquared);
                    sum += (node.ax * dx + node.ay * dy + node.az * dz) / (4 * Pi * distanceSquared * distance);
                }
                else if (node.triangleCount > 0)
                {
                    for (int i = 0; i < node.triangleCount; ++i)
                    {
                        int t = order[node.firstTriangle + i];
                        sum += TriangleWinding(p, vertices[indices[3 * t]], vertices[indices[3 * t + 1]], vertices[indices[3 * t + 2]]);
                    }
                }
                else
                {
                    stack[stackSize++] = node.secondChild;
                    stack[stackSize++] = nodeIndex + 1;
                }
            }
            return sum;
        }

        // The same sum over all triangles, without the approximation
        public Float WindingNumberExact(Vector3f p)
        {
            Float sum = 0;
            for (int t = 0; t < indices.Length / 3; ++t)
            {
                sum += TriangleWinding(p, vertices[indices[3 * t]], vertices[indices[3 * t + 1]], vertices[indices[3 * t + 2]]);
            }
            return sum;
        }

        // The squared distance from p to a node's box
        private static Float BoxDistanceSquared(HierarchyNode node, Vector3f p)
        {
            Float dx = std.max(std.max(node.x0 - p.x, 0), p.x - node.x1);
            Float dy = std.max(std.max(node.y0 - p.y, 0), p.y - node.y1);
            Float dz = std.max(std.max(node.z0 - p.z, 0), p.z - node.z1);
            return dx * dx + dy * dy + dz * dz;
        }

        // The closest point of a triangle to p and the feature it lies on: 0 the face, 1..3 the vertices, 4..6 the edges ab, bc, ca
        public static unsafe Vector3f ClosestOnTriangle(Vector3f p, Vector3f a, Vector3f b, Vector3f c, int* feature)
        {
            Vector3f ab = b - a, ac = c - a, ap = p - a;
            Float d1 = Dot(ab, ap), d2 = Dot(ac, ap);
            if (d1 <= 0 && d2 <= 0)
            {
                *feature = 1;
                return a;
            }
            Vector3f bp = p - b;
            Float d3 = Dot(ab, bp), d4 = Dot(ac, bp);
            if (d3 >= 0 && d4 <= d3)
            {
                *feature = 2;
                return b;
            }
            Float vc = d1 * d4 - d3 * d2;
            if (vc <= 0 && d1 >= 0 && d3 <= 0)
            {
                *feature = 4;
                return a + ab * (d1 / (d1 - d3));
            }
            Vector3f cp = p - c;
            Float d5 = Dot(ab, cp), d6 = Dot(ac, cp);
            if (d6 >= 0 && d5 <= d6)
            {
                *feature = 3;
                return c;
            }
            Float vb = d5 * d2 - d1 * d6;
            if (vb <= 0 && d2 >= 0 && d6 <= 0)
            {
                *feature = 6;
                return a + ac * (d2 / (d2 - d6));
            }
            Float va = d3 * d6 - d5 * d4;
            if (va <= 0 && (d4 - d3) >= 0 && (d5 - d6) >= 0)
            {
                *feature = 5;
                return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));
            }
            Float denominator = 1 / (va + vb + vc);
            *feature = 0;
            return a + ab * (vb * denominator) + ac * (vc * denominator);
        }

        public override bool Bounds(out Vector3f lower, out Vector3f upper, out bool grows)
        {
            VertexBounds(out lower, out upper);
            grows = true;
            return true;
        }

        public override Float Evaluate(Vector3f p)
        {
            return Signed(p, signMode);
        }

        // The squared distance from p to the mesh, with the closest triangle, the feature of it that is closest and the point
        private unsafe Float Nearest(Vector3f p, int* bestTriangle, int* bestFeature, Vector3f* bestPoint)
        {
            Float best = Float.MaxValue;
            *bestTriangle = -1;
            *bestFeature = 0;
            *bestPoint = new Vector3f(0, 0, 0);
            Span<int> stack = stackalloc int[64];
            int stackSize = 0;
            stack[stackSize++] = 0;
            while (stackSize > 0)
            {
                int nodeIndex = stack[--stackSize];
                HierarchyNode node = nodes[nodeIndex];
                if (BoxDistanceSquared(node, p) >= best)
                {
                    continue;
                }
                if (node.triangleCount > 0)
                {
                    for (int i = 0; i < node.triangleCount; ++i)
                    {
                        int t = order[node.firstTriangle + i];
                        int feature;
                        Vector3f q = ClosestOnTriangle(p, vertices[indices[3 * t]], vertices[indices[3 * t + 1]],
                                                        vertices[indices[3 * t + 2]], &feature);
                        Float distanceSquared = LengthSquared(q - p);
                        if (distanceSquared < best)
                        {
                            best = distanceSquared;
                            *bestTriangle = t;
                            *bestFeature = feature;
                            *bestPoint = q;
                        }
                    }
                }
                else
                {
                    // Visit the nearer child first (it is pushed last)
                    int first = nodeIndex + 1, second = node.secondChild;
                    if (BoxDistanceSquared(nodes[first], p) > BoxDistanceSquared(nodes[second], p))
                    {
                        int swap = first;
                        first = second;
                        second = swap;
                    }
                    stack[stackSize++] = second;
                    stack[stackSize++] = first;
                }
            }
            return best;
        }

        // The distance from p to the closest point of the mesh, without a sign (macrofacetvdb.cs)
        public unsafe Float UnsignedDistance(Vector3f p)
        {
            Vector3f bestPoint;
            int bestFeature;
            int bestTriangle;
            return std.sqrt(Nearest(p, &bestTriangle, &bestFeature, &bestPoint));
        }

        private unsafe Float Signed(Vector3f p, int mode)
        {
            Vector3f bestPoint;
            int bestFeature;
            int bestTriangle;
            Float best = Nearest(p, &bestTriangle, &bestFeature, &bestPoint);
            if (bestTriangle < 0)
            {
                return Float.MaxValue;
            }
            Float distance = std.sqrt(best);
            return IsInside(p, bestPoint, bestTriangle, bestFeature, mode) ? -distance : distance;
        }

        // Whether p is inside, given the triangle, feature and point of the mesh that are closest to it: by the way the mesh
        // tells its sign
        public bool IsInside(Vector3f p, Vector3f bestPoint, int bestTriangle, int bestFeature)
        {
            return IsInside(p, bestPoint, bestTriangle, bestFeature, signMode);
        }

        private bool IsInside(Vector3f p, Vector3f bestPoint, int bestTriangle, int bestFeature, int mode)
        {
            if (mode == 1)
            {
                return WindingNumber(p) > 0.5f;
            }
            if (mode == 2)
            {
                // A winding number that is clearly 0 or clearly 1 (or more) decides; one near 0.5 is the blur of an opening
                Float winding = WindingNumber(p);
                if (winding > 0.8f)
                {
                    return true;
                }
                if (winding < 0.2f)
                {
                    return false;
                }
            }
            return IsBehind(p, bestPoint, bestTriangle, bestFeature);
        }

        // Whether p is on the inner side of the feature of a triangle that is closest to it, by the pseudonormal of the feature
        private bool IsBehind(Vector3f p, Vector3f bestPoint, int bestTriangle, int bestFeature)
        {
            return Dot(p - bestPoint, FeatureNormal(bestTriangle, bestFeature)) < 0;
        }

        // The pseudonormal of a feature of a triangle: of its face (0), of one of its corners (1 to 3) or of one of its edges (4 to 6)
        private Vector3f FeatureNormal(int bestTriangle, int bestFeature)
        {
            Vector3f pseudonormal = faceNormals[bestTriangle];
            int i0 = indices[3 * bestTriangle], i1 = indices[3 * bestTriangle + 1], i2 = indices[3 * bestTriangle + 2];
            if (bestFeature == 1)
            {
                pseudonormal = vertexNormals[i0];
            }
            else if (bestFeature == 2)
            {
                pseudonormal = vertexNormals[i1];
            }
            else if (bestFeature == 3)
            {
                pseudonormal = vertexNormals[i2];
            }
            else if (bestFeature == 4)
            {
                pseudonormal = edgeNormals[EdgeKey(i0, i1)];
            }
            else if (bestFeature == 5)
            {
                pseudonormal = edgeNormals[EdgeKey(i1, i2)];
            }
            else if (bestFeature == 6)
            {
                pseudonormal = edgeNormals[EdgeKey(i2, i0)];
            }
            return pseudonormal;
        }

        // The gradient of the signed distance at p, from the closest point of the mesh: the direction from that point to p, turned
        // about for a point inside. For a point closest to the inside of a triangle that is the normal of the triangle, which does
        // not lose its digits as p comes to the surface; for one closest to an edge or a corner the direction is kept until p is
        // within the rounding of the closest point, where the pseudonormal of the feature takes its place.
        public Vector3f GradientFrom(Vector3f p, Vector3f bestPoint, int bestTriangle, int bestFeature, Float distance, bool inside)
        {
            Vector3f offset = p - bestPoint;
            Float size = std.max(std.max(std.abs(p.x), std.abs(p.y)), std.max(std.abs(p.z), 1));
            bool onSurface = !(distance > 1024 * MachineEpsilon * size);
            if (bestFeature == 0)
            {
                Vector3f normal = faceNormals[bestTriangle];
                bool turned = !onSurface && (Dot(offset, normal) < 0) != inside;
                return turned ? -normal : normal;
            }
            if (onSurface)
            {
                return SafeNormalize(FeatureNormal(bestTriangle, bestFeature));
            }
            return offset * ((inside ? -1 : 1) / distance);
        }

        public override unsafe Vector3f AnalyticGradient(Vector3f p, Float h)
        {
            Vector3f bestPoint;
            int bestFeature;
            int bestTriangle;
            Float best = Nearest(p, &bestTriangle, &bestFeature, &bestPoint);
            if (bestTriangle < 0)
            {
                return new Vector3f(0, 0, 0);
            }
            return GradientFrom(p, bestPoint, bestTriangle, bestFeature, std.sqrt(best),
                                IsInside(p, bestPoint, bestTriangle, bestFeature, signMode));
        }

        public Vector3f Corner(int triangle, int corner)
        {
            return vertices[indices[3 * triangle + corner]];
        }

        // The largest distance from a point to a triangle, which is at one of its corners
        public Float Farthest(Vector3f a, int triangle)
        {
            return std.sqrt(std.max(LengthSquared(Corner(triangle, 0) - a),
                                      std.max(LengthSquared(Corner(triangle, 1) - a), LengthSquared(Corner(triangle, 2) - a))));
        }

        // Whether a triangle whose closest point to the center is q can be the closest triangle to some point of the ball, when
        // the point a of the mesh is the closest one to the center. Two tests, each of which rules a triangle out for certain:
        //  - by radius (Pujol, "Efficient discretization of signed distance fields", 2022, section 5.1, for a ball instead of
        //    the box of an octree node): the closest triangle of a point of the ball is no farther from the center than a
        //    is plus twice the radius;
        //  - by the plane halfway between a and a point b of the triangle: the ball is on the side of a if
        //    (|c - b|^2 - |c - a|^2) / (2 |a - b|) > radius, and over the triangle |c - b| is at least |c - q| and |a - b| at
        //    most the distance from a to its farthest corner. Then a is nearer than the triangle everywhere in the ball.
        public bool CanBeClosest(Vector3f center, Float radius, Vector3f a, Vector3f q, int triangle)
        {
            Float nearest = LengthSquared(a - center), distance = LengthSquared(q - center);
            Float reach = std.sqrt(nearest) + 2 * radius;
            if (distance > reach * reach * (1 + 1e-5f))
            {
                return false;
            }
            return distance - nearest <= 2 * radius * Farthest(a, triangle) * (1 + 1e-5f);
        }

        // The field of a cell (SdfNode.Prune): only the triangles that can be the closest one to a point of the ball. The
        // distance is then from the list; the sign is that of the center for a ball that the surface does not cross, and
        // asked of the mesh (its pseudonormals or its winding number) for one that it does.
        public override unsafe SdfNode Prune(Vector3f center, Float radius, out Float lower, out Float upper)
        {
            Vector3f a;
            int closestFeature;
            int closestTriangle;
            Float squared = Nearest(center, &closestTriangle, &closestFeature, &a);
            if (closestTriangle < 0)
            {
                lower = upper = Float.MaxValue;
                return this;
            }
            Float value = IsInside(center, a, closestTriangle, closestFeature) ? -std.sqrt(squared) : std.sqrt(squared);
            lower = value - radius;
            upper = value + radius;
            Float reach = std.abs(value) + 2 * radius, reachSquared = reach * reach * (1 + 1e-5f);
            List<int> near = new List<int>();
            Span<int> stack = stackalloc int[64];
            int stackSize = 0;
            stack[stackSize++] = 0;
            while (stackSize > 0)
            {
                int nodeIndex = stack[--stackSize];
                HierarchyNode node = nodes[nodeIndex];
                if (BoxDistanceSquared(node, center) > reachSquared)
                {
                    continue;
                }
                if (node.triangleCount == 0)
                {
                    stack[stackSize++] = node.secondChild;
                    stack[stackSize++] = nodeIndex + 1;
                    continue;
                }
                for (int i = 0; i < node.triangleCount; ++i)
                {
                    int t = order[node.firstTriangle + i];
                    int feature;
                    Vector3f q = ClosestOnTriangle(center, vertices[indices[3 * t]], vertices[indices[3 * t + 1]], vertices[indices[3 * t + 2]],
                                                    &feature);
                    if (t == closestTriangle || CanBeClosest(center, radius, a, q, t))
                    {
                        near.Add(t);
                        if (near.Count > SdfMeshPart.MostTriangles)
                        {
                            // Too many for a list that is gone through one by one: the hierarchy is the faster way
                            return this;
                        }
                    }
                }
            }
            near.Sort();
            return new SdfMeshPart(this, near.ToArray(), std.abs(value) <= radius ? 0 : (value < 0 ? -1 : 1));
        }

        private readonly Vector3f[] vertices;
        private readonly int[] indices;
        private readonly Vector3f[] faceNormals, vertexNormals;
        private readonly Dictionary<long, Vector3f> edgeNormals;
        private readonly bool closed;
        // 0 the pseudonormal, 1 the winding number, 2 the winding number where it is decisive and the pseudonormal elsewhere
        private int signMode;
        private List<HierarchyNode> nodes;
        private int[] order;
    }

    // SdfMeshPart Definition: the exact distance to a mesh from a short list of its triangles, for a region in which no other
    // triangle can be the closest (SdfMeshDistance.Prune). side is the sign of the whole region (-1 inside, 1 outside), or 0
    // for a region that the surface crosses, where the mesh tells the sign as it does for itself.
    public sealed class SdfMeshPart : SdfNode
    {
        public const int MostTriangles = 48;

        public SdfMeshPart(SdfMeshDistance mesh, int[] triangles, int side)
        {
            this.mesh = mesh;
            this.triangles = triangles;
            this.side = side;
        }

        public override unsafe Float Evaluate(Vector3f p)
        {
            Vector3f bestPoint;
            int bestFeature;
            int bestTriangle;
            Float best = Nearest(p, &bestTriangle, &bestFeature, &bestPoint);
            if (bestTriangle < 0)
            {
                return Float.MaxValue;
            }
            Float distance = std.sqrt(best);
            if (side != 0)
            {
                return side * distance;
            }
            return mesh.IsInside(p, bestPoint, bestTriangle, bestFeature) ? -distance : distance;
        }

        public override unsafe Vector3f AnalyticGradient(Vector3f p, Float h)
        {
            Vector3f bestPoint;
            int bestFeature;
            int bestTriangle;
            Float best = Nearest(p, &bestTriangle, &bestFeature, &bestPoint);
            if (bestTriangle < 0)
            {
                return new Vector3f(0, 0, 0);
            }
            bool inside = side != 0 ? side < 0 : mesh.IsInside(p, bestPoint, bestTriangle, bestFeature);
            return mesh.GradientFrom(p, bestPoint, bestTriangle, bestFeature, std.sqrt(best), inside);
        }

        // The squared distance from p to the triangles of the list, with the closest triangle, its closest feature and the point
        private unsafe Float Nearest(Vector3f p, int* bestTriangle, int* bestFeature, Vector3f* bestPoint)
        {
            Float best = Float.MaxValue;
            *bestTriangle = -1;
            *bestFeature = 0;
            *bestPoint = new Vector3f(0, 0, 0);
            for (int i = 0; i < triangles.Length; ++i)
            {
                int t = triangles[i];
                int feature;
                Vector3f q = SdfMeshDistance.ClosestOnTriangle(p, mesh.Corner(t, 0), mesh.Corner(t, 1), mesh.Corner(t, 2), &feature);
                Float distanceSquared = LengthSquared(q - p);
                if (distanceSquared < best)
                {
                    best = distanceSquared;
                    *bestTriangle = t;
                    *bestFeature = feature;
                    *bestPoint = q;
                }
            }
            return best;
        }

        public override bool IsRigorous()
        {
            return mesh.IsRigorous();
        }

        public override bool Bounds(out Vector3f lower, out Vector3f upper, out bool grows)
        {
            return mesh.Bounds(out lower, out upper, out grows);
        }

        // A smaller region inside the one of this list: the same tests among the triangles of the list
        public override unsafe SdfNode Prune(Vector3f center, Float radius, out Float lower, out Float upper)
        {
            Float value = Evaluate(center);
            lower = value - radius;
            upper = value + radius;
            Float best = Float.MaxValue;
            int closest = -1;
            Vector3f a = new Vector3f(0, 0, 0);
            Vector3f[] points = new Vector3f[triangles.Length];
            for (int i = 0; i < triangles.Length; ++i)
            {
                int t = triangles[i];
                int feature;
                points[i] = SdfMeshDistance.ClosestOnTriangle(center, mesh.Corner(t, 0), mesh.Corner(t, 1), mesh.Corner(t, 2), &feature);
                Float distanceSquared = LengthSquared(points[i] - center);
                if (distanceSquared < best)
                {
                    best = distanceSquared;
                    closest = i;
                    a = points[i];
                }
            }
            List<int> near = new List<int>();
            for (int i = 0; i < triangles.Length; ++i)
            {
                if (i == closest || mesh.CanBeClosest(center, radius, a, points[i], triangles[i]))
                {
                    near.Add(triangles[i]);
                }
            }
            int sign = side != 0 ? side : (std.abs(value) <= radius ? 0 : (value < 0 ? -1 : 1));
            return near.Count == triangles.Length && sign == side ? this : new SdfMeshPart(mesh, near.ToArray(), sign);
        }

        public override void Signature(System.Text.StringBuilder key)
        {
            key.Append("MP").Append(SdfIdentity.Of(mesh)).Append('|').Append(side);
            for (int i = 0; i < triangles.Length; ++i)
            {
                key.Append(',').Append(triangles[i]);
            }
        }

        private readonly SdfMeshDistance mesh;
        private readonly int[] triangles;
        private readonly int side;
    }

    // SdfGrid Definition
    public sealed class SdfGrid : SdfNode
    {
        // values holds (resolution.x + 1) * (resolution.y + 1) * (resolution.z + 1) samples at the corners of the cells of the box
        public SdfGrid(Vector3f lower, Vector3f upper, int resolutionX, int resolutionY, int resolutionZ, float[] values,
                       bool cubic)
        {
            this.lower = lower;
            this.upper = upper;
            countX = resolutionX + 1;
            countY = resolutionY + 1;
            countZ = resolutionZ + 1;
            this.values = values;
            this.cubic = cubic;
            spacing = new Vector3f((upper.x - lower.x) / resolutionX, (upper.y - lower.y) / resolutionY,
                                    (upper.z - lower.z) / resolutionZ);
        }

        // Samples a field at the grid points, in parallel
        public static SdfGrid Bake(SdfNode field, Vector3f lower, Vector3f upper, int resolutionX, int resolutionY,
                                   int resolutionZ, bool cubic)
        {
            int cx = resolutionX + 1, cy = resolutionY + 1, cz = resolutionZ + 1;
            float[] values = new float[cx * cy * cz];
            Float sx = (upper.x - lower.x) / resolutionX, sy = (upper.y - lower.y) / resolutionY,
                   sz = (upper.z - lower.z) / resolutionZ;
            pbrt.ParallelFor(0, cz, (int z) =>
            {
                for (int y = 0; y < cy; ++y)
                {
                    for (int x = 0; x < cx; ++x)
                    {
                        values[x + cx * (y + cy * z)] =
                            (float)field.Evaluate(new Vector3f(lower.x + x * sx, lower.y + y * sy, lower.z + z * sz));
                    }
                }
            });
            return new SdfGrid(lower, upper, resolutionX, resolutionY, resolutionZ, values, cubic);
        }

        private Float Sample(int x, int y, int z)
        {
            x = std.min(std.max(x, 0), countX - 1);
            y = std.min(std.max(y, 0), countY - 1);
            z = std.min(std.max(z, 0), countZ - 1);
            return values[x + countX * (y + countY * z)];
        }

        private static void CubicWeights(Float t, Span<Float> w)
        {
            Float t2 = t * t, t3 = t2 * t;
            w[0] = -0.5f * t3 + t2 - 0.5f * t;
            w[1] = 1.5f * t3 - 2.5f * t2 + 1;
            w[2] = -1.5f * t3 + 2 * t2 + 0.5f * t;
            w[3] = 0.5f * t3 - 0.5f * t2;
        }

        public override Float Evaluate(Vector3f p)
        {
            // Outside the box the field continues as the distance to the box added to the border value
            Float cx = std.min(std.max(p.x, lower.x), upper.x);
            Float cy = std.min(std.max(p.y, lower.y), upper.y);
            Float cz = std.min(std.max(p.z, lower.z), upper.z);
            Float outside = Length(new Vector3f(p.x - cx, p.y - cy, p.z - cz));
            Float gx = (cx - lower.x) / spacing.x, gy = (cy - lower.y) / spacing.y, gz = (cz - lower.z) / spacing.z;
            int ix = std.min((int)gx, countX - 2), iy = std.min((int)gy, countY - 2), iz = std.min((int)gz, countZ - 2);
            Float fx = gx - ix, fy = gy - iy, fz = gz - iz;
            Float value;
            if (cubic)
            {
                Span<Float> wx = stackalloc Float[4];
                Span<Float> wy = stackalloc Float[4];
                Span<Float> wz = stackalloc Float[4];
                CubicWeights(fx, wx);
                CubicWeights(fy, wy);
                CubicWeights(fz, wz);
                value = 0;
                for (int k = 0; k < 4; ++k)
                {
                    Float plane = 0;
                    for (int j = 0; j < 4; ++j)
                    {
                        Float row = wx[0] * Sample(ix - 1, iy + j - 1, iz + k - 1) + wx[1] * Sample(ix, iy + j - 1, iz + k - 1) +
                                     wx[2] * Sample(ix + 1, iy + j - 1, iz + k - 1) + wx[3] * Sample(ix + 2, iy + j - 1, iz + k - 1);
                        plane += wy[j] * row;
                    }
                    value += wz[k] * plane;
                }
            }
            else
            {
                Float c00 = Sample(ix, iy, iz) * (1 - fx) + Sample(ix + 1, iy, iz) * fx;
                Float c10 = Sample(ix, iy + 1, iz) * (1 - fx) + Sample(ix + 1, iy + 1, iz) * fx;
                Float c01 = Sample(ix, iy, iz + 1) * (1 - fx) + Sample(ix + 1, iy, iz + 1) * fx;
                Float c11 = Sample(ix, iy + 1, iz + 1) * (1 - fx) + Sample(ix + 1, iy + 1, iz + 1) * fx;
                value = (c00 * (1 - fy) + c10 * fy) * (1 - fz) + (c01 * (1 - fy) + c11 * fy) * fz;
            }
            // Outside the box the closest point of the box is at a right angle or more to everything inside it, so the distance
            // is at least sqrt(outside^2 + value^2). (The sum of the two, which this used to return, is an upper bound of the
            // distance, not a lower one: a tracer could step past a thin part, and a carving could cut into the object.)
            if (outside == 0)
            {
                return value;
            }
            return value > 0 ? std.sqrt(outside * outside + value * value) : value + outside;
        }

        // The box of the grid, which holds the mesh and its padding
        public override bool Bounds(out Vector3f lowerBound, out Vector3f upperBound, out bool grows)
        {
            lowerBound = lower;
            upperBound = upper;
            grows = false;
            return true;
        }

        // The reconstruction can overshoot a little between the samples of a distance
        public override Float Lipschitz()
        {
            return cubic ? 1.15f : 1.0f;
        }

        private readonly Vector3f lower, upper, spacing;
        private readonly int countX, countY, countZ;
        private readonly float[] values;
        private readonly bool cubic;
    }

    // SdfMeshLoader Definition
    public static class SdfMeshLoader
    {
        // Reads a PLY file and makes its signed distance field: exact for a resolution of 0 or less, otherwise baked on a grid with
        // that many cells along the longest side of the mesh box, which is padded on every side by padding times that side; sign is
        // "auto" (the pseudonormal of a closed mesh, the winding number of any other), "winding" or "pseudonormal"
        public static SdfNode Load(string filename, int resolution, Float padding, string sign)
        {
            TriQuadMesh mesh = TriQuadMesh.ReadPLY(pbrt.ResolveFilename(filename));
            mesh.ConvertToOnlyTriangles();
            if (mesh.triIndices.empty())
            {
                pbrt.ErrorExit(filename + ": no triangles in the mesh.");
            }
            Vector3f[] vertices = new Vector3f[mesh.p.size()];
            for (int i = 0; i < vertices.Length; ++i)
            {
                vertices[i] = new Vector3f(mesh.p[i].x, mesh.p[i].y, mesh.p[i].z);
            }
            int[] indices = new int[mesh.triIndices.size()];
            for (int i = 0; i < indices.Length; ++i)
            {
                indices[i] = mesh.triIndices[i];
            }
            SdfMeshSign meshSign = SdfMeshSign.Automatic;
            if (sign == "winding")
            {
                meshSign = SdfMeshSign.Winding;
            }
            else if (sign == "pseudonormal")
            {
                meshSign = SdfMeshSign.Pseudonormal;
            }
            else if (sign != "auto")
            {
                pbrt.ErrorExit(filename + ": the mesh sign must be \"auto\", \"winding\" or \"pseudonormal\".");
            }
            return FromTriangles(vertices, indices, resolution, padding, meshSign);
        }

        public static SdfNode FromTriangles(Vector3f[] vertices, int[] indices, int resolution, Float padding, SdfMeshSign sign)
        {
            SdfMeshDistance exact = new SdfMeshDistance(vertices, indices, sign);
            if (resolution <= 0)
            {
                return exact;
            }
            exact.VertexBounds(out Vector3f lower, out Vector3f upper);
            Float side = std.max(upper.x - lower.x, std.max(upper.y - lower.y, upper.z - lower.z));
            Float pad = padding * side;
            lower = new Vector3f(lower.x - pad, lower.y - pad, lower.z - pad);
            upper = new Vector3f(upper.x + pad, upper.y + pad, upper.z + pad);
            Float longest = std.max(upper.x - lower.x, std.max(upper.y - lower.y, upper.z - lower.z));
            int rx = std.max(2, (int)std.ceil(resolution * (upper.x - lower.x) / longest));
            int ry = std.max(2, (int)std.ceil(resolution * (upper.y - lower.y) / longest));
            int rz = std.max(2, (int)std.ceil(resolution * (upper.z - lower.z) / longest));
            return SdfGrid.Bake(exact, lower, upper, rx, ry, rz, true);
        }
    }

}  // namespace pbrt
