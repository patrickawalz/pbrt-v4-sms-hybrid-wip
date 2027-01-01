// (not in pbrt-v4) sdfmultiscale.cs
//
// Procedural multiscale implicit surfaces (Bojja, Bosak and Padron-Griffe, "Procedural Multiscale Geometry Modeling using Implicit
// Surfaces", Pacific Graphics 2025, and its supplement) as fields of the SDF expression language (sdfparser.cs). Every field here is a
// lower bound of the distance with a PROVEN Lipschitz bound (Lipschitz() below), so the ordinary sphere tracing of the renderer is exact:
// the paper's sparse-gradient adaptive step (its Algorithm 1) reads a finite-difference gradient at a few points and then steps by a
// factor of it, which can step past a thin feature and so is not used; "Lipschitz bounds" are the one that is safe (and local bounds,
// which Magi already traces with, give the longer steps over the coarse regions).
//
//   particles(w, smin, smax [, "options"])      suspended particulate media, equations 1 to 4 of the paper (the dual grid of 8 cells)
//   lattice(w, "sphere"|"box"|"cylinder", r [, halflength [, "options"]])
//                                               particle agglomeration, equations 6 to 8 and the supplement's equation 6 (27 cells)
//   piling(w, r, "options")                     granular media piled without interpenetration, equation 14 (27 cells, the lattice is warped)
//   turbulence(a, a1 .. a9, extent)             the multi-phase point p' = p A D(p) of the supplement's section 1.3
//   warp(a, ax, ay, az, frequency [, "sin"|"noise"])    the domain warp h(p) of equation 3
//   formula("expression", extent)               an implicit periodic function (section 1.5): any expression of x, y, z with + - * / by
//                                               a constant, sin, cos, abs, min, max, sq, pow(u, n); the Lipschitz bound is derived
//   sum(a, b, c)                                a + c b: the spatially varying offset f(p) of equation 3, and the macro term of Algorithm 2
//   gyroid1d(eta)  gyroid3d(eta, a, t)  gyroid5d(eta, ax, ay, az, t)  fibers(eta, w, thickness, theta1 [, theta2 ...])
//   porous(eta, epsilon, T1 .. T3 as 27 numbers)     the microstructure families of section 3.1 of the supplement
//
// "options" is a string of key=value pairs separated by spaces:
//   seed=n              the seed of the hash of the cells
//   size=uniform | normal:mean,sd | bins:p1,p2,...      (particles) the density of the size s in [smin, smax]; a normal density is truncated
//   shapes=sphere:p,box:p                                (particles) the shapes and the probability of each (a box has the bounding sphere of the particle)
//   reject=none | prob:p | abssin:axis,frequency | modular:n    (particles) the rejection control g of equation 4: a particle of a cell is kept
//                       when xi < g at its centre; modular keeps the cells whose index is below n/2 in every axis modulo n (clusters of (n/2)^3)
//   widthgradient=gx,gy,gz,wmin,wmax,extent     (particles) w(p) = clamp(w + g.p, wmin, wmax): the cell width varies in space; the bound needs the extent
//   jitter=j            (lattice) the position of a particle in its cell: the centre plus j times a random offset of at most half a cell (j <= 1)
//   rule="..."          (lattice) D(q), a boolean of the cell index q (qx, qy, qz) in integer arithmetic (equation 8): + - * / % (floor), == != < <= > >=,
//                       && || !, abs, min, max, mod; only the cells for which it holds have a particle ("rule=" is read to the end)
//   axis=x|y|z          (lattice cylinder) the axis
//   rotation=rx,ry,rz   (piling) the rotation in degrees about x, y and z
//   amplitude=a  noisecell=n  convexity=c0,gx,gy,gz,cmin,cmax   (piling) the deformation P(p) N(p) of equation 14: N is a sparse convolution
//                       noise (random impulses, one per cell of width noisecell, a smooth kernel of radius half a cell), P(p) is the clamped
//                       affine function c0 + g.p between cmin and cmax (it sets the convexity), amplitude scales it in length units
//   extent=e            (piling) the largest |p| the field is used at (needed only when P varies)

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Text;

namespace pbrt
{
    // The random numbers of a cell: the seed of the supplement's equation 1 (a multilinear hash of the cell index with large odd
    // coefficients) and a generator seeded with it
    public static class SdfCellRandom
    {
        private static readonly ulong[] coefficients =
        {
            0x9E3779B97F4A7C15UL, 0x85EBCA77C2B2AE63UL, 0xC2B2AE3D27D4EB4FUL, 0x27D4EB2F165667C5UL,
            0x165667B19E3779F9UL, 0xD3A2646CB55A4F09UL, 0xFD7046C585EBCA6BUL, 0xB55A4F09D3A2646DUL
        };

        public static ulong Seed(long qx, long qy, long qz, ulong seed, ulong count)
        {
            ulong x = unchecked((ulong)qx), y = unchecked((ulong)qy), z = unchecked((ulong)qz);
            unchecked
            {
                ulong t = coefficients[0] + seed * 0xD6E8FEB86659FD93UL + coefficients[1] * x + coefficients[2] * y + coefficients[3] * x * y +
                          coefficients[4] * z + coefficients[5] * x * z + coefficients[6] * y * z + coefficients[7] * x * y * z;
                return count * t;
            }
        }

        // The n-th number of the stream of a seed, uniform in [0, 1)
        public static Float Next(ref ulong state)
        {
            unchecked
            {
                state += 0x9E3779B97F4A7C15UL;
                ulong z = state;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                z ^= z >> 31;
                return (z >> 11) * (1.0f / 9007199254740992.0f);
            }
        }
    }

    // The integer expression of a rule on the index of a cell
    public sealed class SdfCellRule
    {
        private abstract class Node
        {
            public abstract long Eval(long qx, long qy, long qz);
        }

        private sealed class Constant : Node
        {
            public long value;
            public override long Eval(long qx, long qy, long qz)
            {
                return value;
            }
        }

        private sealed class Variable : Node
        {
            public int axis;
            public override long Eval(long qx, long qy, long qz)
            {
                return axis == 0 ? qx : (axis == 1 ? qy : qz);
            }
        }

        private sealed class Unary : Node
        {
            public char op;
            public Node a;
            public override long Eval(long qx, long qy, long qz)
            {
                long v = a.Eval(qx, qy, qz);
                return op == '-' ? -v : (v == 0 ? 1 : 0);
            }
        }

        private sealed class Binary : Node
        {
            public string op;
            public Node a, b;
            public override long Eval(long qx, long qy, long qz)
            {
                long x = a.Eval(qx, qy, qz);
                if (op == "&&")
                {
                    return x != 0 && b.Eval(qx, qy, qz) != 0 ? 1 : 0;
                }
                if (op == "||")
                {
                    return x != 0 || b.Eval(qx, qy, qz) != 0 ? 1 : 0;
                }
                long y = b.Eval(qx, qy, qz);
                switch (op)
                {
                    case "+": return x + y;
                    case "-": return x - y;
                    case "*": return x * y;
                    case "/": return y == 0 ? 0 : FloorDivide(x, y);
                    case "%": return Mod(x, y);
                    case "==": return x == y ? 1 : 0;
                    case "!=": return x != y ? 1 : 0;
                    case "<": return x < y ? 1 : 0;
                    case "<=": return x <= y ? 1 : 0;
                    case ">": return x > y ? 1 : 0;
                    default: return x >= y ? 1 : 0;
                }
            }
        }

        private sealed class Call : Node
        {
            public string name;
            public List<Node> arguments = new List<Node>();
            public override long Eval(long qx, long qy, long qz)
            {
                long x = arguments[0].Eval(qx, qy, qz);
                if (name == "abs")
                {
                    return std.abs(x);
                }
                long y = arguments[1].Eval(qx, qy, qz);
                return name == "min" ? std.min(x, y) : (name == "max" ? std.max(x, y) : Mod(x, y));
            }
        }

        public static long Mod(long x, long m)
        {
            if (m == 0)
            {
                return 0;
            }
            long r = x % m;
            if (r != 0 && ((r < 0) != (m < 0)))
            {
                r += m;
            }
            return r;
        }

        public static long FloorDivide(long x, long y)
        {
            long q = x / y;
            if ((x % y != 0) && ((x < 0) != (y < 0)))
            {
                --q;
            }
            return q;
        }

        private readonly Node root;
        private readonly string text;
        private int position;

        public SdfCellRule(string source)
        {
            text = source;
            position = 0;
            root = ParseOr();
            Skip();
            if (position != text.Length)
            {
                throw new FormatException("rule \"" + source + "\": unexpected \"" + text.Substring(position) + "\"");
            }
        }

        public bool Holds(long qx, long qy, long qz)
        {
            return root.Eval(qx, qy, qz) != 0;
        }

        private void Skip()
        {
            while (position < text.Length && char.IsWhiteSpace(text[position]))
            {
                ++position;
            }
        }

        private bool Take(string symbol)
        {
            Skip();
            if (string.CompareOrdinal(text, position, symbol, 0, symbol.Length) == 0)
            {
                position += symbol.Length;
                return true;
            }
            return false;
        }

        private Node ParseOr()
        {
            Node a = ParseAnd();
            while (Take("||"))
            {
                a = new Binary { op = "||", a = a, b = ParseAnd() };
            }
            return a;
        }

        private Node ParseAnd()
        {
            Node a = ParseEquality();
            while (Take("&&"))
            {
                a = new Binary { op = "&&", a = a, b = ParseEquality() };
            }
            return a;
        }

        private Node ParseEquality()
        {
            Node a = ParseRelation();
            while (true)
            {
                if (Take("=="))
                {
                    a = new Binary { op = "==", a = a, b = ParseRelation() };
                }
                else if (Take("!="))
                {
                    a = new Binary { op = "!=", a = a, b = ParseRelation() };
                }
                else
                {
                    return a;
                }
            }
        }

        private Node ParseRelation()
        {
            Node a = ParseSum();
            while (true)
            {
                string op = Take("<=") ? "<=" : (Take(">=") ? ">=" : (Take("<") ? "<" : (Take(">") ? ">" : null)));
                if (op == null)
                {
                    return a;
                }
                a = new Binary { op = op, a = a, b = ParseSum() };
            }
        }

        private Node ParseSum()
        {
            Node a = ParseProduct();
            while (true)
            {
                if (Take("+"))
                {
                    a = new Binary { op = "+", a = a, b = ParseProduct() };
                }
                else if (Take("-"))
                {
                    a = new Binary { op = "-", a = a, b = ParseProduct() };
                }
                else
                {
                    return a;
                }
            }
        }

        private Node ParseProduct()
        {
            Node a = ParseUnary();
            while (true)
            {
                if (Take("*"))
                {
                    a = new Binary { op = "*", a = a, b = ParseUnary() };
                }
                else if (Take("/"))
                {
                    a = new Binary { op = "/", a = a, b = ParseUnary() };
                }
                else if (Take("%"))
                {
                    a = new Binary { op = "%", a = a, b = ParseUnary() };
                }
                else
                {
                    return a;
                }
            }
        }

        private Node ParseUnary()
        {
            if (Take("-"))
            {
                return new Unary { op = '-', a = ParseUnary() };
            }
            if (Take("!") )
            {
                return new Unary { op = '!', a = ParseUnary() };
            }
            return ParseAtom();
        }

        private Node ParseAtom()
        {
            Skip();
            if (position >= text.Length)
            {
                throw new FormatException("rule \"" + text + "\": the expression ends too early");
            }
            char c = text[position];
            if (c == '(')
            {
                ++position;
                Node inner = ParseOr();
                if (!Take(")"))
                {
                    throw new FormatException("rule \"" + text + "\": a \")\" is missing");
                }
                return inner;
            }
            if (char.IsDigit(c))
            {
                int start = position;
                while (position < text.Length && char.IsDigit(text[position]))
                {
                    ++position;
                }
                return new Constant { value = long.Parse(text.Substring(start, position - start), CultureInfo.InvariantCulture) };
            }
            if (char.IsLetter(c))
            {
                int start = position;
                while (position < text.Length && char.IsLetterOrDigit(text[position]))
                {
                    ++position;
                }
                string name = text.Substring(start, position - start).ToLowerInvariant();
                if (name == "qx" || name == "qy" || name == "qz")
                {
                    return new Variable { axis = name[1] - 'x' };
                }
                int arguments = name == "abs" ? 1 : (name == "min" || name == "max" || name == "mod" ? 2 : 0);
                if (arguments == 0)
                {
                    throw new FormatException("rule \"" + text + "\": unknown name \"" + name + "\" (qx, qy, qz, abs, min, max, mod)");
                }
                Call call = new Call { name = name };
                if (!Take("("))
                {
                    throw new FormatException("rule \"" + text + "\": \"" + name + "\" needs its arguments");
                }
                for (int i = 0; i < arguments; ++i)
                {
                    if (i > 0 && !Take(","))
                    {
                        throw new FormatException("rule \"" + text + "\": a \",\" is missing");
                    }
                    call.arguments.Add(ParseOr());
                }
                if (!Take(")"))
                {
                    throw new FormatException("rule \"" + text + "\": a \")\" is missing");
                }
                return call;
            }
            throw new FormatException("rule \"" + text + "\": unexpected \"" + c + "\"");
        }
    }

    // An implicit periodic function (the supplement's equation 9 and the families of its section 3.1): an expression of x, y, z, with a
    // Lipschitz bound that is derived from its structure (the range of every part is bounded, the bound of a product is the sum of each
    // factor's bound times the range of the other one), so the field is traced exactly.
    public sealed class SdfFormula : SdfNode
    {
        private abstract class Term
        {
            public abstract Float Eval(Float x, Float y, Float z);
            // The expression of the term at the point (x, y, z) for the compiled evaluator
            public abstract Expression Build(Expression x, Expression y, Expression z);
            // The range of the term and its Lipschitz constant over the box [lo, hi]
            public abstract void Bound(Vector3f lo, Vector3f hi, out Float low, out Float high, out Float lipschitz);
            // A bound of the norm of the second derivatives of the term over the box (infinite where the term is not smooth)
            public abstract Float Second(Vector3f lo, Vector3f hi);
            // The value and the gradient of the term as expressions (the forward-mode derivative of Build)
            public abstract void Gradient(GradientContext context, Expression x, Expression y, Expression z, out Expression value,
                                          out Expression gx, out Expression gy, out Expression gz);
            // Whether the term has no kinks (no abs, min or max below it)
            public abstract bool Smooth { get; }
        }

        private sealed class GradientContext
        {
            public readonly List<ParameterExpression> variables = new List<ParameterExpression>();
            public readonly List<Expression> body = new List<Expression>();
            public Expression Let(Expression e)
            {
                if (e is ConstantExpression || e is ParameterExpression)
                {
                    return e;
                }
                ParameterExpression v = Expression.Variable(typeof(Float));
                variables.Add(v);
                body.Add(Expression.Assign(v, e));
                return v;
            }
        }

        private static Expression Zero { get { return Expression.Constant(0.0f); } }

        private sealed class Number : Term
        {
            public Float value;
            public override Expression Build(Expression x, Expression y, Expression z)
            {
                return Expression.Constant(value);
            }

            public override Float Eval(Float x, Float y, Float z)
            {
                return value;
            }

            public override void Bound(Vector3f lo, Vector3f hi, out Float low, out Float high, out Float lipschitz)
            {
                low = high = value;
                lipschitz = 0;
            }
            public override Float Second(Vector3f lo, Vector3f hi)
            {
                return 0;
            }

            public override bool Smooth { get { return true; } }
            public override void Gradient(GradientContext context, Expression x, Expression y, Expression z, out Expression value,
                                          out Expression gx, out Expression gy, out Expression gz)
            {
                value = Expression.Constant(this.value);
                gx = gy = gz = Zero;
            }
        }

        private sealed class Axis : Term
        {
            public int axis;
            public override Expression Build(Expression x, Expression y, Expression z)
            {
                return axis == 0 ? x : (axis == 1 ? y : z);
            }

            public override Float Eval(Float x, Float y, Float z)
            {
                return axis == 0 ? x : (axis == 1 ? y : z);
            }

            public override void Bound(Vector3f lo, Vector3f hi, out Float low, out Float high, out Float lipschitz)
            {
                low = lo[axis];
                high = hi[axis];
                lipschitz = 1;
            }
            public override Float Second(Vector3f lo, Vector3f hi)
            {
                return 0;
            }

            public override bool Smooth { get { return true; } }
            public override void Gradient(GradientContext context, Expression x, Expression y, Expression z, out Expression value,
                                          out Expression gx, out Expression gy, out Expression gz)
            {
                value = axis == 0 ? x : (axis == 1 ? y : z);
                gx = Expression.Constant(axis == 0 ? 1.0f : 0.0f);
                gy = Expression.Constant(axis == 1 ? 1.0f : 0.0f);
                gz = Expression.Constant(axis == 2 ? 1.0f : 0.0f);
            }
        }

        private sealed class Negate : Term
        {
            public Term a;
            public override Expression Build(Expression x, Expression y, Expression z)
            {
                return Expression.Negate(a.Build(x, y, z));
            }

            public override Float Eval(Float x, Float y, Float z)
            {
                return -a.Eval(x, y, z);
            }

            public override void Bound(Vector3f lo, Vector3f hi, out Float low, out Float high, out Float lipschitz)
            {
                a.Bound(lo, hi, out Float l, out Float h, out lipschitz);
                low = -h;
                high = -l;
            }
            public override Float Second(Vector3f lo, Vector3f hi)
            {
                return a.Second(lo, hi);
            }

            public override bool Smooth { get { return a.Smooth; } }
            public override void Gradient(GradientContext context, Expression x, Expression y, Expression z, out Expression value,
                                          out Expression gx, out Expression gy, out Expression gz)
            {
                a.Gradient(context, x, y, z, out Expression v, out Expression ax, out Expression ay, out Expression az);
                value = Expression.Negate(v);
                gx = Expression.Negate(ax);
                gy = Expression.Negate(ay);
                gz = Expression.Negate(az);
            }
        }

        private sealed class Plus : Term
        {
            public Term a, b;
            public Float sign = 1;
            public override Expression Build(Expression x, Expression y, Expression z)
            {
                return sign > 0 ? Expression.Add(a.Build(x, y, z), b.Build(x, y, z)) : Expression.Subtract(a.Build(x, y, z), b.Build(x, y, z));
            }
            public override Float Eval(Float x, Float y, Float z)
            {
                return a.Eval(x, y, z) + sign * b.Eval(x, y, z);
            }

            public override void Bound(Vector3f lo, Vector3f hi, out Float low, out Float high, out Float lipschitz)
            {
                a.Bound(lo, hi, out Float al, out Float ah, out Float an);
                b.Bound(lo, hi, out Float bl, out Float bh, out Float bn);
                if (sign > 0)
                {
                    low = al + bl;
                    high = ah + bh;
                }
                else
                {
                    low = al - bh;
                    high = ah - bl;
                }
                lipschitz = an + bn;
            }
            public override Float Second(Vector3f lo, Vector3f hi)
            {
                return a.Second(lo, hi) + b.Second(lo, hi);
            }

            public override bool Smooth { get { return a.Smooth && b.Smooth; } }
            public override void Gradient(GradientContext context, Expression x, Expression y, Expression z, out Expression value,
                                          out Expression gx, out Expression gy, out Expression gz)
            {
                a.Gradient(context, x, y, z, out Expression av, out Expression ax, out Expression ay, out Expression az);
                b.Gradient(context, x, y, z, out Expression bv, out Expression bx, out Expression by, out Expression bz);
                if (sign > 0)
                {
                    value = Expression.Add(av, bv);
                    gx = Expression.Add(ax, bx);
                    gy = Expression.Add(ay, by);
                    gz = Expression.Add(az, bz);
                }
                else
                {
                    value = Expression.Subtract(av, bv);
                    gx = Expression.Subtract(ax, bx);
                    gy = Expression.Subtract(ay, by);
                    gz = Expression.Subtract(az, bz);
                }
            }
        }

        private sealed class Times : Term
        {
            public Term a, b;
            public override Expression Build(Expression x, Expression y, Expression z)
            {
                return Expression.Multiply(a.Build(x, y, z), b.Build(x, y, z));
            }

            public override Float Eval(Float x, Float y, Float z)
            {
                return a.Eval(x, y, z) * b.Eval(x, y, z);
            }

            public override void Bound(Vector3f lo, Vector3f hi, out Float low, out Float high, out Float lipschitz)
            {
                a.Bound(lo, hi, out Float al, out Float ah, out Float an);
                b.Bound(lo, hi, out Float bl, out Float bh, out Float bn);
                Float p1 = al * bl, p2 = al * bh, p3 = ah * bl, p4 = ah * bh;
                low = std.min(std.min(p1, p2), std.min(p3, p4));
                high = std.max(std.max(p1, p2), std.max(p3, p4));
                lipschitz = std.max(std.abs(bl), std.abs(bh)) * an + std.max(std.abs(al), std.abs(ah)) * bn;
            }
            // The second derivatives of a b: a (second of b) + b (second of a) + 2 |grad a| |grad b|
            public override Float Second(Vector3f lo, Vector3f hi)
            {
                a.Bound(lo, hi, out Float al, out Float ah, out Float an);
                b.Bound(lo, hi, out Float bl, out Float bh, out Float bn);
                return std.max(std.abs(al), std.abs(ah)) * b.Second(lo, hi) + std.max(std.abs(bl), std.abs(bh)) * a.Second(lo, hi) + 2 * an * bn;
            }
            public override bool Smooth { get { return a.Smooth && b.Smooth; } }
            public override void Gradient(GradientContext context, Expression x, Expression y, Expression z, out Expression value,
                                          out Expression gx, out Expression gy, out Expression gz)
            {
                a.Gradient(context, x, y, z, out Expression av, out Expression ax, out Expression ay, out Expression az);
                b.Gradient(context, x, y, z, out Expression bv, out Expression bx, out Expression by, out Expression bz);
                value = context.Let(Expression.Multiply(av, bv));
                gx = context.Let(Expression.Add(Expression.Multiply(av, bx), Expression.Multiply(bv, ax)));
                gy = context.Let(Expression.Add(Expression.Multiply(av, by), Expression.Multiply(bv, ay)));
                gz = context.Let(Expression.Add(Expression.Multiply(av, bz), Expression.Multiply(bv, az)));
            }
        }

        // The exact range of sin (or cos) over [a, b]: the end values and the extremes that lie inside
        private static void TrigonometricRange(bool cosine, Float a, Float b, out Float low, out Float high)
        {
            if (!(b - a < 2 * Pi))
            {
                low = -1;
                high = 1;
                return;
            }
            Float shift = cosine ? 0 : Pi / 2;  // sin(u) = cos(u - pi / 2): look for the maxima of cos(u - shift)
            Float fa = cosine ? std.cos(a) : std.sin(a), fb = cosine ? std.cos(b) : std.sin(b);
            low = std.min(fa, fb);
            high = std.max(fa, fb);
            // A maximum (value 1) of cos(u - shift) is at u = shift + 2 pi k, a minimum (value -1) at u = shift + pi + 2 pi k
            Float k = std.ceil((a - shift) / (2 * Pi));
            if (shift + 2 * Pi * k <= b)
            {
                high = 1;
            }
            k = std.ceil((a - shift - Pi) / (2 * Pi));
            if (shift + Pi + 2 * Pi * k <= b)
            {
                low = -1;
            }
        }

        private sealed class Function : Term
        {
            public string name;
            public Term a, b;
            public int power;
            private static Expression Math1(string method, Expression u)
            {
                return Expression.Call(typeof(std).GetMethod(method, new[] { typeof(Float) }), u);
            }

            public override Expression Build(Expression x, Expression y, Expression z)
            {
                Expression u = a.Build(x, y, z);
                switch (name)
                {
                    case "sin": return Math1("sin", u);
                    case "cos": return Math1("cos", u);
                    case "abs": return Math1("abs", u);
                    case "sq": return Expression.Multiply(u, u);
                    case "pow": return Expression.Call(typeof(std).GetMethod("pow", new[] { typeof(Float), typeof(Float) }), u, Expression.Constant((Float)power));
                    case "min": return Expression.Call(typeof(std).GetMethod("min", new[] { typeof(Float), typeof(Float) }), u, b.Build(x, y, z));
                    default: return Expression.Call(typeof(std).GetMethod("max", new[] { typeof(Float), typeof(Float) }), u, b.Build(x, y, z));
                }
            }
            public override Float Eval(Float x, Float y, Float z)
            {
                Float u = a.Eval(x, y, z);
                switch (name)
                {
                    case "sin": return std.sin(u);
                    case "cos": return std.cos(u);
                    case "abs": return std.abs(u);
                    case "sq": return u * u;
                    case "pow": return (Float)std.pow(u, power);
                    case "min": return std.min(u, b.Eval(x, y, z));
                    default: return std.max(u, b.Eval(x, y, z));
                }
            }

            public override bool Smooth { get { return name != "abs" && name != "min" && name != "max" && a.Smooth; } }

            public override Float Second(Vector3f lo, Vector3f hi)
            {
                if (!Smooth)
                {
                    return Float.PositiveInfinity;
                }
                a.Bound(lo, hi, out Float al, out Float ah, out Float an);
                Float inner = a.Second(lo, hi);
                Float magnitude = std.max(std.abs(al), std.abs(ah));
                switch (name)
                {
                    case "sin":
                    case "cos":
                        // sin'' = -sin, cos'' = -cos; the first derivative is at most 1 in size
                        return an * an + inner;
                    case "sq":
                        return 2 * an * an + 2 * magnitude * inner;
                    default:
                        return power * (power - 1) * (Float)std.pow(magnitude, std.max(power - 2, 0)) * an * an + power * (Float)std.pow(magnitude, power - 1) * inner;
                }
            }

            public override void Gradient(GradientContext context, Expression x, Expression y, Expression z, out Expression value,
                                          out Expression gx, out Expression gy, out Expression gz)
            {
                a.Gradient(context, x, y, z, out Expression u, out Expression ax, out Expression ay, out Expression az);
                Expression slope;
                switch (name)
                {
                    case "sin":
                        value = context.Let(Math1("sin", u));
                        slope = context.Let(Math1("cos", u));
                        break;
                    case "cos":
                        value = context.Let(Math1("cos", u));
                        slope = context.Let(Expression.Negate(Math1("sin", u)));
                        break;
                    case "sq":
                        value = context.Let(Expression.Multiply(u, u));
                        slope = context.Let(Expression.Multiply(Expression.Constant(2.0f), u));
                        break;
                    case "pow":
                        value = context.Let(Expression.Call(typeof(std).GetMethod("pow", new[] { typeof(Float), typeof(Float) }), u, Expression.Constant((Float)power)));
                        slope = context.Let(Expression.Multiply(Expression.Constant((Float)power),
                                Expression.Call(typeof(std).GetMethod("pow", new[] { typeof(Float), typeof(Float) }), u, Expression.Constant((Float)(power - 1)))));
                        break;
                    default:
                        throw new InvalidOperationException("the gradient of a term with a kink");
                }
                gx = context.Let(Expression.Multiply(slope, ax));
                gy = context.Let(Expression.Multiply(slope, ay));
                gz = context.Let(Expression.Multiply(slope, az));
            }

            public override void Bound(Vector3f lo, Vector3f hi, out Float low, out Float high, out Float lipschitz)
            {
                a.Bound(lo, hi, out Float al, out Float ah, out Float an);
                Float magnitude = std.max(std.abs(al), std.abs(ah));
                switch (name)
                {
                    case "sin":
                    case "cos":
                        TrigonometricRange(name == "cos", al, ah, out low, out high);
                        // The slope of sin is cos (and of cos is -sin): its largest size over the range of the argument, not 1
                        TrigonometricRange(name != "cos", al, ah, out Float slopeLow, out Float slopeHigh);
                        lipschitz = an * std.max(std.abs(slopeLow), std.abs(slopeHigh));
                        return;
                    case "abs":
                        low = al >= 0 ? al : (ah <= 0 ? -ah : 0);
                        high = magnitude;
                        lipschitz = an;
                        return;
                    case "sq":
                    case "pow":
                        {
                            int n = name == "sq" ? 2 : power;
                            Float top = (Float)std.pow(magnitude, n);
                            if (n % 2 == 0)
                            {
                                low = al >= 0 ? (Float)std.pow(al, n) : (ah <= 0 ? (Float)std.pow(-ah, n) : 0);
                                high = top;
                            }
                            else
                            {
                                low = (Float)std.pow(al, n);
                                high = (Float)std.pow(ah, n);
                            }
                            lipschitz = n * (Float)std.pow(magnitude, n - 1) * an;
                            return;
                        }
                    default:
                        {
                            b.Bound(lo, hi, out Float bl, out Float bh, out Float bn);
                            low = name == "min" ? std.min(al, bl) : std.max(al, bl);
                            high = name == "min" ? std.min(ah, bh) : std.max(ah, bh);
                            lipschitz = std.max(an, bn);
                            return;
                        }
                }
            }
        }

        private readonly Term root;
        private readonly Float extent;
        private readonly Float lipschitz;
        private readonly string source;

        public SdfFormula(string expression, Float extent)
        {
            source = expression;
            this.extent = extent;
            position = 0;
            text = expression;
            root = ParseSum();
            SkipSpace();
            if (position != text.Length)
            {
                throw new FormatException("formula \"" + expression + "\": unexpected \"" + text.Substring(position) + "\"");
            }
            lipschitz = std.max(LipschitzOver(new Vector3f(-extent, -extent, -extent), new Vector3f(extent, extent, extent)), 1e-5f);
            BuildGradientBound();
        }

        // The bound of the field over a ball from its gradient at the centre (the "gradient bound"): over the ball of radius r about p,
        // |grad f| <= |grad f(p)| + H r, where H bounds the second derivatives over the whole domain. A field with kinks (min, max, abs) is
        // split into the smooth branches that it is the min or max of: the field is Lipschitz with the largest bound of its branches.
        private Action<Float, Float, Float, Float[]> branchGradients;
        private Float[] branchSecond;

        [ThreadStatic] private static Float[] gradientBuffer;

        private static List<Term> Branches(Term t)
        {
            if (t.Smooth)
            {
                return new List<Term> { t };
            }
            if (t is Negate)
            {
                return Branches(((Negate)t).a);
            }
            if (t is Function)
            {
                Function f = (Function)t;
                if (f.name != "min" && f.name != "max")
                {
                    return null;
                }
                List<Term> left = Branches(f.a), right = Branches(f.b);
                if (left == null || right == null)
                {
                    return null;
                }
                left.AddRange(right);
                return left;
            }
            if (t is Plus)
            {
                Plus sum = (Plus)t;
                List<Term> left = Branches(sum.a), right = Branches(sum.b);
                if (left == null || right == null)
                {
                    return null;
                }
                if (left.Count == 1 && right.Count > 1)
                {
                    return right.Select(branch => (Term)new Plus { a = sum.a.Smooth ? sum.a : left[0], b = branch, sign = sum.sign }).ToList();
                }
                if (right.Count == 1 && left.Count > 1)
                {
                    return left.Select(branch => (Term)new Plus { a = branch, b = sum.b.Smooth ? sum.b : right[0], sign = sum.sign }).ToList();
                }
                return null;
            }
            if (t is Times)
            {
                Times product = (Times)t;
                if (product.b is Number)
                {
                    List<Term> inner = Branches(product.a);
                    return inner == null ? null : inner.Select(branch => (Term)new Times { a = branch, b = product.b }).ToList();
                }
                if (product.a is Number)
                {
                    List<Term> inner = Branches(product.b);
                    return inner == null ? null : inner.Select(branch => (Term)new Times { a = product.a, b = branch }).ToList();
                }
            }
            return null;
        }

        private void BuildGradientBound()
        {
            List<Term> branches = Branches(root);
            if (branches == null || branches.Count == 0)
            {
                return;
            }
            Vector3f lo = new Vector3f(-extent, -extent, -extent), hi = new Vector3f(extent, extent, extent);
            Float[] second = new Float[branches.Count];
            for (int i = 0; i < branches.Count; ++i)
            {
                second[i] = branches[i].Second(lo, hi);
                if (Float.IsNaN(second[i]) || Float.IsInfinity(second[i]))
                {
                    return;
                }
            }
            ParameterExpression px = Expression.Parameter(typeof(Float)), py = Expression.Parameter(typeof(Float)), pz = Expression.Parameter(typeof(Float));
            ParameterExpression output = Expression.Parameter(typeof(Float[]));
            GradientContext context = new GradientContext();
            for (int i = 0; i < branches.Count; ++i)
            {
                branches[i].Gradient(context, px, py, pz, out Expression value, out Expression gx, out Expression gy, out Expression gz);
                Expression norm = Expression.Call(typeof(std).GetMethod("sqrt", new[] { typeof(Float) }),
                    Expression.Add(Expression.Add(Expression.Multiply(gx, gx), Expression.Multiply(gy, gy)), Expression.Multiply(gz, gz)));
                context.body.Add(Expression.Assign(Expression.ArrayAccess(output, Expression.Constant(i)), norm));
            }
            Expression block = Expression.Block(context.variables, context.body);
            branchGradients = Expression.Lambda<Action<Float, Float, Float, Float[]>>(block, px, py, pz, output).Compile();
            branchSecond = second;
        }

        private Float LipschitzOver(Vector3f lo, Vector3f hi)
        {
            root.Bound(lo, hi, out Float low, out Float high, out Float l);
            return l;
        }

        public override Float Evaluate(Vector3f p)
        {
            return root.Eval(p.x, p.y, p.z);
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            return root.Build(x, y, z);
        }

        public override Float Lipschitz()
        {
            return lipschitz;
        }

        public override Float Lipschitz(Vector3f center, Float radius)
        {
            if (branchGradients != null)
            {
                Float[] buffer = gradientBuffer;
                if (buffer == null || buffer.Length < branchSecond.Length)
                {
                    buffer = gradientBuffer = new Float[branchSecond.Length];
                }
                branchGradients(center.x, center.y, center.z, buffer);
                Float bound = 0;
                for (int i = 0; i < branchSecond.Length; ++i)
                {
                    bound = std.max(bound, buffer[i] + branchSecond[i] * radius);
                }
                return std.min(lipschitz, std.max(bound * (1 + 1e-5f), 1e-5f));
            }
            Vector3f lo = new Vector3f(center.x - radius, center.y - radius, center.z - radius);
            Vector3f hi = new Vector3f(center.x + radius, center.y + radius, center.z + radius);
            return std.min(lipschitz, std.max(LipschitzOver(lo, hi), 1e-5f));
        }

        public override bool HasLocalBounds()
        {
            return true;
        }

        public override string ToString()
        {
            return "formula(" + source + ")";
        }

        // The parser
        private string text;
        private int position;

        private void SkipSpace()
        {
            while (position < text.Length && char.IsWhiteSpace(text[position]))
            {
                ++position;
            }
        }

        private bool Take(char c)
        {
            SkipSpace();
            if (position < text.Length && text[position] == c)
            {
                ++position;
                return true;
            }
            return false;
        }

        private Term ParseSum()
        {
            Term a = ParseProduct();
            while (true)
            {
                if (Take('+'))
                {
                    a = new Plus { a = a, b = ParseProduct(), sign = 1 };
                }
                else if (Take('-'))
                {
                    a = new Plus { a = a, b = ParseProduct(), sign = -1 };
                }
                else
                {
                    return a;
                }
            }
        }

        private Term ParseProduct()
        {
            Term a = ParseUnary();
            while (true)
            {
                if (Take('*'))
                {
                    a = new Times { a = a, b = ParseUnary() };
                }
                else if (Take('/'))
                {
                    Term divisor = ParseUnary();
                    if (!(divisor is Number) || ((Number)divisor).value == 0)
                    {
                        throw new FormatException("formula \"" + text + "\": a division is only by a nonzero number");
                    }
                    a = new Times { a = a, b = new Number { value = 1.0f / ((Number)divisor).value } };
                }
                else
                {
                    return a;
                }
            }
        }

        private Term ParseUnary()
        {
            if (Take('-'))
            {
                Term inner = ParseUnary();
                if (inner is Number)
                {
                    return new Number { value = -((Number)inner).value };
                }
                return new Negate { a = inner };
            }
            if (Take('+'))
            {
                return ParseUnary();
            }
            return ParseAtom();
        }

        private Term ParseAtom()
        {
            SkipSpace();
            if (position >= text.Length)
            {
                throw new FormatException("formula \"" + text + "\": the expression ends too early");
            }
            char c = text[position];
            if (c == '(')
            {
                ++position;
                Term inner = ParseSum();
                if (!Take(')'))
                {
                    throw new FormatException("formula \"" + text + "\": a \")\" is missing");
                }
                return inner;
            }
            if (char.IsDigit(c) || c == '.')
            {
                int start = position;
                while (position < text.Length && (char.IsDigit(text[position]) || text[position] == '.' ||
                       ((text[position] == 'e' || text[position] == 'E') && position + 1 < text.Length &&
                        (char.IsDigit(text[position + 1]) || text[position + 1] == '-' || text[position + 1] == '+')) ||
                       ((text[position] == '-' || text[position] == '+') && (text[position - 1] == 'e' || text[position - 1] == 'E'))))
                {
                    ++position;
                }
                return new Number { value = Float.Parse(text.Substring(start, position - start), CultureInfo.InvariantCulture) };
            }
            if (char.IsLetter(c))
            {
                int start = position;
                while (position < text.Length && char.IsLetterOrDigit(text[position]))
                {
                    ++position;
                }
                string name = text.Substring(start, position - start).ToLowerInvariant();
                if (name == "x" || name == "y" || name == "z")
                {
                    return new Axis { axis = name[0] - 'x' };
                }
                if (name == "pi")
                {
                    return new Number { value = Pi };
                }
                if (name != "sin" && name != "cos" && name != "abs" && name != "sq" && name != "pow" && name != "min" && name != "max")
                {
                    throw new FormatException("formula \"" + text + "\": unknown name \"" + name + "\" (x, y, z, pi, sin, cos, abs, sq, pow, min, max)");
                }
                if (!Take('('))
                {
                    throw new FormatException("formula \"" + text + "\": \"" + name + "\" needs its argument");
                }
                Function f = new Function { name = name, a = ParseSum() };
                if (name == "min" || name == "max")
                {
                    if (!Take(','))
                    {
                        throw new FormatException("formula \"" + text + "\": " + name + " takes two arguments");
                    }
                    f.b = ParseSum();
                }
                if (name == "pow")
                {
                    if (!Take(','))
                    {
                        throw new FormatException("formula \"" + text + "\": pow takes the term and an integer power");
                    }
                    Term n = ParseSum();
                    if (!(n is Number) || ((Number)n).value != std.floor(((Number)n).value) || ((Number)n).value < 1 || ((Number)n).value > 16)
                    {
                        throw new FormatException("formula \"" + text + "\": the power of pow is an integer from 1 to 16");
                    }
                    f.power = (int)((Number)n).value;
                }
                if (!Take(')'))
                {
                    throw new FormatException("formula \"" + text + "\": a \")\" is missing");
                }
                return f;
            }
            throw new FormatException("formula \"" + text + "\": unexpected \"" + c + "\"");
        }
    }

    // The distance of one particle in the units of its cell: a sphere, a cube or a cylinder, all of which have a bounding sphere
    public enum SdfParticleShape
    {
        Sphere,
        Box,
        Cylinder
    }

    public static class SdfParticleDistance
    {
        // The distance of v (relative to the centre of the particle) to a sphere of radius r
        public static Float Sphere(Vector3f v, Float r)
        {
            return Length(v) - r;
        }

        // The exact distance to a box of half sizes h
        public static Float Box(Vector3f v, Float h)
        {
            Float qx = std.abs(v.x) - h, qy = std.abs(v.y) - h, qz = std.abs(v.z) - h;
            Float ox = std.max(qx, 0), oy = std.max(qy, 0), oz = std.max(qz, 0);
            return std.sqrt(ox * ox + oy * oy + oz * oz) + std.min(std.max(qx, std.max(qy, qz)), 0);
        }

        // The exact distance to a cylinder of radius r and half length hl about an axis (0 = x, 1 = y, 2 = z)
        public static Float Cylinder(Vector3f v, Float r, Float hl, int axis)
        {
            Float a = axis == 0 ? v.x : (axis == 1 ? v.y : v.z);
            Float u = axis == 0 ? v.y : (axis == 1 ? v.z : v.x);
            Float w = axis == 0 ? v.z : (axis == 1 ? v.x : v.y);
            Float dr = std.sqrt(u * u + w * w) - r;
            Float da = std.abs(a) - hl;
            Float outside = std.sqrt(std.max(dr, 0) * std.max(dr, 0) + std.max(da, 0) * std.max(da, 0));
            return outside + std.min(std.max(dr, da), 0);
        }
    }

    // The options of the fields above: "key=value key=value", with the value of "rule" read to the end of the string
    public sealed class SdfOptions
    {
        private readonly Dictionary<string, string> values = new Dictionary<string, string>();

        public SdfOptions(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }
            int position = 0;
            while (position < text.Length)
            {
                while (position < text.Length && char.IsWhiteSpace(text[position]))
                {
                    ++position;
                }
                int equals = text.IndexOf('=', position);
                if (equals < 0)
                {
                    throw new FormatException("options \"" + text + "\": \"" + text.Substring(position).Trim() + "\" is not key=value");
                }
                string key = text.Substring(position, equals - position).Trim().ToLowerInvariant();
                position = equals + 1;
                string value;
                if (key == "rule")
                {
                    value = text.Substring(position).Trim();
                    position = text.Length;
                }
                else
                {
                    int end = position;
                    while (end < text.Length && !char.IsWhiteSpace(text[end]))
                    {
                        ++end;
                    }
                    value = text.Substring(position, end - position);
                    position = end;
                }
                values[key] = value;
            }
        }

        public string Get(string key, string fallback)
        {
            return values.TryGetValue(key, out string value) ? value : fallback;
        }

        public Float Number(string key, Float fallback)
        {
            return values.TryGetValue(key, out string value) ? Float.Parse(value, CultureInfo.InvariantCulture) : fallback;
        }

        public Float[] Numbers(string key, params Float[] fallback)
        {
            if (!values.TryGetValue(key, out string value))
            {
                return fallback;
            }
            return value.Split(',').Select(s => Float.Parse(s, CultureInfo.InvariantCulture)).ToArray();
        }

        public void CheckKnown(string owner, params string[] known)
        {
            foreach (string key in values.Keys)
            {
                if (Array.IndexOf(known, key) < 0)
                {
                    throw new FormatException(owner + ": unknown option \"" + key + "\" (" + string.Join(", ", known) + ")");
                }
            }
        }
    }

    // Suspended particulate media: the dual grid of the paper's section 3.1
    public sealed class SdfParticleCloud : SdfNode
    {
        private enum SizeKind { Uniform, Normal, Bins }
        private enum RejectKind { None, Probability, AbsSin, Modular }

        private readonly Float width, sizeMin, sizeMax;
        private readonly ulong seed;
        private readonly SizeKind sizeKind;
        private readonly Float sizeMean, sizeDeviation, normalLow, normalHigh;
        private readonly Float[] bins, binCdf;
        private readonly Float boxProbability;
        private readonly RejectKind rejectKind;
        private readonly Float rejectValue, rejectFrequency;
        private readonly int rejectAxis, rejectModulus;
        private readonly bool varyingWidth;
        private readonly Vector3f widthGradient;
        private readonly Float widthMin, widthMax, widthExtent;
        private readonly Float lipschitzBound;

        public SdfParticleCloud(Float width, Float sizeMin, Float sizeMax, SdfOptions options)
        {
            options.CheckKnown("particles", "seed", "size", "shapes", "reject", "widthgradient");
            if (!(width > 0))
            {
                throw new FormatException("particles: the cell width must be positive");
            }
            if (!(sizeMin >= 0) || !(sizeMax >= sizeMin) || !(sizeMax < 1))
            {
                throw new FormatException("particles: the sizes are 0 <= smin <= smax < 1 (the size is the diameter in cell widths; the bounding sphere of " +
                                          "a particle has to stay under half a cell for the 8 cells of the dual grid to be enough, and strictly under so " +
                                          "that the particles outside of them can be bounded)");
            }
            this.width = width;
            this.sizeMin = sizeMin;
            this.sizeMax = sizeMax;
            seed = (ulong)options.Number("seed", 0);

            string size = options.Get("size", "uniform");
            sizeKind = SizeKind.Uniform;
            if (size.StartsWith("normal:", StringComparison.Ordinal))
            {
                Float[] p = size.Substring(7).Split(',').Select(s => Float.Parse(s, CultureInfo.InvariantCulture)).ToArray();
                if (p.Length != 2 || !(p[1] > 0))
                {
                    throw new FormatException("particles: size=normal:mean,sd with a positive sd");
                }
                sizeKind = SizeKind.Normal;
                sizeMean = p[0];
                sizeDeviation = p[1];
                normalLow = Phi((sizeMin - sizeMean) / sizeDeviation);
                normalHigh = Phi((sizeMax - sizeMean) / sizeDeviation);
                if (!(normalHigh > normalLow))
                {
                    throw new FormatException("particles: the normal density has no mass between smin and smax");
                }
            }
            else if (size.StartsWith("bins:", StringComparison.Ordinal))
            {
                bins = size.Substring(5).Split(',').Select(s => Float.Parse(s, CultureInfo.InvariantCulture)).ToArray();
                Float total = bins.Sum();
                if (bins.Length < 1 || bins.Any(b => b < 0) || !(total > 0))
                {
                    throw new FormatException("particles: size=bins:p1,p2,... with nonnegative weights, not all zero");
                }
                binCdf = new Float[bins.Length + 1];
                for (int i = 0; i < bins.Length; ++i)
                {
                    binCdf[i + 1] = binCdf[i] + bins[i] / total;
                }
                sizeKind = SizeKind.Bins;
            }
            else if (size != "uniform")
            {
                throw new FormatException("particles: size is uniform, normal:mean,sd or bins:p1,p2,...");
            }

            string shapes = options.Get("shapes", "sphere:1");
            Float sphereWeight = 0, boxWeight = 0;
            foreach (string part in shapes.Split(','))
            {
                string[] kv = part.Split(':');
                Float probability = kv.Length > 1 ? Float.Parse(kv[1], CultureInfo.InvariantCulture) : 1;
                if (kv[0] == "sphere")
                {
                    sphereWeight += probability;
                }
                else if (kv[0] == "box")
                {
                    boxWeight += probability;
                }
                else
                {
                    throw new FormatException("particles: the shapes are sphere and box");
                }
            }
            if (!(sphereWeight + boxWeight > 0))
            {
                throw new FormatException("particles: shapes needs a positive probability");
            }
            boxProbability = boxWeight / (sphereWeight + boxWeight);

            string reject = options.Get("reject", "none");
            rejectKind = RejectKind.None;
            if (reject.StartsWith("prob:", StringComparison.Ordinal))
            {
                rejectKind = RejectKind.Probability;
                rejectValue = Float.Parse(reject.Substring(5), CultureInfo.InvariantCulture);
            }
            else if (reject.StartsWith("abssin:", StringComparison.Ordinal))
            {
                string[] p = reject.Substring(7).Split(',');
                rejectKind = RejectKind.AbsSin;
                rejectAxis = "xyz".IndexOf(p[0]);
                rejectFrequency = Float.Parse(p[1], CultureInfo.InvariantCulture);
                if (rejectAxis < 0)
                {
                    throw new FormatException("particles: reject=abssin:axis,frequency with the axis x, y or z");
                }
            }
            else if (reject.StartsWith("modular:", StringComparison.Ordinal))
            {
                rejectKind = RejectKind.Modular;
                rejectModulus = int.Parse(reject.Substring(8), CultureInfo.InvariantCulture);
                if (rejectModulus < 2)
                {
                    throw new FormatException("particles: reject=modular:n with n of at least 2");
                }
            }
            else if (reject != "none")
            {
                throw new FormatException("particles: reject is none, prob:p, abssin:axis,frequency or modular:n");
            }

            varyingWidth = false;
            lipschitzBound = 1;
            string gradient = options.Get("widthgradient", null);
            if (gradient != null)
            {
                Float[] g = gradient.Split(',').Select(s => Float.Parse(s, CultureInfo.InvariantCulture)).ToArray();
                if (g.Length != 6 || !(g[3] > 0) || !(g[4] >= g[3]) || !(g[5] > 0))
                {
                    throw new FormatException("particles: widthgradient=gx,gy,gz,wmin,wmax,extent with 0 < wmin <= wmax and a positive extent");
                }
                varyingWidth = true;
                widthGradient = new Vector3f(g[0], g[1], g[2]);
                widthMin = g[3];
                widthMax = g[4];
                widthExtent = g[5];
                // d(p) = w(p) g(p / w(p)), with g a 1-Lipschitz function of at most 2 sqrt(3) in magnitude over the 8 cells; its gradient is
                // grad w g + (I - p grad w^T / w)^T grad g
                Float gradientLength = Length(widthGradient);
                lipschitzBound = 1 + gradientLength * (2 * std.sqrt(3f) + widthExtent / widthMin);
            }
        }

        // The distribution function of the standard normal
        private static Float Phi(Float x)
        {
            return 0.5f * (1 + (Float)pbrt.Erf(x / std.sqrt(2f)));
        }

        // The inverse of Phi (Acklam's rational approximation, refined with two Newton steps)
        public static Float InversePhi(Float p)
        {
            if (p <= 0)
            {
                return -8;
            }
            if (p >= 1)
            {
                return 8;
            }
            Float[] a = { -3.969683028665376e+01f, 2.209460984245205e+02f, -2.759285104469687e+02f, 1.383577518672690e+02f, -3.066479806614716e+01f, 2.506628277459239e+00f };
            Float[] b = { -5.447609879822406e+01f, 1.615858368580409e+02f, -1.556989798598866e+02f, 6.680131188771972e+01f, -1.328068155288572e+01f };
            Float[] c = { -7.784894002430293e-03f, -3.223964580411365e-01f, -2.400758277161838e+00f, -2.549732539343734e+00f, 4.374664141464968e+00f, 2.938163982698783e+00f };
            Float[] d = { 7.784695709041462e-03f, 3.224671290700398e-01f, 2.445134137142996e+00f, 3.754408661907416e+00f };
            Float x;
            if (p < 0.02425f)
            {
                Float q = std.sqrt(-2 * std.log(p));
                x = (((((c[0] * q + c[1]) * q + c[2]) * q + c[3]) * q + c[4]) * q + c[5]) / ((((d[0] * q + d[1]) * q + d[2]) * q + d[3]) * q + 1);
            }
            else if (p > 1 - 0.02425f)
            {
                Float q = std.sqrt(-2 * std.log(1 - p));
                x = -(((((c[0] * q + c[1]) * q + c[2]) * q + c[3]) * q + c[4]) * q + c[5]) / ((((d[0] * q + d[1]) * q + d[2]) * q + d[3]) * q + 1);
            }
            else
            {
                Float q = p - 0.5f, r = q * q;
                x = (((((a[0] * r + a[1]) * r + a[2]) * r + a[3]) * r + a[4]) * r + a[5]) * q / (((((b[0] * r + b[1]) * r + b[2]) * r + b[3]) * r + b[4]) * r + 1);
            }
            for (int i = 0; i < 2; ++i)
            {
                Float e = Phi(x) - p;
                Float u = e * std.sqrt(2 * Pi) * std.exp(x * x / 2);
                x -= u / (1 + x * u / 2);
            }
            return x;
        }

        // The particle of a cell: its centre in cell units, its size (diameter), its shape and whether it is kept
        private struct CachedParticle
        {
            public long x, y, z;
            public int owner;
            public bool kept, box;
            public Float size;
            public Vector3f centre;
        }

        private static int nextOwner;
        private readonly int owner = System.Threading.Interlocked.Increment(ref nextOwner);
        [ThreadStatic] private static CachedParticle[] particleCache;
        private const int CacheSize = 4096;

        // (not in the paper) The cell of a particle, from a table of the last cells of the thread: the size of a cell may cost an inverse
        // normal distribution, and the same cells are asked for in many steps in a row
        private bool Cell(long qx, long qy, long qz, out Vector3f centre, out Float size, out bool box)
        {
            CachedParticle[] cache = particleCache;
            if (cache == null)
            {
                cache = particleCache = new CachedParticle[CacheSize];
            }
            ulong hash = unchecked((ulong)qx * 0x9E3779B97F4A7C15UL + (ulong)qy * 0xC2B2AE3D27D4EB4FUL + (ulong)qz * 0x165667B19E3779F9UL);
            int slot = (int)((hash ^ (hash >> 29)) % CacheSize);
            if (cache[slot].owner == owner && cache[slot].x == qx && cache[slot].y == qy && cache[slot].z == qz)
            {
                centre = cache[slot].centre;
                size = cache[slot].size;
                box = cache[slot].box;
                return cache[slot].kept;
            }
            bool kept = ComputeCell(qx, qy, qz, out centre, out size, out box);
            cache[slot].x = qx;
            cache[slot].y = qy;
            cache[slot].z = qz;
            cache[slot].owner = owner;
            cache[slot].kept = kept;
            cache[slot].box = box;
            cache[slot].size = size;
            cache[slot].centre = centre;
            return kept;
        }

        private bool ComputeCell(long qx, long qy, long qz, out Vector3f centre, out Float size, out bool box)
        {
            ulong state = SdfCellRandom.Seed(qx, qy, qz, seed, 8);
            Float xi1 = SdfCellRandom.Next(ref state), xi2 = SdfCellRandom.Next(ref state), xi3 = SdfCellRandom.Next(ref state);
            Float xi4 = SdfCellRandom.Next(ref state), xi5 = SdfCellRandom.Next(ref state), xi6 = SdfCellRandom.Next(ref state);
            centre = new Vector3f(qx + xi1, qy + xi2, qz + xi3);
            switch (sizeKind)
            {
                case SizeKind.Normal:
                    size = std.min(std.max(sizeMean + sizeDeviation * InversePhi(normalLow + xi4 * (normalHigh - normalLow)), sizeMin), sizeMax);
                    break;
                case SizeKind.Bins:
                    {
                        int bin = 0;
                        while (bin < bins.Length - 1 && xi4 >= binCdf[bin + 1])
                        {
                            ++bin;
                        }
                        Float fraction = binCdf[bin + 1] > binCdf[bin] ? (xi4 - binCdf[bin]) / (binCdf[bin + 1] - binCdf[bin]) : 0;
                        size = sizeMin + (bin + std.min(fraction, 1)) * (sizeMax - sizeMin) / bins.Length;
                        break;
                    }
                default:
                    size = sizeMin + xi4 * (sizeMax - sizeMin);
                    break;
            }
            box = xi6 < boxProbability;
            switch (rejectKind)
            {
                case RejectKind.Probability:
                    return xi5 < rejectValue;
                case RejectKind.AbsSin:
                    return xi5 < std.abs(std.sin(rejectFrequency * centre[rejectAxis] * width));
                case RejectKind.Modular:
                    {
                        Float half = rejectModulus / 2.0f;
                        return SdfCellRule.Mod(std.abs(qx), rejectModulus) < half && SdfCellRule.Mod(std.abs(qy), rejectModulus) < half &&
                               SdfCellRule.Mod(std.abs(qz), rejectModulus) < half;
                    }
            }
            return true;
        }

        public Float WidthAt(Vector3f p)
        {
            return varyingWidth ? std.min(std.max(width + Dot(widthGradient, p), widthMin), widthMax) : width;
        }

        public override Float Evaluate(Vector3f p)
        {
            Float w = WidthAt(p);
            Vector3f pw = p / w;
            long q0x = (long)std.floor(pw.x - 0.5f), q0y = (long)std.floor(pw.y - 0.5f), q0z = (long)std.floor(pw.z - 0.5f);
            Float best = Float.PositiveInfinity;
            for (int i = 0; i < 8; ++i)
            {
                if (Cell(q0x + (i & 1), q0y + ((i >> 1) & 1), q0z + ((i >> 2) & 1), out Vector3f centre, out Float size, out bool box))
                {
                    Vector3f v = pw - centre;
                    Float d = box ? SdfParticleDistance.Box(v, size / (2 * std.sqrt(3f))) : SdfParticleDistance.Sphere(v, size / 2);
                    best = std.min(best, d);
                }
            }
            // The particles outside of the 8 cells: their centres are at least m cells from p, with m the margin of p to the block
            Float m = std.min(std.min(std.min(pw.x - q0x, q0x + 2 - pw.x), std.min(pw.y - q0y, q0y + 2 - pw.y)), std.min(pw.z - q0z, q0z + 2 - pw.z));
            Float outside = m - sizeMax / 2;
            return w * std.min(best, outside);
        }

        // The distance to the nearest particle of the cells within `range` cells of p (for tests): what the 8 cells are compared with
        public Float ReferenceDistance(Vector3f p, int range)
        {
            Float w = WidthAt(p);
            Vector3f pw = p / w;
            long qx = (long)std.floor(pw.x), qy = (long)std.floor(pw.y), qz = (long)std.floor(pw.z);
            Float best = Float.PositiveInfinity;
            for (long z = qz - range; z <= qz + range; ++z)
            {
                for (long y = qy - range; y <= qy + range; ++y)
                {
                    for (long x = qx - range; x <= qx + range; ++x)
                    {
                        if (Cell(x, y, z, out Vector3f centre, out Float size, out bool box))
                        {
                            Vector3f v = pw - centre;
                            best = std.min(best, box ? SdfParticleDistance.Box(v, size / (2 * std.sqrt(3f))) : SdfParticleDistance.Sphere(v, size / 2));
                        }
                    }
                }
            }
            return w * best;
        }

        public override Float Lipschitz()
        {
            return lipschitzBound;
        }
    }

    // The lattice of particles of the agglomeration and the piling: the 27 cells about the cell of p, the particle of a cell at its centre
    // (or about it, with a jitter), each cell kept by the rule D(q)
    public sealed class SdfLatticeCloud : SdfNode
    {
        private readonly Float width;
        private readonly SdfParticleShape shape;
        private readonly Float radius, halfLength, jitter, boundingRadius;
        private readonly int axis;
        private readonly ulong seed;
        private readonly SdfCellRule rule;

        public SdfLatticeCloud(Float width, SdfParticleShape shape, Float radius, Float halfLength, int axis, Float jitter, ulong seed, SdfCellRule rule)
        {
            this.width = width;
            this.shape = shape;
            this.radius = radius;
            this.halfLength = halfLength;
            this.axis = axis;
            this.jitter = jitter;
            this.seed = seed;
            this.rule = rule;
            switch (shape)
            {
                case SdfParticleShape.Box:
                    boundingRadius = radius * std.sqrt(3f);
                    break;
                case SdfParticleShape.Cylinder:
                    boundingRadius = std.sqrt(radius * radius + halfLength * halfLength);
                    break;
                default:
                    boundingRadius = radius;
                    break;
            }
            if (!(width > 0) || !(radius > 0) || !(boundingRadius < 1) || jitter < 0 || jitter > 1)
            {
                throw new FormatException("lattice: the width and the size are positive, the bounding sphere of a particle is under one cell " +
                                          "(or the 27 cells cannot bound the particles outside of them), and the jitter is in [0, 1]");
            }
        }

        public SdfLatticeCloud(Float width, Float radius) : this(width, SdfParticleShape.Sphere, radius, 0, 2, 0, 0, null)
        {
        }

        // (not in the paper) The cells that a march asks for are the same ones for many steps in a row, and the rule of a cell is a walk of
        // a tree and its centre a hash: a table of the last cells of each thread (direct mapped; the values are those of the cell, so the
        // distances do not change) spares both
        private struct CachedCell
        {
            public long x, y, z;
            public int owner;
            public bool kept;
            public Vector3f centre;
        }

        private static int nextOwner;
        private readonly int owner = System.Threading.Interlocked.Increment(ref nextOwner);
        [ThreadStatic] private static CachedCell[] cellCache;
        private const int CacheSize = 4096;

        private unsafe bool CellCentre(long cx, long cy, long cz, Vector3f* centre)
        {
            CachedCell[] cache = cellCache;
            if (cache == null)
            {
                cache = cellCache = new CachedCell[CacheSize];
            }
            ulong hash = unchecked((ulong)cx * 0x9E3779B97F4A7C15UL + (ulong)cy * 0xC2B2AE3D27D4EB4FUL + (ulong)cz * 0x165667B19E3779F9UL);
            int slot = (int)((hash ^ (hash >> 29)) % CacheSize);
            if (cache[slot].owner == owner && cache[slot].x == cx && cache[slot].y == cy && cache[slot].z == cz)
            {
                *centre = cache[slot].centre;
                return cache[slot].kept;
            }
            bool kept = rule == null || rule.Holds(cx, cy, cz);
            *centre = new Vector3f(cx + 0.5f, cy + 0.5f, cz + 0.5f);
            if (kept && jitter > 0)
            {
                ulong state = SdfCellRandom.Seed(cx, cy, cz, seed, 3);
                *centre = *centre + jitter * new Vector3f(SdfCellRandom.Next(ref state) - 0.5f, SdfCellRandom.Next(ref state) - 0.5f, SdfCellRandom.Next(ref state) - 0.5f);
            }
            cache[slot].x = cx;
            cache[slot].y = cy;
            cache[slot].z = cz;
            cache[slot].owner = owner;
            cache[slot].kept = kept;
            cache[slot].centre = *centre;
            return kept;
        }

        // The distance in cell units about the cell of the scaled point
        public unsafe Float Scaled(Vector3f pw)
        {
            long qx = (long)std.floor(pw.x), qy = (long)std.floor(pw.y), qz = (long)std.floor(pw.z);
            Float best = Float.PositiveInfinity;
            for (int k = -1; k <= 1; ++k)
            {
                for (int j = -1; j <= 1; ++j)
                {
                    for (int i = -1; i <= 1; ++i)
                    {
                        long cx = qx + i, cy = qy + j, cz = qz + k;
                        Vector3f centre;
                        if (!CellCentre(cx, cy, cz, &centre))
                        {
                            continue;
                        }
                        Vector3f v = pw - centre;
                        Float d;
                        switch (shape)
                        {
                            case SdfParticleShape.Box:
                                d = SdfParticleDistance.Box(v, radius);
                                break;
                            case SdfParticleShape.Cylinder:
                                d = SdfParticleDistance.Cylinder(v, radius, halfLength, axis);
                                break;
                            default:
                                d = SdfParticleDistance.Sphere(v, radius);
                                break;
                        }
                        best = std.min(best, d);
                    }
                }
            }
            // The particles outside of the 27 cells have their centres at least m cells away, m the margin to the block (at least one)
            Float m = std.min(std.min(std.min(pw.x - (qx - 1), qx + 2 - pw.x), std.min(pw.y - (qy - 1), qy + 2 - pw.y)), std.min(pw.z - (qz - 1), qz + 2 - pw.z));
            return std.min(best, m - boundingRadius);
        }

        public override Float Evaluate(Vector3f p)
        {
            return width * Scaled(p / width);
        }

        public Float Width()
        {
            return width;
        }

        public override Float Lipschitz()
        {
            return 1;
        }
    }

    // Particle piling: the lattice of the largest spheres seen through p' = R p + P(p) N(p), a map that is the identity on topology, so the
    // grains stay apart without any test (equation 14)
    public sealed class SdfPiling : SdfNode
    {
        private readonly SdfLatticeCloud lattice;
        private readonly Float[] rotation;
        private readonly Float amplitude, noiseCell;
        private readonly bool deformed;
        private readonly Float convexity0, convexityMin, convexityMax;
        private readonly Vector3f convexityGradient;
        private readonly ulong seed;
        private readonly Float lipschitz;
        private const Float KernelSlope = 1.7171f;  // the largest slope of (1 - t^2)^3 per unit of its radius: 6 t (1 - t^2)^2 at t = 1 / sqrt(5)

        public SdfPiling(Float width, Float radius, Vector3f rotationDegrees, Float amplitude, Float noiseCell, Float convexity0,
                         Vector3f convexityGradient, Float convexityMin, Float convexityMax, Float extent, ulong seed)
        {
            lattice = new SdfLatticeCloud(width, radius);
            this.amplitude = amplitude;
            this.noiseCell = noiseCell;
            this.convexity0 = convexity0;
            this.convexityGradient = convexityGradient;
            this.convexityMin = convexityMin;
            this.convexityMax = convexityMax;
            this.seed = seed;
            deformed = amplitude != 0;
            Float rx = rotationDegrees.x * Pi / 180, ry = rotationDegrees.y * Pi / 180, rz = rotationDegrees.z * Pi / 180;
            Float cx = std.cos(rx), sx = std.sin(rx), cy = std.cos(ry), sy = std.sin(ry), cz = std.cos(rz), sz = std.sin(rz);
            // R = Rz Ry Rx
            rotation = new Float[]
            {
                cz * cy, cz * sy * sx - sz * cx, cz * sy * cx + sz * sx,
                sz * cy, sz * sy * sx + cz * cx, sz * sy * cx - cz * sx,
                -sy, cy * sx, cy * cx
            };
            Float bound = 1;
            if (deformed)
            {
                if (!(noiseCell > 0))
                {
                    throw new FormatException("piling: noisecell must be positive");
                }
                Float kernelRadius = 0.5f * noiseCell;
                // N has at most 8 impulses within the radius of p, each a vector of length at most sqrt(3) times a kernel of value at most 1
                Float noiseJacobian = 8 * std.sqrt(3f) * KernelSlope / kernelRadius;
                Float noiseMagnitude = 8 * std.sqrt(3f);
                Float largestConvexity = std.max(std.abs(convexityMin), std.abs(convexityMax));
                bound = 1 + std.abs(amplitude) * (largestConvexity * noiseJacobian + Length(convexityGradient) * noiseMagnitude);
                if (Length(convexityGradient) > 0 && !(extent > 0))
                {
                    throw new FormatException("piling: a convexity that varies needs the extent");
                }
            }
            lipschitz = bound;
        }

        // The vector noise N(p): a sparse convolution of random impulses with a smooth kernel of radius half a cell
        private Vector3f Noise(Vector3f p)
        {
            Vector3f pc = p / noiseCell;
            long q0x = (long)std.floor(pc.x - 0.5f), q0y = (long)std.floor(pc.y - 0.5f), q0z = (long)std.floor(pc.z - 0.5f);
            Float nx = 0, ny = 0, nz = 0;
            for (int i = 0; i < 8; ++i)
            {
                long qx = q0x + (i & 1), qy = q0y + ((i >> 1) & 1), qz = q0z + ((i >> 2) & 1);
                ulong state = SdfCellRandom.Seed(qx, qy, qz, seed ^ 0x51ED2701UL, 6);
                Vector3f impulse = new Vector3f(qx + SdfCellRandom.Next(ref state), qy + SdfCellRandom.Next(ref state), qz + SdfCellRandom.Next(ref state));
                Float t2 = LengthSquared(pc - impulse) / 0.25f;
                if (t2 >= 1)
                {
                    SdfCellRandom.Next(ref state);
                    SdfCellRandom.Next(ref state);
                    SdfCellRandom.Next(ref state);
                    continue;
                }
                Float kernel = (1 - t2) * (1 - t2) * (1 - t2);
                nx += (2 * SdfCellRandom.Next(ref state) - 1) * kernel;
                ny += (2 * SdfCellRandom.Next(ref state) - 1) * kernel;
                nz += (2 * SdfCellRandom.Next(ref state) - 1) * kernel;
            }
            return new Vector3f(nx, ny, nz);
        }

        public Vector3f Map(Vector3f p)
        {
            Vector3f r = new Vector3f(rotation[0] * p.x + rotation[1] * p.y + rotation[2] * p.z,
                                        rotation[3] * p.x + rotation[4] * p.y + rotation[5] * p.z,
                                        rotation[6] * p.x + rotation[7] * p.y + rotation[8] * p.z);
            if (!deformed)
            {
                return r;
            }
            Float convexity = std.min(std.max(convexity0 + Dot(convexityGradient, p), convexityMin), convexityMax);
            return r + amplitude * convexity * Noise(p);
        }

        public override Float Evaluate(Vector3f p)
        {
            return lattice.Width() * lattice.Scaled(Map(p) / lattice.Width());
        }

        public override Float Lipschitz()
        {
            return lipschitz;
        }
    }

    // The point p' = p T(p), T = A D(p), of the supplement's section 1.3 (the multi-phase particle cloud)
    public sealed class SdfTurbulence : SdfNode
    {
        private readonly SdfNode child;
        private readonly Float[] a;
        private readonly Float lipschitz;

        public SdfTurbulence(SdfNode child, Float[] a, Float extent)
        {
            this.child = child;
            this.a = a;
            Float frobenius = std.sqrt(a.Sum(v => v * v));
            // |J| <= |T| + |p| |dT|: |T| <= |A|_F * 3 (|D|_F <= 3), and |dT| <= sqrt(3) |A|_F by the structure of D (each entry depends on one coordinate).
            // The bound of the paper (3 for the matrix of ones) holds for a T that does not depend on p.
            lipschitz = child.Lipschitz() * frobenius * (3 + std.sqrt(3f) * extent);
        }

        public Vector3f Map(Vector3f p)
        {
            Float sx = std.sin(p.x), sy = std.sin(p.y), sz = std.sin(p.z);
            Float[] d = { sy, sz, sx, sz, sx, sy, sx, sy, sz };
            Float[] t = new Float[9];
            for (int i = 0; i < 3; ++i)
            {
                for (int j = 0; j < 3; ++j)
                {
                    t[3 * i + j] = a[3 * i] * d[j] + a[3 * i + 1] * d[3 + j] + a[3 * i + 2] * d[6 + j];
                }
            }
            return new Vector3f(p.x * t[0] + p.y * t[3] + p.z * t[6], p.x * t[1] + p.y * t[4] + p.z * t[7], p.x * t[2] + p.y * t[5] + p.z * t[8]);
        }

        public override Float Evaluate(Vector3f p)
        {
            return child.Evaluate(Map(p));
        }

        public override Float Lipschitz()
        {
            return lipschitz;
        }

        public override bool IsRigorous()
        {
            return child.IsRigorous();
        }
    }

    // The domain warp h(p) of equation 3
    public sealed class SdfDomainWarp : SdfNode
    {
        private readonly SdfNode child;
        private readonly Vector3f amplitude;
        private readonly Float frequency;
        private readonly bool noise;
        private readonly Float lipschitz;

        public SdfDomainWarp(SdfNode child, Vector3f amplitude, Float frequency, bool noise)
        {
            this.child = child;
            this.amplitude = amplitude;
            this.frequency = frequency;
            this.noise = noise;
            Float largest = std.max(std.abs(amplitude.x), std.max(std.abs(amplitude.y), std.abs(amplitude.z)));
            // The sine warp has a permutation-like Jacobian with entries a f cos(): norm at most f max|a|. The noise warp has rows a_c f grad n_c: at most
            // f |a| times the largest gradient of the noise (measured, with a margin, as for the noise displacement of the SDF language).
            Float warp = noise ? frequency * Length(amplitude) * SdfNoiseDisplacement.NoiseGradientBound : frequency * largest;
            lipschitz = child.Lipschitz() * (1 + warp);
        }

        public override Float Evaluate(Vector3f p)
        {
            Vector3f h;
            if (noise)
            {
                h = new Vector3f(amplitude.x * pbrt.Noise(frequency * p.x, frequency * p.y, frequency * p.z),
                                  amplitude.y * pbrt.Noise(frequency * p.x + 31.416f, frequency * p.y + 47.853f, frequency * p.z + 12.793f),
                                  amplitude.z * pbrt.Noise(frequency * p.x + 73.156f, frequency * p.y + 11.371f, frequency * p.z + 59.617f));
            }
            else
            {
                h = new Vector3f(amplitude.x * std.sin(frequency * p.y), amplitude.y * std.sin(frequency * p.z), amplitude.z * std.sin(frequency * p.x));
            }
            return child.Evaluate(p + h);
        }

        public override Float Lipschitz()
        {
            return lipschitz;
        }

        public override bool IsRigorous()
        {
            return child.IsRigorous() && !noise;
        }
    }

    // a + c b
    public sealed class SdfWeightedSum : SdfNode
    {
        private readonly SdfNode a, b;
        private readonly Float c;

        public SdfWeightedSum(SdfNode a, SdfNode b, Float c)
        {
            this.a = a;
            this.b = b;
            this.c = c;
        }

        public override Float Evaluate(Vector3f p)
        {
            return a.Evaluate(p) + c * b.Evaluate(p);
        }

        public override Float Lipschitz()
        {
            return a.Lipschitz() + std.abs(c) * b.Lipschitz();
        }

        public override bool IsRigorous()
        {
            return a.IsRigorous() && b.IsRigorous();
        }
    }

    public static class SdfMultiscale
    {
        private static string F(Float value)
        {
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        private static Float Num(List<object> a, int index, string function)
        {
            if (index >= a.Count || !(a[index] is Float))
            {
                throw new FormatException(function + ": argument " + (index + 1) + " must be a number");
            }
            return (Float)a[index];
        }

        private static string Str(List<object> a, int index, string function, string fallback)
        {
            if (index >= a.Count)
            {
                if (fallback != null)
                {
                    return fallback;
                }
                throw new FormatException(function + ": argument " + (index + 1) + " must be a string");
            }
            if (!(a[index] is string))
            {
                throw new FormatException(function + ": argument " + (index + 1) + " must be a string");
            }
            return (string)a[index];
        }

        private static SdfNode Shape(List<object> a, int index, string function)
        {
            if (index >= a.Count || !(a[index] is SdfNode))
            {
                throw new FormatException(function + ": argument " + (index + 1) + " must be a shape");
            }
            return (SdfNode)a[index];
        }

        private static void Count(List<object> a, string function, int minimum, int maximum)
        {
            if (a.Count < minimum || a.Count > maximum)
            {
                throw new FormatException(function + " takes " + (minimum == maximum ? minimum.ToString() : minimum + " to " + maximum) + " arguments");
            }
        }

        // u(g) of the fibres: (sin x cos y + sin y cos z + sin z cos x + w)^2 of a point given by three linear expressions
        private static string Gyroid(string x, string y, string z, string shift)
        {
            return "(sin(" + x + ")*cos(" + y + ")+sin(" + y + ")*cos(" + z + ")+sin(" + z + ")*cos(" + x + ")" + shift + ")";
        }

        // Creates the field of a function of this file, or returns null when the name is not one of them
        public static SdfNode TryCreate(string name, List<object> a)
        {
            switch (name)
            {
                case "particles":
                    Count(a, name, 3, 4);
                    return new SdfParticleCloud(Num(a, 0, name), Num(a, 1, name), Num(a, 2, name), new SdfOptions(Str(a, 3, name, "")));
                case "lattice":
                    {
                        Count(a, name, 3, 5);
                        string shape = Str(a, 1, name, null);
                        SdfOptions options = new SdfOptions(a.Count > 3 && a[a.Count - 1] is string ? (string)a[a.Count - 1] : "");
                        options.CheckKnown("lattice", "seed", "jitter", "rule", "axis");
                        Float halfLength = a.Count > 3 && a[3] is Float ? (Float)a[3] : 0;
                        SdfParticleShape kind = shape == "box" ? SdfParticleShape.Box : (shape == "cylinder" ? SdfParticleShape.Cylinder : SdfParticleShape.Sphere);
                        if (shape != "sphere" && shape != "box" && shape != "cylinder")
                        {
                            throw new FormatException("lattice: the shapes are sphere, box and cylinder");
                        }
                        if (kind == SdfParticleShape.Cylinder && !(halfLength > 0))
                        {
                            throw new FormatException("lattice: a cylinder needs its half length (the fourth argument)");
                        }
                        string axis = options.Get("axis", "z");
                        string rule = options.Get("rule", null);
                        return new SdfLatticeCloud(Num(a, 0, name), kind, Num(a, 2, name), halfLength, std.max("xyz".IndexOf(axis), 0), options.Number("jitter", 0),
                                                   (ulong)options.Number("seed", 0), rule == null ? null : new SdfCellRule(rule));
                    }
                case "piling":
                    {
                        Count(a, name, 3, 3);
                        SdfOptions options = new SdfOptions(Str(a, 2, name, ""));
                        options.CheckKnown("piling", "seed", "rotation", "amplitude", "noisecell", "convexity", "extent");
                        Float[] rotation = options.Numbers("rotation", 0, 0, 0);
                        Float[] convexity = options.Numbers("convexity", 1, 0, 0, 0, 0, 1);
                        if (rotation.Length != 3 || convexity.Length != 6)
                        {
                            throw new FormatException("piling: rotation=rx,ry,rz and convexity=c0,gx,gy,gz,cmin,cmax");
                        }
                        Float w = Num(a, 0, name);
                        return new SdfPiling(w, Num(a, 1, name), new Vector3f(rotation[0], rotation[1], rotation[2]), options.Number("amplitude", 0),
                                             options.Number("noisecell", 2 * w), convexity[0], new Vector3f(convexity[1], convexity[2], convexity[3]),
                                             convexity[4], convexity[5], options.Number("extent", 0), (ulong)options.Number("seed", 0));
                    }
                case "turbulence":
                    {
                        Count(a, name, 11, 11);
                        Float[] matrix = new Float[9];
                        for (int i = 0; i < 9; ++i)
                        {
                            matrix[i] = Num(a, 1 + i, name);
                        }
                        return new SdfTurbulence(Shape(a, 0, name), matrix, Num(a, 10, name));
                    }
                case "warp":
                    {
                        Count(a, name, 5, 6);
                        string kind = Str(a, 5, name, "sin");
                        if (kind != "sin" && kind != "noise")
                        {
                            throw new FormatException("warp: the kind is \"sin\" or \"noise\"");
                        }
                        return new SdfDomainWarp(Shape(a, 0, name), new Vector3f(Num(a, 1, name), Num(a, 2, name), Num(a, 3, name)), Num(a, 4, name), kind == "noise");
                    }
                case "formula":
                    Count(a, name, 2, 2);
                    return new SdfFormula(Str(a, 0, name, null), Num(a, 1, name));
                case "sum":
                    Count(a, name, 3, 3);
                    return new SdfWeightedSum(Shape(a, 0, name), Shape(a, 1, name), Num(a, 2, name));
                case "gyroid1d":
                    {
                        Count(a, name, 1, 1);
                        string eta = F(Num(a, 0, name));
                        return new SdfFormula("(sin(" + eta + "*x)+sin(" + eta + "*y)+sin(" + eta + "*z))/" + eta, 1);
                    }
                case "gyroid3d":
                    {
                        Count(a, name, 3, 3);
                        Float eta = Num(a, 0, name), k = 2 * Pi / Num(a, 1, name);
                        string s = F(k * eta);
                        return new SdfFormula(Gyroid(s + "*x", s + "*y", s + "*z", "+" + F(Num(a, 2, name))) + "/" + F(eta), 1);
                    }
                case "gyroid5d":
                    {
                        Count(a, name, 5, 5);
                        Float eta = Num(a, 0, name);
                        string kx = F(2 * Pi / Num(a, 1, name) * eta), ky = F(2 * Pi / Num(a, 2, name) * eta), kz = F(2 * Pi / Num(a, 3, name) * eta);
                        return new SdfFormula(Gyroid(kx + "*x", ky + "*y", kz + "*z", "+" + F(Num(a, 4, name))) + "/" + F(eta), 1);
                    }
                case "fibers":
                    {
                        // The union of sets of fibres parallel to the y axis, rotated by theta about it (Appendix B and the supplement's equations 25 to 27):
                        // min over theta of u(T p eta) + u(T (y, y, y) eta), u = (gyroid + w)^2, over eta. The squares are zero on the fibres, so the
                        // surface is where the value is `thickness` (the tolerance of the sphere tracing of the paper).
                        if (a.Count < 4)
                        {
                            throw new FormatException("fibers takes eta, w, thickness and at least one angle");
                        }
                        Float eta = Num(a, 0, name), shift = Num(a, 1, name), thickness = Num(a, 2, name);
                        string expression = null;
                        for (int i = 3; i < a.Count; ++i)
                        {
                            Float theta = Num(a, i, name) * Pi / 180, c = std.cos(theta), s = std.sin(theta);
                            string x = F(eta * c) + "*x+" + F(eta * s) + "*z", y = F(eta) + "*y", z = F(-eta * s) + "*x+" + F(eta * c) + "*z";
                            string tx = F(eta * c) + "*y+" + F(eta * s) + "*y", tz = F(-eta * s) + "*y+" + F(eta * c) + "*y";
                            string term = "sq" + Gyroid(x, y, z, "+" + F(shift)) + "+sq" + Gyroid(tx, y, tz, "+" + F(shift));
                            expression = expression == null ? "(" + term + ")" : "min(" + expression + ",(" + term + "))";
                        }
                        return new SdfFormula("(" + expression + ")/" + F(eta) + "-" + F(thickness), 1);
                    }
                case "porous":
                    {
                        Count(a, name, 29, 29);
                        Float eta = Num(a, 0, name), epsilon = Num(a, 1, name);
                        string[][] rows = new string[3][];
                        for (int m = 0; m < 3; ++m)
                        {
                            rows[m] = new string[3];
                            for (int r = 0; r < 3; ++r)
                            {
                                rows[m][r] = F(eta * Num(a, 2 + 9 * m + 3 * r, name)) + "*x+" + F(eta * Num(a, 3 + 9 * m + 3 * r, name)) + "*y+" +
                                             F(eta * Num(a, 4 + 9 * m + 3 * r, name)) + "*z";
                            }
                        }
                        string v1 = "sq" + Gyroid(rows[0][0], rows[0][1], rows[0][2], "");
                        string w2 = "sq(sin(" + rows[1][0] + ")*sin(" + rows[1][1] + ")+sin(" + rows[1][1] + ")*sin(" + rows[1][2] + ")+sin(" + rows[1][2] + ")*sin(" + rows[1][0] + "))";
                        string v3 = "sq" + Gyroid(rows[2][0], rows[2][1], rows[2][2], "");
                        return new SdfFormula("(" + v1 + "+" + w2 + "*" + v3 + "-" + F(epsilon) + ")/" + F(eta), 1);
                    }
                default:
                    return null;
            }
        }
    }
}
