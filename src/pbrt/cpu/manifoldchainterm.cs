// (not in pbrt-v4) manifoldchainterm.cs
//
// The geometric term of a solved chain of specular vertices from the derivatives of its surfaces, in double precision.
//
// The term divides by the determinant of the Jacobian of the constraints. The Jacobian of the solver (ChainJacobian) is made of one-sided
// differences of points traced in single precision; its error is some thousandths of each entry, and an error of the determinant, of either sign,
// makes the mean of 1 / determinant too large: the estimate of a chain was too bright on the average (4.5% over the chains through a glass slab of
// triangles with normals at their corners, far more next to a caustic, where the determinant is small). Here every vertex is its surface to the
// first order (the point p + a dpdu + b dpdv, the unit normal along n + a dndu + b dndv), which is all that the first derivatives of the
// constraints depend on, and the Jacobian is made of central differences of that in double precision. It needs the derivatives of the unit
// normal: the shapes that have them say so (SurfaceInteraction.Shading.differentialsExact). A chain with a vertex on another shape has its
// moved vertices traced back on the surface instead, with central differences of a larger step, in double precision but for the traced points.

using System;

namespace pbrt
{
    public static unsafe partial class ManifoldSolver
    {
        // A vertex to the first order, moved by (a, b) along its two tangents: the point and the two tangents of the constraint (across its normal)
        static void LocalVertex(ManifoldVertex v, double a, double b, out Vector3<double> p, out Vector3<double> s, out Vector3<double> t)
        {
            Vector3<double> du = new Vector3<double>(v.dpdu), dv = new Vector3<double>(v.dpdv);
            p = new Vector3<double>(v.p) + du * a + dv * b;
            Vector3<double> n = Normalize(new Vector3<double>(v.n) + new Vector3<double>(v.dndu) * a + new Vector3<double>(v.dndv) * b);
            // (as Orthonormalize)
            s = du - n * Dot(n, du);
            if (Dot(s, s) < 1e-12)
            {
                s = du;
            }
            s = Normalize(s);
            t = Cross(n, s);
            if (Dot(t, dv) < 0)
            {
                t = t * -1.0;
            }
        }

        // The vertex moved by (a, b) along its two tangents. Without a tracer: its surface to the first order (LocalVertex). With one: the point
        // traced back on the surface (for the shapes whose derivatives are not those of the surface), with the tangents of the constraint that the
        // unmoved vertex has, turned across the normal there (the constraint is then a smooth function of the place, whatever the
        // parameterization of the surface does between the two points)
        static bool MovedVertex(ManifoldTracer tracer, Float time, ManifoldChainVertex vertex, Vector3<double> baseS, Vector3<double> baseT, double a, double b,
                                Vector3<double>* p, Vector3<double>* s, Vector3<double>* t)
        {
            if (tracer == null)
            {
                LocalVertex(vertex.v, a, b, out *p, out *s, out *t);
                return true;
            }
            *p = new Vector3<double>(vertex.v.p);
            *s = baseS;
            *t = baseT;
            Point3f moved = vertex.v.p + (Float)a * vertex.v.dpdu + (Float)b * vertex.v.dpdv;
            Float gap = (Float)(0.5 * (std.abs(a) + std.abs(b)));
            if (!Reproject(tracer, moved, vertex.v.gn, gap, time, out SurfaceInteraction intr, out BSDF bsdf))
            {
                return false;
            }
            *p = new Vector3<double>(intr.p());
            Vector3<double> n = Normalize(new Vector3<double>(intr.shading.n));
            if (Dot(n, new Vector3<double>(vertex.v.n)) < 0)
            {
                n = n * -1.0;
            }
            *s = baseS - n * Dot(n, baseS);
            if (Dot(*s, *s) < 1e-12)
            {
                return false;
            }
            *s = Normalize(*s);
            *t = Cross(n, *s);
            if (Dot(*t, baseT) < 0)
            {
                *t = *t * -1.0;
            }
            return true;
        }

        // The constraint of a vertex (ChainResidual): the two components across the normal of the half vector of its two segments
        static bool LocalResidual(Vector3<double> pPrev, Vector3<double> pNext, bool hasDirNext, Vector3<double> dirNext, Vector3<double> p, Vector3<double> s, Vector3<double> t,
                                  Vector3<double> gn, double etaVertex, double* cx, double* cy)
        {
            *cx = 0;
            *cy = 0;
            Vector3<double> wi = pPrev - p;
            double r0 = Length(wi);
            if (r0 < 1e-4)
            {
                return false;
            }
            wi = wi * (1 / r0);
            Vector3<double> wo;
            if (hasDirNext)
            {
                wo = dirNext;
            }
            else
            {
                wo = pNext - p;
                double r1 = Length(wo);
                if (r1 < 1e-4)
                {
                    return false;
                }
                wo = wo * (1 / r1);
            }
            double eta = etaVertex;
            if (Dot(wi, gn) < 0)
            {
                eta = 1 / eta;
            }
            Vector3<double> h = wi + wo * eta;
            if (eta != 1)
            {
                h = h * -1.0;
            }
            double l = Length(h);
            if (l < 1e-5)
            {
                return false;
            }
            h = h * (1 / l);
            *cx = Dot(s, h);
            *cy = Dot(t, h);
            return true;
        }

        // 2 by 2 matrices as (a11, a12, a21, a22)
        static double[] Multiply2(double[] a, double[] b)
        {
            return new double[] { a[0] * b[0] + a[1] * b[2], a[0] * b[1] + a[1] * b[3], a[2] * b[0] + a[3] * b[2], a[2] * b[1] + a[3] * b[3] };
        }

        static double[] Subtract2(double[] a, double[] b)
        {
            return new double[] { a[0] - b[0], a[1] - b[1], a[2] - b[2], a[3] - b[3] };
        }

        static bool Invert2(double[] a, out double[] inverse)
        {
            double determinant = a[0] * a[3] - a[1] * a[2];
            inverse = null;
            if (determinant == 0 || double.IsNaN(determinant))
            {
                return false;
            }
            double scale = 1 / determinant;
            inverse = new double[] { a[3] * scale, -a[1] * scale, -a[2] * scale, a[0] * scale };
            return true;
        }

        // dw0/dx1 |det(dx_1/dy)|, as ChainGeometricTerm: y is the end of the chain (the point of the light across the direction to it, or the
        // direction of a distant light)
        // `tracer`: null for the chains whose vertices all have the derivatives of their surfaces; otherwise the moved vertices are traced, with a step
        // large enough for the single precision of the traced points (central differences: the error of the step is of its square)
        static bool ChainGeometricTermExact(ManifoldTracer tracer, Float time, Point3f x0p, ManifoldEndpoint ep, ManifoldChainVertex[] chain, int n,
                                            out Float geometricTerm, out string failWhy)
        {
            geometricTerm = 0;
            failWhy = "geo-exact-constraint";
            Vector3<double>[] points = new Vector3<double>[n + 2];
            points[0] = new Vector3<double>(x0p);
            for (int i = 0; i < n; ++i)
            {
                points[i + 1] = new Vector3<double>(chain[i].v.p);
            }
            points[n + 1] = new Vector3<double>(ep.pos);
            Vector3<double> endDirection = new Vector3<double>(ep.dir);
            Vector3<double>[] tangentS = new Vector3<double>[n];
            Vector3<double>[] tangentT = new Vector3<double>[n];
            for (int i = 0; i < n; ++i)
            {
                LocalVertex(chain[i].v, 0, 0, out Vector3<double> p, out tangentS[i], out tangentT[i]);
            }
            // The blocks of the Jacobian: the constraint of the vertex j by the place of the vertices j - 1, j and j + 1
            double[][] previous = new double[n][];
            double[][] current = new double[n][];
            double[][] next = new double[n][];
            for (int i = 0; i < n; ++i)
            {
                previous[i] = new double[4];
                current[i] = new double[4];
                next[i] = new double[4];
            }
            for (int i = 0; i < n; ++i)
            {
                double step = (tracer == null ? 1e-5 : 3e-4) * std.max(1e-3, std.min(Length(points[i] - points[i + 1]), ep.isDir && i == n - 1 ? double.MaxValue : Length(points[i + 2] - points[i + 1])));
                for (int k = 0; k < 2; ++k)
                {
                    Vector3<double> tMinus;
                    Vector3<double> sMinus;
                    Vector3<double> pMinus;
                    Vector3<double> tPlus;
                    Vector3<double> sPlus;
                    Vector3<double> pPlus;
                    if (!MovedVertex(tracer, time, chain[i], tangentS[i], tangentT[i], k == 0 ? step : 0, k == 0 ? 0 : step, &pPlus,
                                     &sPlus, &tPlus) ||
                        !MovedVertex(tracer, time, chain[i], tangentS[i], tangentT[i], k == 0 ? -step : 0, k == 0 ? 0 : -step, &pMinus,
                                     &sMinus, &tMinus))
                    {
                        failWhy = "geo-traced-vertex";
                        return false;
                    }
                    for (int j = i - 1; j <= i + 1; ++j)
                    {
                        if (j < 0 || j >= n)
                        {
                            continue;
                        }
                        bool hasDirNext = ep.isDir && j == n - 1;
                        Vector3<double> gn = new Vector3<double>(chain[j].v.gn);
                        double xPlus, yPlus, xMinus, yMinus;
                        bool ok;
                        if (j == i)
                        {
                            ok = LocalResidual(points[j], points[j + 2], hasDirNext, endDirection, pPlus, sPlus, tPlus, gn, chain[j].etaVertex, &xPlus, &yPlus);
                            ok = LocalResidual(points[j], points[j + 2], hasDirNext, endDirection, pMinus, sMinus, tMinus, gn, chain[j].etaVertex, &xMinus,
                                               &yMinus) && ok;
                        }
                        else if (j == i - 1)
                        {
                            // (the moved vertex is the next one of the vertex j)
                            ok = LocalResidual(points[j], pPlus, false, endDirection, points[j + 1], tangentS[j], tangentT[j], gn, chain[j].etaVertex, &xPlus,
                                               &yPlus);
                            ok = LocalResidual(points[j], pMinus, false, endDirection, points[j + 1], tangentS[j], tangentT[j], gn, chain[j].etaVertex, &xMinus,
                                               &yMinus) && ok;
                        }
                        else
                        {
                            ok = LocalResidual(pPlus, points[j + 2], hasDirNext, endDirection, points[j + 1], tangentS[j], tangentT[j], gn, chain[j].etaVertex,
                                               &xPlus, &yPlus);
                            ok = LocalResidual(pMinus, points[j + 2], hasDirNext, endDirection, points[j + 1], tangentS[j], tangentT[j], gn, chain[j].etaVertex,
                                               &xMinus, &yMinus) && ok;
                        }
                        if (!ok)
                        {
                            return false;
                        }
                        double[] block = j == i ? current[j] : j == i - 1 ? next[j] : previous[j];
                        block[k] = (xPlus - xMinus) / (2 * step);
                        block[2 + k] = (yPlus - yMinus) / (2 * step);
                    }
                }
            }
            // The constraint of the last vertex by the end of the chain
            int last = n - 1;
            Vector3<double> toEnd = ep.isDir ? endDirection : Normalize(points[n + 1] - points[n]);
            Vector3<double> other = std.abs(toEnd.x) < 0.6 ? new Vector3<double>(1, 0, 0) : new Vector3<double>(0, 1, 0);
            Vector3<double> axisA = Normalize(Cross(toEnd, other));
            Vector3<double> axisB = Cross(toEnd, axisA);
            double endStep = ep.isDir ? 1e-5 : 1e-5 * std.max(1e-3, Length(points[n + 1] - points[n]));
            double[] endJacobian = new double[4];
            Vector3<double> lastNormal = new Vector3<double>(chain[last].v.gn);
            for (int k = 0; k < 2; ++k)
            {
                Vector3<double> axis = k == 0 ? axisA : axisB;
                double xPlus, yPlus, xMinus, yMinus;
                bool ok;
                if (ep.isDir)
                {
                    ok = LocalResidual(points[last], points[n + 1], true, Normalize(endDirection + axis * endStep), points[n], tangentS[last], tangentT[last],
                                       lastNormal, chain[last].etaVertex, &xPlus, &yPlus);
                    ok = LocalResidual(points[last], points[n + 1], true, Normalize(endDirection - axis * endStep), points[n], tangentS[last], tangentT[last],
                                       lastNormal, chain[last].etaVertex, &xMinus, &yMinus) && ok;
                }
                else
                {
                    ok = LocalResidual(points[last], points[n + 1] + axis * endStep, false, endDirection, points[n], tangentS[last], tangentT[last], lastNormal,
                                       chain[last].etaVertex, &xPlus, &yPlus);
                    ok = LocalResidual(points[last], points[n + 1] - axis * endStep, false, endDirection, points[n], tangentS[last], tangentT[last], lastNormal,
                                       chain[last].etaVertex, &xMinus, &yMinus) && ok;
                }
                if (!ok)
                {
                    return false;
                }
                endJacobian[k] = (xPlus - xMinus) / (2 * endStep);
                endJacobian[2 + k] = (yPlus - yMinus) / (2 * endStep);
            }
            // The first block of the last column of the inverse of the Jacobian (the elimination of the blocks, TridiagonalSolveMatrixRhs)
            failWhy = "geo-exact-singular";
            double[][] pivot = new double[n][];
            double[][] factor = new double[n][];
            double[][] right = new double[n][];
            for (int i = 0; i < n; ++i)
            {
                right[i] = new double[4];
            }
            right[last] = new double[] { 1, 0, 0, 1 };
            pivot[0] = current[0];
            for (int i = 1; i < n; ++i)
            {
                if (!Invert2(pivot[i - 1], out double[] inversePrevious))
                {
                    return false;
                }
                factor[i] = Multiply2(previous[i], inversePrevious);
                pivot[i] = Subtract2(current[i], Multiply2(factor[i], next[i - 1]));
                right[i] = Subtract2(right[i], Multiply2(factor[i], right[i - 1]));
            }
            if (!Invert2(pivot[last], out double[] inverseLast))
            {
                return false;
            }
            double[] solution = Multiply2(inverseLast, right[last]);
            for (int i = n - 2; i >= 0; --i)
            {
                if (!Invert2(pivot[i], out double[] inversePivot))
                {
                    return false;
                }
                solution = Multiply2(inversePivot, Subtract2(right[i], Multiply2(next[i], solution)));
            }
            double[] firstByEnd = Multiply2(solution, endJacobian);
            double determinant = firstByEnd[0] * firstByEnd[3] - firstByEnd[1] * firstByEnd[2];
            Vector3<double> d01 = points[0] - points[1];
            double r01 = Length(d01);
            failWhy = "r01sq";
            if (r01 * r01 < 1e-6)
            {
                return false;
            }
            double term = std.abs(Dot(d01, new Vector3<double>(chain[0].v.gn))) / (r01 * r01 * r01) * std.abs(determinant);
            geometricTerm = (Float)term;
            failWhy = "geo-term";
            return term > 0 && !double.IsNaN(term) && !double.IsInfinity(term) && !Float.IsInfinity(geometricTerm);
        }
    }
}
