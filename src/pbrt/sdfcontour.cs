// (not in pbrt-v4) sdfcontour.cs
//
// Outlines in the plane for the signed distance fields of sdf.cs: closed contours made of straight segments, arcs of circles and
// quadratic Bezier curves, with the exact signed distance to them (negative inside), and the two ways of making a solid from one,
// after Inigo Quilez ("2D distance functions", and the extrusion and revolution of "distance functions"):
//
//   extrude(shape, halfHeight)   the prism over the outline in the plane z = 0, from -halfHeight to halfHeight along z
//   revolve(shape [, offset])    the outline, moved by the offset along x, turned about the y axis (a ring; the outline has
//                                to stay on the side x >= 0 after the offset for the distance to be exact)
//   lathe(shape)                 the solid of revolution of a profile: an open path that starts and ends on the y axis
//
// The distance to a contour is the distance to the closest of its pieces, and the sign comes from counting the pieces that a ray
// toward +x crosses, so a contour may be concave and may have holes (a second closed path inside the first), and the distance is
// exact on both sides of the outline. That carries over to the prism and, for an outline on one side of the axis, to the ring.
//
// The outlines: path("M x y L x y A x y bulge Q cx cy x y Z ...") with the commands of a drawing: M starts a path at a point, L
// draws a segment to a point, A an arc to a point with the bulge of a CAD polyline (the tangent of a quarter of the angle that
// the arc turns through, positive to the left, 1 for a half circle), Q a quadratic Bezier with its control point, Z closes the
// path. And by name: circle(r)  rect(hx, hy [, rounding])  polygon(x0, y0, x1, y1, ...)  ngon(sides, apothem)  octagon(apothem)
// cross(arm, halfWidth)  pie(halfAngle, r)  arc(halfAngle, r, halfWidth)  horseshoe(halfAngle, r, length, halfWidth)
// vesica(r, d), all about the origin and, where there is an opening, about the +y axis; angles in degrees. translate2(shape, x, y),
// rotate2(shape, degrees) and offset2(shape, d) move, turn and grow an outline. An outline on its own is the prism without ends.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq.Expressions;

namespace pbrt
{

    // SdfContour Definition
    public sealed class SdfContour
    {
        private enum PieceKind
        {
            Line,
            Arc,
            Curve
        }

        // A piece of the outline. A line goes from a to b; an arc is about the center c (stored in `c`) with a radius, a start angle
        // and a signed sweep; a curve is the quadratic Bezier from a to b with the control point c.
        private struct Piece
        {
            public PieceKind kind;
            public Float ax, ay, bx, by, cx, cy;
            public Float radius, start, sweep;
        }

        // A part of a piece along which y only rises or only falls, from (x0, y0) to (x1, y1): what the ray toward +x is tested
        // against. t0 and t1 are the angles of an arc or the parameters of a curve.
        private struct Span
        {
            public int piece;
            public Float t0, t1, y0, y1;
        }

        // SdfContour Public Methods
        public void MoveTo(Float x, Float y)
        {
            startX = x;
            startY = y;
            currentX = x;
            currentY = y;
            open = false;
            if (pieces.Count == 0)
            {
                firstX = x;
                firstY = y;
            }
            ++paths;
        }

        public void LineTo(Float x, Float y)
        {
            if (x != currentX || y != currentY)
            {
                Piece piece = new Piece();
                piece.kind = PieceKind.Line;
                piece.ax = currentX;
                piece.ay = currentY;
                piece.bx = x;
                piece.by = y;
                Add(piece);
            }
            currentX = x;
            currentY = y;
            open = true;
        }

        // An arc to (x, y) that turns through 4 atan(bulge), to the left for a positive bulge
        public void ArcTo(Float x, Float y, Float bulge)
        {
            Float dx = x - currentX, dy = y - currentY, chord = std.sqrt(dx * dx + dy * dy);
            if (bulge == 0 || chord == 0)
            {
                LineTo(x, y);
                return;
            }
            // The center is off the middle of the chord, to its left for a positive bulge below 1
            Float off = chord * (1 - bulge * bulge) / (4 * bulge);
            Piece piece = new Piece();
            piece.kind = PieceKind.Arc;
            piece.ax = currentX;
            piece.ay = currentY;
            piece.bx = x;
            piece.by = y;
            piece.cx = 0.5f * (currentX + x) - dy / chord * off;
            piece.cy = 0.5f * (currentY + y) + dx / chord * off;
            piece.radius = chord * (1 + bulge * bulge) / (4 * std.abs(bulge));
            piece.start = std.atan2(currentY - piece.cy, currentX - piece.cx);
            piece.sweep = 4 * std.atan(bulge);
            Add(piece);
            currentX = x;
            currentY = y;
            open = true;
        }

        public void CurveTo(Float controlX, Float controlY, Float x, Float y)
        {
            // A control point on the chord makes a segment
            Float bx = currentX - 2 * controlX + x, by = currentY - 2 * controlY + y;
            Float size = std.abs(x - currentX) + std.abs(y - currentY) + std.abs(controlX - currentX) + std.abs(controlY - currentY);
            if (bx * bx + by * by <= 1e-24f * size * size)
            {
                LineTo(x, y);
                return;
            }
            Piece piece = new Piece();
            piece.kind = PieceKind.Curve;
            piece.ax = currentX;
            piece.ay = currentY;
            piece.bx = x;
            piece.by = y;
            piece.cx = controlX;
            piece.cy = controlY;
            Add(piece);
            currentX = x;
            currentY = y;
            open = true;
        }

        public void Close()
        {
            LineTo(startX, startY);
            open = false;
        }

        // Whether every path of the outline is closed
        public bool IsClosed()
        {
            return pieces.Count > 0 && !open && unclosed == 0;
        }

        // Marks the end of the commands: a path that was left open is counted
        public void Finish()
        {
            if (open && (currentX != startX || currentY != startY))
            {
                ++unclosed;
            }
            open = false;
        }

        // The outline of a profile and its mirror image in the y axis, for a solid of revolution: the profile has to be one open
        // path from the axis to the axis. null if it is not.
        public SdfContour Mirrored()
        {
            if (paths != 1 || pieces.Count == 0 || std.abs(firstX) > 1e-5f || std.abs(currentX) > 1e-5f)
            {
                return null;
            }
            SdfContour result = new SdfContour();
            result.MoveTo(0, firstY);
            foreach (Piece piece in pieces)
            {
                result.Append(piece, false);
            }
            for (int i = pieces.Count - 1; i >= 0; --i)
            {
                result.Append(pieces[i], true);
            }
            result.Close();
            result.Finish();
            result.offset = offset;
            return result;
        }

        // Draws a piece from the current point; mirrored draws its image in the y axis, backward
        private void Append(Piece piece, bool mirrored)
        {
            Float bulge = piece.kind == PieceKind.Arc ? std.tan(0.25f * piece.sweep) : 0;
            if (!mirrored)
            {
                if (piece.kind == PieceKind.Line) LineTo(piece.bx, piece.by);
                else if (piece.kind == PieceKind.Arc) ArcTo(piece.bx, piece.by, bulge);
                else CurveTo(piece.cx, piece.cy, piece.bx, piece.by);
                return;
            }
            // The image runs from the image of b to the image of a; a mirror turns left into right and running it backward turns
            // it back, so the bulge keeps its sign
            if (piece.kind == PieceKind.Line) LineTo(-piece.ax, piece.ay);
            else if (piece.kind == PieceKind.Arc) ArcTo(-piece.ax, piece.ay, bulge);
            else CurveTo(-piece.cx, piece.cy, -piece.ax, piece.ay);
        }

        // The outline turned by the angle (radians) about the origin and then moved by (tx, ty)
        public SdfContour Transformed(Float angle, Float tx, Float ty)
        {
            Float c = std.cos(angle), s = std.sin(angle);
            SdfContour result = new SdfContour();
            Float lastX = Float.NaN, lastY = Float.NaN;
            foreach (Piece piece in pieces)
            {
                Float ax = c * piece.ax - s * piece.ay + tx, ay = s * piece.ax + c * piece.ay + ty;
                Float bx = c * piece.bx - s * piece.by + tx, by = s * piece.bx + c * piece.by + ty;
                if (piece.ax != lastX || piece.ay != lastY)
                {
                    result.Finish();
                    result.MoveTo(ax, ay);
                }
                if (piece.kind == PieceKind.Line) result.LineTo(bx, by);
                else if (piece.kind == PieceKind.Arc) result.ArcTo(bx, by, std.tan(0.25f * piece.sweep));
                else result.CurveTo(c * piece.cx - s * piece.cy + tx, s * piece.cx + c * piece.cy + ty, bx, by);
                lastX = piece.bx;
                lastY = piece.by;
            }
            result.open = false;
            result.unclosed = unclosed;
            result.offset = offset;
            return result;
        }

        // The outline grown by the distance d (shrunk by a negative one)
        public SdfContour Grown(Float d)
        {
            SdfContour result = Transformed(0, 0, 0);
            result.offset = offset + d;
            return result;
        }

        // The offset moves the outline outward: the distance is then exact on the side that the outline moved toward
        public bool IsExactOutside()
        {
            return offset >= 0;
        }

        public bool IsExactInside()
        {
            return offset <= 0;
        }

        // The box of the outline
        public void Bounds(out Float lowerX, out Float lowerY, out Float upperX, out Float upperY)
        {
            lowerX = minX - std.max(offset, 0);
            lowerY = minY - std.max(offset, 0);
            upperX = maxX + std.max(offset, 0);
            upperY = maxY + std.max(offset, 0);
        }

        // The signed distance of (px, py) to the outline, negative inside, and its gradient
        public Float Distance(Float px, Float py, out Float gx, out Float gy)
        {
            Float best = Float.PositiveInfinity, cx = 0, cy = 0;
            for (int i = 0; i < pieces.Count; ++i)
            {
                Closest(pieces[i], px, py, ref best, ref cx, ref cy);
            }
            bool inside = false;
            for (int i = 0; i < spans.Count; ++i)
            {
                Span span = spans[i];
                if ((span.y0 > py) != (span.y1 > py) && Crossing(pieces[span.piece], span, py) > px)
                {
                    inside = !inside;
                }
            }
            Float distance = std.sqrt(best);
            if (distance > 0)
            {
                Float sign = inside ? -1 : 1;
                gx = sign * (px - cx) / distance;
                gy = sign * (py - cy) / distance;
            }
            else
            {
                gx = 0;
                gy = 1;
            }
            return (inside ? -distance : distance) - offset;
        }

        // The fraction of the length of the outline (its pieces in the order they were added) at the point of it nearest to (px, py),
        // from 0 to 1: the native coordinate along an outline
        public Float ArcFraction(Float px, Float py)
        {
            Float[] lengths = cumulative;
            if (lengths == null)
            {
                Float[] built = new Float[pieces.Count + 1];
                for (int i = 0; i < pieces.Count; ++i)
                {
                    built[i + 1] = built[i] + PieceLength(pieces[i]);
                }
                cumulative = lengths = built;
            }
            Float total = lengths[pieces.Count];
            if (!(total > 0))
            {
                return 0;
            }
            Float best = Float.PositiveInfinity, cx = 0, cy = 0;
            int nearest = 0;
            for (int i = 0; i < pieces.Count; ++i)
            {
                Float before = best;
                Closest(pieces[i], px, py, ref best, ref cx, ref cy);
                nearest = best < before ? i : nearest;
            }
            Piece piece = pieces[nearest];
            Float along;
            if (piece.kind == PieceKind.Line)
            {
                along = std.sqrt((cx - piece.ax) * (cx - piece.ax) + (cy - piece.ay) * (cy - piece.ay));
            }
            else if (piece.kind == PieceKind.Arc)
            {
                Float turn = std.atan2(cy - piece.cy, cx - piece.cx) - piece.start;
                turn -= 2 * Pi * std.floor(turn / (2 * Pi));
                if (piece.sweep < 0 && turn > 0)
                {
                    turn -= 2 * Pi;
                }
                along = std.min(std.abs(turn), std.abs(piece.sweep)) * std.abs(piece.radius);
            }
            else
            {
                // The length of the curve up to the sample of it that the point is nearest to
                const int Steps = 64;
                Float previousX = piece.ax, previousY = piece.ay, run = 0, nearestRun = 0, nearestGap = Float.PositiveInfinity;
                for (int i = 1; i <= Steps; ++i)
                {
                    Float t = (Float)i / Steps;
                    Float x = (1 - t) * (1 - t) * piece.ax + 2 * t * (1 - t) * piece.cx + t * t * piece.bx;
                    Float y = (1 - t) * (1 - t) * piece.ay + 2 * t * (1 - t) * piece.cy + t * t * piece.by;
                    run += std.sqrt((x - previousX) * (x - previousX) + (y - previousY) * (y - previousY));
                    Float gap = (x - cx) * (x - cx) + (y - cy) * (y - cy);
                    if (gap < nearestGap)
                    {
                        nearestGap = gap;
                        nearestRun = run;
                    }
                    previousX = x;
                    previousY = y;
                }
                along = nearestRun;
            }
            return std.min(std.max((lengths[nearest] + along) / total, 0), 1);
        }

        private static Float PieceLength(Piece piece)
        {
            if (piece.kind == PieceKind.Line)
            {
                return std.sqrt((piece.bx - piece.ax) * (piece.bx - piece.ax) + (piece.by - piece.ay) * (piece.by - piece.ay));
            }
            if (piece.kind == PieceKind.Arc)
            {
                return std.abs(piece.radius * piece.sweep);
            }
            Float length = 0, previousX = piece.ax, previousY = piece.ay;
            for (int i = 1; i <= 64; ++i)
            {
                Float t = i / 64.0f;
                Float x = (1 - t) * (1 - t) * piece.ax + 2 * t * (1 - t) * piece.cx + t * t * piece.bx;
                Float y = (1 - t) * (1 - t) * piece.ay + 2 * t * (1 - t) * piece.cy + t * t * piece.by;
                length += std.sqrt((x - previousX) * (x - previousX) + (y - previousY) * (y - previousY));
                previousX = x;
                previousY = y;
            }
            return length;
        }

        public Float Distance(Float px, Float py)
        {
            return Distance(px, py, out Float gx, out Float gy);
        }

        // The distance of the point as a compiled value, written piece by piece as Distance is: the least squared distance of the
        // pieces, then the sign from the crossings of a ray toward +x. null for an outline of more pieces than MaximumCompiledPieces.
        public const int MaximumCompiledPieces = 32;

        public SdfScalar CompiledDistance(SdfScalar px, SdfScalar py)
        {
            if (pieces.Count > MaximumCompiledPieces)
            {
                return default;
            }
            SdfCompileContext context = px.context;
            SdfScalar best = SdfScalar.Of(context, Float.PositiveInfinity);
            for (int i = 0; i < pieces.Count; ++i)
            {
                best = best.Min(CompiledClosest(pieces[i], px, py));
            }
            SdfCondition inside = new SdfCondition(Expression.Constant(false));
            for (int i = 0; i < spans.Count; ++i)
            {
                Span span = spans[i];
                SdfCondition straddles = new SdfCondition(Expression.NotEqual(Expression.GreaterThan(context.Constant(span.y0), py.expression),
                                                                               Expression.GreaterThan(context.Constant(span.y1), py.expression)));
                SdfScalar crossing = CompiledCrossing(pieces[span.piece], span, py);
                SdfCondition toggles = straddles & crossing.Gt(px);
                inside = inside ^ toggles;
            }
            SdfScalar distance = best.Sqrt();
            return SdfScalar.Select(inside, -distance, distance) - offset;
        }

        private static SdfScalar CompiledCrossing(Piece piece, Span span, SdfScalar py)
        {
            if (piece.kind == PieceKind.Line)
            {
                return piece.ax + (py - piece.ay) * (piece.bx - piece.ax) / (piece.by - piece.ay);
            }
            if (piece.kind == PieceKind.Arc)
            {
                SdfScalar dy = py - piece.cy;
                SdfScalar across = (piece.radius * piece.radius - dy * dy).Max(0).Sqrt();
                return std.cos(0.5f * (span.t0 + span.t1)) > 0 ? piece.cx + across : piece.cx - across;
            }
            Float qa = piece.ay - 2 * piece.cy + piece.by, qb = 2 * (piece.cy - piece.ay);
            SdfScalar qc = piece.ay - py;
            SdfScalar linear = -qc / qb;
            SdfScalar root = (qb * qb - 4 * qa * qc).Max(0).Sqrt();
            SdfScalar q = -0.5f * (qb + (qb < 0 ? -root : root));
            SdfScalar first = q / qa;
            SdfScalar second = SdfScalar.Select(q.Gt(0) | q.Lt(0), qc / q, first);
            Float middle = 0.5f * (span.t0 + span.t1);
            SdfScalar quadratic = SdfScalar.Select((first - middle).Abs().Le((second - middle).Abs()), first, second);
            SdfScalar t = SdfScalar.Select(((qc.Abs() + std.abs(qb)) * 1e-6f).Gt(std.abs(qa)), linear, quadratic);
            t = t.Max(span.t0).Min(span.t1);
            SdfScalar u = 1 - t;
            return u * u * piece.ax + 2 * t * u * piece.cx + t * t * piece.bx;
        }

        private static SdfScalar SquaredFrom(Float x, Float y, SdfScalar px, SdfScalar py)
        {
            SdfScalar dx = px - x, dy = py - y;
            return dx * dx + dy * dy;
        }

        private static SdfScalar CompiledClosest(Piece piece, SdfScalar px, SdfScalar py)
        {
            if (piece.kind == PieceKind.Line)
            {
                Float ex = piece.bx - piece.ax, ey = piece.by - piece.ay;
                SdfScalar t = (((px - piece.ax) * ex + (py - piece.ay) * ey) / (ex * ex + ey * ey)).Max(0).Min(1);
                return SquaredFrom(0, 0, px - (piece.ax + ex * t), py - (piece.ay + ey * t));
            }
            if (piece.kind == PieceKind.Arc)
            {
                SdfScalar best = SquaredFrom(piece.ax, piece.ay, px, py).Min(SquaredFrom(piece.bx, piece.by, px, py));
                SdfScalar dx = px - piece.cx, dy = py - piece.cy, length = (dx * dx + dy * dy).Sqrt();
                SdfScalar turn = SdfScalar.Atan2(dy, dx) - piece.start;
                turn = turn - 2 * Pi * (turn / (2 * Pi)).Floor();
                if (piece.sweep < 0)
                {
                    turn = SdfScalar.Select(turn.Gt(0), turn - 2 * Pi, turn);
                }
                SdfScalar qx = piece.cx + piece.radius * dx / length, qy = piece.cy + piece.radius * dy / length;
                SdfScalar onArc = SquaredFrom(0, 0, px - qx, py - qy);
                return SdfScalar.Select(length.Gt(0) & turn.Abs().Le(std.abs(piece.sweep)), best.Min(onArc), best);
            }
            Float Ax = piece.cx - piece.ax, Ay = piece.cy - piece.ay;
            Float Bx = piece.ax - 2 * piece.cx + piece.bx, By = piece.ay - 2 * piece.cy + piece.by;
            SdfScalar Dx = piece.ax - px, Dy = piece.ay - py;
            Float bb = Bx * Bx + By * By;
            Float kx = (Ax * Bx + Ay * By) / bb;
            SdfScalar ky = (2 * (Ax * Ax + Ay * Ay) + Dx * Bx + Dy * By) / (3 * bb), kz = (Dx * Ax + Dy * Ay) / bb;
            SdfScalar p = ky - kx * kx, q = kx * (2 * kx * kx - 3 * ky) + kz;
            SdfScalar discriminant = q * q + 4 * p * p * p;
            SdfScalar root = discriminant.Max(0).Sqrt();
            SdfScalar s = (0.5f * (root - q)).Cbrt() + (0.5f * (-root - q)).Cbrt();
            SdfScalar single = CompiledCurvePoint(piece, s - kx, px, py);
            SdfScalar z = (-p).Max(0).Sqrt();
            SdfScalar angle = (-q / (2 * z * z * z)).Max(-1).Min(1).Acos();
            SdfScalar three = CompiledCurvePoint(piece, 2 * z * (angle / 3).Cos() - kx, px, py)
                                .Min(CompiledCurvePoint(piece, 2 * z * ((angle - 2 * Pi) / 3).Cos() - kx, px, py))
                                .Min(CompiledCurvePoint(piece, 2 * z * ((angle - 4 * Pi) / 3).Cos() - kx, px, py));
            SdfScalar roots = SdfScalar.Select(discriminant.Ge(0), single, three);
            return roots.Min(SquaredFrom(piece.ax, piece.ay, px, py)).Min(SquaredFrom(piece.bx, piece.by, px, py));
        }

        private static SdfScalar CompiledCurvePoint(Piece piece, SdfScalar t, SdfScalar px, SdfScalar py)
        {
            t = t.Max(0).Min(1);
            SdfScalar u = 1 - t;
            SdfScalar x = u * u * piece.ax + 2 * t * u * piece.cx + t * t * piece.bx;
            SdfScalar y = u * u * piece.ay + 2 * t * u * piece.cy + t * t * piece.by;
            return SquaredFrom(0, 0, px - x, py - y);
        }

        // SdfContour Private Methods
        private void Add(Piece piece)
        {
            int index = pieces.Count;
            pieces.Add(piece);
            Include(piece.ax, piece.ay);
            Include(piece.bx, piece.by);
            if (piece.kind == PieceKind.Line)
            {
                AddSpan(index, 0, 1, piece.ay, piece.by);
            }
            else if (piece.kind == PieceKind.Arc)
            {
                // Cut where the arc is level (at the top and the bottom of its circle), and widen the box by the four points of
                // the circle that the arc passes
                Float direction = piece.sweep > 0 ? 1 : -1, end = piece.start + piece.sweep, from = piece.start;
                Float fromY = piece.ay;
                for (int quarter = -8; quarter <= 8; ++quarter)
                {
                    Float angle = 0.5f * Pi * quarter;
                    if ((angle - piece.start) * direction <= 0 || (end - angle) * direction <= 0)
                    {
                        continue;
                    }
                    Include(piece.cx + piece.radius * std.cos(angle), piece.cy + piece.radius * std.sin(angle));
                }
                // The level points in the order that the arc meets them
                for (int step = -4; step <= 4; ++step)
                {
                    Float angle = 0.5f * Pi + Pi * direction * step;
                    if ((angle - from) * direction <= 0 || (end - angle) * direction <= 0)
                    {
                        continue;
                    }
                    Float level = piece.cy + piece.radius * std.sin(angle);
                    AddSpan(index, from, angle, fromY, level);
                    from = angle;
                    fromY = level;
                }
                AddSpan(index, from, end, fromY, piece.by);
            }
            else
            {
                Include(piece.cx, piece.cy);
                // Cut where the curve is level
                Float denominator = piece.ay - 2 * piece.cy + piece.by;
                Float level = denominator != 0 ? (piece.ay - piece.cy) / denominator : -1;
                if (level > 0 && level < 1)
                {
                    Float y = (1 - level) * (1 - level) * piece.ay + 2 * level * (1 - level) * piece.cy + level * level * piece.by;
                    AddSpan(index, 0, level, piece.ay, y);
                    AddSpan(index, level, 1, y, piece.by);
                }
                else
                {
                    AddSpan(index, 0, 1, piece.ay, piece.by);
                }
            }
        }

        private void AddSpan(int piece, Float t0, Float t1, Float y0, Float y1)
        {
            Span span = new Span();
            span.piece = piece;
            span.t0 = t0;
            span.t1 = t1;
            span.y0 = y0;
            span.y1 = y1;
            spans.Add(span);
        }

        private void Include(Float x, Float y)
        {
            minX = std.min(minX, x);
            minY = std.min(minY, y);
            maxX = std.max(maxX, x);
            maxY = std.max(maxY, y);
        }

        // The x at which a span is at the height y
        private static Float Crossing(Piece piece, Span span, Float y)
        {
            if (piece.kind == PieceKind.Line)
            {
                return piece.ax + (y - piece.ay) * (piece.bx - piece.ax) / (piece.by - piece.ay);
            }
            if (piece.kind == PieceKind.Arc)
            {
                // The span is on the right or on the left half of its circle
                Float dy = y - piece.cy, across = std.sqrt(std.max(piece.radius * piece.radius - dy * dy, 0));
                return piece.cx + (std.cos(0.5f * (span.t0 + span.t1)) > 0 ? across : -across);
            }
            // y(t) = (a - 2 c + b) t^2 + 2 (c - a) t + a, with one root in the span
            Float qa = piece.ay - 2 * piece.cy + piece.by, qb = 2 * (piece.cy - piece.ay), qc = piece.ay - y;
            Float t;
            if (std.abs(qa) < 1e-6f * (std.abs(qb) + std.abs(qc)))
            {
                t = -qc / qb;
            }
            else
            {
                Float root = std.sqrt(std.max(qb * qb - 4 * qa * qc, 0));
                // The stable pair of roots
                Float q = -0.5f * (qb + (qb < 0 ? -root : root));
                Float first = q / qa, second = q != 0 ? qc / q : first;
                Float middle = 0.5f * (span.t0 + span.t1);
                t = std.abs(first - middle) <= std.abs(second - middle) ? first : second;
            }
            t = std.min(std.max(t, span.t0), span.t1);
            return (1 - t) * (1 - t) * piece.ax + 2 * t * (1 - t) * piece.cx + t * t * piece.bx;
        }

        // The closest point of a piece to (px, py), kept if it is closer than the best so far (best is the squared distance)
        private static void Closest(Piece piece, Float px, Float py, ref Float best, ref Float cx, ref Float cy)
        {
            if (piece.kind == PieceKind.Line)
            {
                Float ex = piece.bx - piece.ax, ey = piece.by - piece.ay;
                Float t = std.min(std.max(((px - piece.ax) * ex + (py - piece.ay) * ey) / (ex * ex + ey * ey), 0), 1);
                Keep(piece.ax + ex * t, piece.ay + ey * t, px, py, ref best, ref cx, ref cy);
                return;
            }
            if (piece.kind == PieceKind.Arc)
            {
                // The point of the circle toward (px, py) if the arc passes it, and the two ends
                Keep(piece.ax, piece.ay, px, py, ref best, ref cx, ref cy);
                Keep(piece.bx, piece.by, px, py, ref best, ref cx, ref cy);
                Float dx = px - piece.cx, dy = py - piece.cy, length = std.sqrt(dx * dx + dy * dy);
                if (length > 0)
                {
                    Float turn = std.atan2(dy, dx) - piece.start;
                    // Into the range of the sweep: [0, 2 pi) for a positive one, (-2 pi, 0] for a negative one
                    turn -= 2 * Pi * std.floor(turn / (2 * Pi));
                    if (piece.sweep < 0 && turn > 0)
                    {
                        turn -= 2 * Pi;
                    }
                    if (std.abs(turn) <= std.abs(piece.sweep))
                    {
                        Keep(piece.cx + piece.radius * dx / length, piece.cy + piece.radius * dy / length, px, py, ref best, ref cx, ref cy);
                    }
                }
                return;
            }
            // The curve is a + 2 t A + t^2 B; the closest point is a root of B.B t^3 + 3 A.B t^2 + (2 A.A + D.B) t + D.A = 0 with
            // D = a - p, or an end
            Float Ax = piece.cx - piece.ax, Ay = piece.cy - piece.ay;
            Float Bx = piece.ax - 2 * piece.cx + piece.bx, By = piece.ay - 2 * piece.cy + piece.by;
            Float Dx = piece.ax - px, Dy = piece.ay - py;
            Float bb = Bx * Bx + By * By;
            Float kx = (Ax * Bx + Ay * By) / bb, ky = (2 * (Ax * Ax + Ay * Ay) + Dx * Bx + Dy * By) / (3 * bb), kz = (Dx * Ax + Dy * Ay) / bb;
            // With t = s - kx: s^3 + 3 p s + q = 0
            Float p = ky - kx * kx, q = kx * (2 * kx * kx - 3 * ky) + kz;
            Float discriminant = q * q + 4 * p * p * p;
            if (discriminant >= 0)
            {
                Float root = std.sqrt(discriminant);
                Float s = std.cbrt(0.5f * (root - q)) + std.cbrt(0.5f * (-root - q));
                KeepCurve(piece, s - kx, px, py, ref best, ref cx, ref cy);
            }
            else
            {
                Float z = std.sqrt(-p);
                Float angle = std.acos(std.min(std.max(-q / (2 * z * z * z), -1), 1));
                KeepCurve(piece, 2 * z * std.cos(angle / 3) - kx, px, py, ref best, ref cx, ref cy);
                KeepCurve(piece, 2 * z * std.cos((angle - 2 * Pi) / 3) - kx, px, py, ref best, ref cx, ref cy);
                KeepCurve(piece, 2 * z * std.cos((angle - 4 * Pi) / 3) - kx, px, py, ref best, ref cx, ref cy);
            }
            Keep(piece.ax, piece.ay, px, py, ref best, ref cx, ref cy);
            Keep(piece.bx, piece.by, px, py, ref best, ref cx, ref cy);
        }

        private static void KeepCurve(Piece piece, Float t, Float px, Float py, ref Float best, ref Float cx, ref Float cy)
        {
            t = std.min(std.max(t, 0), 1);
            Keep((1 - t) * (1 - t) * piece.ax + 2 * t * (1 - t) * piece.cx + t * t * piece.bx,
                 (1 - t) * (1 - t) * piece.ay + 2 * t * (1 - t) * piece.cy + t * t * piece.by, px, py, ref best, ref cx, ref cy);
        }

        private static void Keep(Float x, Float y, Float px, Float py, ref Float best, ref Float cx, ref Float cy)
        {
            Float distance = (px - x) * (px - x) + (py - y) * (py - y);
            if (distance < best)
            {
                best = distance;
                cx = x;
                cy = y;
            }
        }

        // SdfContour Private Members
        private readonly List<Piece> pieces = new List<Piece>();
        private Float[] cumulative;
        private readonly List<Span> spans = new List<Span>();
        private Float startX, startY, currentX, currentY, firstX, firstY, offset;
        private Float minX = Float.PositiveInfinity, minY = Float.PositiveInfinity;
        private Float maxX = Float.NegativeInfinity, maxY = Float.NegativeInfinity;
        private bool open;
        private int paths, unclosed;
    }

    // SdfShapes2D Definition: the outlines that have a name
    public static class SdfShapes2D
    {
        // The path of a drawing: M x y, L x y, A x y bulge, Q cx cy x y, Z. null with a message if it cannot be read.
        public static SdfContour Path(string text, out string error)
        {
            SdfContour contour = new SdfContour();
            string[] words = text.Split(new char[] { ' ', ',', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
            int position = 0;
            bool started = false;
            error = null;
            while (position < words.Length)
            {
                string command = words[position++];
                int count = command == "M" || command == "L" ? 2 : (command == "A" ? 3 : (command == "Q" ? 4 : (command == "Z" ? 0 : -1)));
                if (count < 0)
                {
                    error = "unknown path command \"" + command + "\"";
                    return null;
                }
                Float[] v = new Float[4];
                for (int i = 0; i < count; ++i)
                {
                    if (position >= words.Length || !Float.TryParse(words[position], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]))
                    {
                        error = "path command " + command + " takes " + count + " numbers";
                        return null;
                    }
                    ++position;
                }
                if (command != "M" && !started)
                {
                    error = "a path starts with M";
                    return null;
                }
                if (command == "M")
                {
                    contour.Finish();
                    contour.MoveTo(v[0], v[1]);
                    started = true;
                }
                else if (command == "L")
                {
                    contour.LineTo(v[0], v[1]);
                }
                else if (command == "A")
                {
                    contour.ArcTo(v[0], v[1], v[2]);
                }
                else if (command == "Q")
                {
                    contour.CurveTo(v[0], v[1], v[2], v[3]);
                }
                else
                {
                    contour.Close();
                }
            }
            contour.Finish();
            return contour;
        }

        public static SdfContour Circle(Float radius)
        {
            SdfContour contour = new SdfContour();
            contour.MoveTo(radius, 0);
            contour.ArcTo(-radius, 0, 1);
            contour.ArcTo(radius, 0, 1);
            contour.Finish();
            return contour;
        }

        public static SdfContour Rectangle(Float hx, Float hy, Float rounding)
        {
            SdfContour contour = new SdfContour();
            if (rounding <= 0)
            {
                contour.MoveTo(hx, -hy);
                contour.LineTo(hx, hy);
                contour.LineTo(-hx, hy);
                contour.LineTo(-hx, -hy);
                contour.Close();
            }
            else
            {
                // A quarter circle at each corner
                Float quarter = std.tan(Pi / 8), r = std.min(rounding, std.min(hx, hy));
                contour.MoveTo(hx, -hy + r);
                contour.LineTo(hx, hy - r);
                contour.ArcTo(hx - r, hy, quarter);
                contour.LineTo(-hx + r, hy);
                contour.ArcTo(-hx, hy - r, quarter);
                contour.LineTo(-hx, -hy + r);
                contour.ArcTo(-hx + r, -hy, quarter);
                contour.LineTo(hx - r, -hy);
                contour.ArcTo(hx, -hy + r, quarter);
            }
            contour.Finish();
            return contour;
        }

        // The polygon through the points (x0, y0, x1, y1, ...)
        public static SdfContour Polygon(Float[] coordinates)
        {
            SdfContour contour = new SdfContour();
            contour.MoveTo(coordinates[0], coordinates[1]);
            for (int i = 2; i + 1 < coordinates.Length; i += 2)
            {
                contour.LineTo(coordinates[i], coordinates[i + 1]);
            }
            contour.Close();
            contour.Finish();
            return contour;
        }

        // The regular polygon whose sides are at the distance apothem from the origin, with a side at the bottom
        public static SdfContour RegularPolygon(int sides, Float apothem)
        {
            Float radius = apothem / std.cos(Pi / sides);
            Float[] coordinates = new Float[2 * sides];
            for (int i = 0; i < sides; ++i)
            {
                Float angle = -0.5f * Pi + Pi / sides + 2 * Pi * i / sides;
                coordinates[2 * i] = radius * std.cos(angle);
                coordinates[2 * i + 1] = radius * std.sin(angle);
            }
            return Polygon(coordinates);
        }

        // A cross of two bars of the half length arm and the half width halfWidth
        public static SdfContour Cross(Float arm, Float halfWidth)
        {
            Float a = arm, w = halfWidth;
            return Polygon(new Float[] { a, -w, a, w, w, w, w, a, -w, a, -w, w, -a, w, -a, -w, -w, -w, -w, -a, w, -a, w, -w });
        }

        // The sector of a disc within the half angle (radians) of the +y axis
        public static SdfContour Pie(Float halfAngle, Float radius)
        {
            SdfContour contour = new SdfContour();
            contour.MoveTo(0, 0);
            contour.LineTo(radius * std.sin(halfAngle), radius * std.cos(halfAngle));
            contour.ArcTo(-radius * std.sin(halfAngle), radius * std.cos(halfAngle), std.tan(0.5f * halfAngle));
            contour.Close();
            contour.Finish();
            return contour;
        }

        // The part of a ring of the given radius and half width within the half angle (radians) of the +y axis, with round ends
        public static SdfContour Arc(Float halfAngle, Float radius, Float halfWidth)
        {
            Float s = std.sin(halfAngle), c = std.cos(halfAngle), outer = radius + halfWidth, inner = radius - halfWidth;
            Float bulge = std.tan(0.5f * halfAngle);
            SdfContour contour = new SdfContour();
            contour.MoveTo(outer * s, outer * c);
            contour.ArcTo(-outer * s, outer * c, bulge);
            contour.ArcTo(-inner * s, inner * c, 1);
            contour.ArcTo(inner * s, inner * c, -bulge);
            contour.ArcTo(outer * s, outer * c, 1);
            contour.Finish();
            return contour;
        }

        // The same part of a ring with flat ends, and a straight leg of the given length at each end
        public static SdfContour Horseshoe(Float halfAngle, Float radius, Float length, Float halfWidth)
        {
            Float s = std.sin(halfAngle), c = std.cos(halfAngle), outer = radius + halfWidth, inner = radius - halfWidth;
            Float bulge = std.tan(0.5f * halfAngle);
            SdfContour contour = new SdfContour();
            contour.MoveTo(outer * s, outer * c);
            contour.ArcTo(-outer * s, outer * c, bulge);
            // The left leg runs on along the tangent (-c, -s), the right one along (c, -s)
            contour.LineTo(-outer * s - length * c, outer * c - length * s);
            contour.LineTo(-inner * s - length * c, inner * c - length * s);
            contour.LineTo(-inner * s, inner * c);
            contour.ArcTo(inner * s, inner * c, -bulge);
            contour.LineTo(inner * s + length * c, inner * c - length * s);
            contour.LineTo(outer * s + length * c, outer * c - length * s);
            contour.Close();
            contour.Finish();
            return contour;
        }

        // The lens that two discs of the radius r share, their centers at the distance d to either side of the origin on x
        public static SdfContour Vesica(Float radius, Float d)
        {
            Float tip = std.sqrt(std.max(radius * radius - d * d, 0));
            // Each side turns through twice the angle of a tip as seen from the center of its disc
            Float bulge = std.tan(0.5f * std.atan2(tip, d));
            SdfContour contour = new SdfContour();
            contour.MoveTo(0, -tip);
            contour.ArcTo(0, tip, bulge);
            contour.ArcTo(0, -tip, bulge);
            contour.Finish();
            return contour;
        }
    }

    // SdfOutlineNode Definition: an outline as a field, the prism over it without ends along z
    public sealed class SdfOutlineNode : SdfNode
    {
        public override bool NativeUv(Vector3f p, out Float u, out Float v)
        {
            u = contour.ArcFraction(p.x, p.y);
            v = p.z;
            return true;
        }

        public SdfOutlineNode(SdfContour contour)
        {
            this.contour = contour;
        }

        public SdfContour Contour()
        {
            return contour;
        }

        public override bool IsExactOutside()
        {
            return contour.IsExactOutside();
        }

        public override bool IsExactInside()
        {
            return contour.IsExactInside();
        }

        public override Vector3f AnalyticGradient(Vector3f p, Float h)
        {
            contour.Distance(p.x, p.y, out Float gx, out Float gy);
            return new Vector3f(gx, gy, 0);
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            SdfScalar px = new SdfScalar(context, x), py = new SdfScalar(context, y), pz = new SdfScalar(context, z);
            SdfScalar distance = contour.CompiledDistance(px, py);
            return distance.IsValid ? distance.expression : null;
        }

        public override Float Evaluate(Vector3f p)
        {
            return contour.Distance(p.x, p.y);
        }

        private readonly SdfContour contour;
    }

    // SdfExtrude Definition: the prism over an outline from -halfHeight to halfHeight along z
    public sealed class SdfExtrude : SdfNode
    {
        public override bool NativeUv(Vector3f p, out Float u, out Float v)
        {
            u = contour.ArcFraction(p.x, p.y);
            v = std.min(std.max((p.z + halfHeight) / (2 * halfHeight), 0), 1);
            return true;
        }

        public SdfExtrude(SdfContour contour, Float halfHeight)
        {
            this.contour = contour;
            this.halfHeight = halfHeight;
        }

        public override bool IsExactOutside()
        {
            return contour.IsExactOutside();
        }

        public override bool IsExactInside()
        {
            return contour.IsExactInside();
        }

        public override bool Bounds(out Vector3f lower, out Vector3f upper, out bool grows)
        {
            contour.Bounds(out Float lowerX, out Float lowerY, out Float upperX, out Float upperY);
            lower = new Vector3f(lowerX, lowerY, -halfHeight);
            upper = new Vector3f(upperX, upperY, halfHeight);
            grows = contour.IsExactOutside();
            return true;
        }

        public override Vector3f AnalyticGradient(Vector3f p, Float h)
        {
            Float wx = contour.Distance(p.x, p.y, out Float gx, out Float gy), wy = std.abs(p.z) - halfHeight;
            Float sign = p.z < 0 ? -1 : 1;
            if (std.max(wx, wy) <= 0)
            {
                return wx > wy ? new Vector3f(gx, gy, 0) : new Vector3f(0, 0, sign);
            }
            Float ox = std.max(wx, 0), oy = std.max(wy, 0), length = std.sqrt(ox * ox + oy * oy);
            return new Vector3f(ox * gx / length, ox * gy / length, oy * sign / length);
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            SdfScalar px = new SdfScalar(context, x), py = new SdfScalar(context, y), pz = new SdfScalar(context, z);
            SdfScalar wx = contour.CompiledDistance(px, py);
            if (!wx.IsValid)
            {
                return null;
            }
            SdfScalar wy = pz.Abs() - halfHeight;
            SdfScalar ox = wx.Max(0), oy = wy.Max(0);
            return (wx.Max(wy).Min(0) + (ox * ox + oy * oy).Sqrt()).expression;
        }

        public override Float Evaluate(Vector3f p)
        {
            Float wx = contour.Distance(p.x, p.y), wy = std.abs(p.z) - halfHeight;
            Float ox = std.max(wx, 0), oy = std.max(wy, 0);
            return std.min(std.max(wx, wy), 0) + std.sqrt(ox * ox + oy * oy);
        }

        private readonly SdfContour contour;
        private readonly Float halfHeight;
    }

    // SdfRevolve Definition: an outline, moved by the offset along x, turned about the y axis. `whole` says that the outline is
    // its own mirror image in the axis (a lathe profile), which makes the distance exact although the outline reaches the axis.
    public sealed class SdfRevolve : SdfNode
    {
        public override bool NativeUv(Vector3f p, out Float u, out Float v)
        {
            u = SdfNativeUv.Turn(p.x, p.z);
            v = contour.ArcFraction(std.sqrt(p.x * p.x + p.z * p.z) - offset, p.y);
            return true;
        }

        public SdfRevolve(SdfContour contour, Float offset, bool whole)
        {
            this.contour = contour;
            this.offset = offset;
            contour.Bounds(out Float lowerX, out lowerY, out Float upperX, out upperY);
            reach = std.max(upperX + offset, 0);
            // An outline that crosses the axis shows only its part on the side x >= 0, and the distance to the hidden part is wrong
            oneSided = whole || lowerX + offset >= 0;
        }

        public override bool IsExactOutside()
        {
            return oneSided && contour.IsExactOutside();
        }

        public override bool IsExactInside()
        {
            return oneSided && contour.IsExactInside();
        }

        public override bool Bounds(out Vector3f lower, out Vector3f upper, out bool grows)
        {
            lower = new Vector3f(-reach, lowerY, -reach);
            upper = new Vector3f(reach, upperY, reach);
            grows = oneSided && contour.IsExactOutside();
            return true;
        }

        public override Vector3f AnalyticGradient(Vector3f p, Float h)
        {
            Float length = std.sqrt(p.x * p.x + p.z * p.z);
            contour.Distance(length - offset, p.y, out Float gx, out Float gy);
            return length > 0 ? new Vector3f(gx * p.x / length, gy, gx * p.z / length) : new Vector3f(gx, gy, 0);
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            SdfScalar px = new SdfScalar(context, x), py = new SdfScalar(context, y), pz = new SdfScalar(context, z);
            SdfScalar distance = contour.CompiledDistance((px * px + pz * pz).Sqrt() - offset, py);
            return distance.IsValid ? distance.expression : null;
        }

        public override Float Evaluate(Vector3f p)
        {
            return contour.Distance(std.sqrt(p.x * p.x + p.z * p.z) - offset, p.y);
        }

        private readonly SdfContour contour;
        private readonly Float offset, reach, lowerY, upperY;
        private readonly bool oneSided;
    }
}
