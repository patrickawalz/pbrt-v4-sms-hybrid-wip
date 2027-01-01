// (not in pbrt-v4) sdfshape.cs
//
// Shape "sdf": a surface defined by a signed distance field (see sdf.cs), the counterpart of OctaneRender's Vectron. Rays are
// intersected by sphere tracing inside a user supplied box, in double precision and in object space, with the over-relaxation of
// Keinert et al. (Enhanced Sphere Tracing, 2014) and a Newton polish of the hit. The surface is the zero set; the field is
// negative inside, so the shape is a closed volume boundary for the boundary stack (mediumpriority, material volumes) and an
// area light shape (uniform sampling by area, see sdfsampling.cs).
//
//   Shape "sdf" "string sdf" "smoothunion(sphere(1), translate(box(.5,.5,.5), 1,0,0), .3)"
//         "point3 pmin" [-2 -2 -2] "point3 pmax" [3 2 2]
//
// The box may be left out: the field then gives its own (SdfNode.Bounds), which every primitive with an end and the operators over
// them know. Any other field with an end is carved for its box from the sphere of "float carveradius" (10) about the origin
// (Sphere Carving, sdfcarving.cs). A field with a part without end (a plane, an unlimited repeat), a fractal or a mesh needs the
// box. "bool carve" (false) carves a convex bound of "integer carveplanes" (20) planes around the object inside the box and
// replaces the field by the distance to it outside of it, which is cheaper for a costly field ("float carvethreshold", 0.05 of the
// size of the box, is the distance from the surface at which the carving stops; "integer carvespheres", 4000, its budget).
// "string carveuse" chooses what the bound is used for: "clip" (the default: rays are cut to the bound like to the box, with no
// cost for an evaluation) or "proxy" (the paper: the field becomes the distance to the bound outside of it, at the cost of the
// planes for every evaluation; slower than "clip" in the renders that were timed, and slower than no carving for a cheap field).
// "integer carvehulls" (1) cuts the bound into up to that many convex pieces (the approximate convex decomposition of the paper),
// which fits an object with holes or with separate parts more closely.
//
// Optional: "float epsilon" (the hit tolerance relative to the box, 1e-8), "integer maxsteps" (32768), "float relaxation" (1.2, 1
// is plain sphere tracing), "float lipschitz" (a factor on the Lipschitz bound that shortens the steps, 1), "string uvmapping"
// ("spherical", "cylindrical", "planar", "box", "native": the (u, v) of the shape itself, for the sheets and curve tubes), "integer tessellation" (the cells along the longest side of the box used to find
// the surface for light sampling, 64), "integer areasubdivisions" (3) and "bool analyticgradient" (false: normals from the
// closed-form gradients of the nodes instead of a central difference) and "float normalfootprint" (0: the angle of a pixel in
// radians, which makes the offset of a normal's central difference grow with the distance of the hit along its ray).
// "float hitfootprint" (0) is the same angle for the tolerance of a hit: a ray stops once the surface is nearer than that times the
// distance along the ray. "integer dda" (0) makes a grid of that many cells along the longest side of the box, marks the cells
// that the surface may cross (by the Lipschitz bound of the field), and walks rays through it cell by cell so that the field is
// only asked in the marked ones (it needs a field whose bound is proven). "bool cull" (false) compiles a chain of plain unions
// with eight or more operands as a bounding volume hierarchy, so that the operands that are too far to matter are not evaluated.
// "bool sloperelaxation" (false) chooses the relaxation factor of each step from how the distance changed over the last one, up to
// "relaxation" (try 2), instead of using "relaxation" for every step. "bool warpbounds" (false) gives twists and bends a Lipschitz
// bound that depends on the distance from their axis, for longer steps near it.
// "integer proxies" (0) puts a proxy around every part of at least that many nodes that has a box and sits below nothing but
// unions, intersections, subtractions and transforms: away from its box such a part answers with the distance to the box.
// Below a smooth union a proxy keeps the field of its part out to the widths of the blends above it, which leaves the solid as
// it is.
// "bool legacyphases" (false) makes the multiphase functions build the nodes of sdfphases.cs instead of the bundles of ordinary
// fields of sdfphasetree.cs (the textures "sdftouch" and "sdflabel" take it too).
// "bool raybounds" (false) lets a ray step by the bound of the field along its own direction, found once for each stretch of
// the ray: for a twist or a bend that is the plain bound of the child for rays across the axis.
// "bool prunehierarchy" (true, with "prune") cuts the fields of the cells down level by level, from blocks of cells to the cells,
// instead of every cell from the whole field.
// "bool prune" (false, needs "dda") gives every marked cell of the grid a field of its own with only the operands of the unions,
// intersections and blends that can matter inside the cell, which is what rays and normals then ask there.

using System;
using System.Collections.Generic;

namespace pbrt
{

    // SdfUvMapping Definition
    public enum SdfUvMapping
    {
        Spherical,
        Cylindrical,
        Planar,
        Box,
        PlanarYZ,
        PlanarXZ,
        Native
    }

    // SdfShapeOptions Definition
    public sealed class SdfShapeOptions
    {
        // The distance from the surface at which a ray has arrived, relative to the size of the shape: what the values of the
        // field can resolve at the precision of Float
        public Float epsilon = 64 * MachineEpsilon;
        public int maxSteps = 32768;
        // The bisections that find the longest safe step of a local bound (SdfShape.StepBound)
        public int stepBisections = 5;
        public Float relaxation = 1.2f;
        public Float validation = 2;
        public Float lipschitzFactor = 1;
        public SdfUvMapping uvMapping = SdfUvMapping.Spherical;
        // For the "native" mapping, the shape itself (before it is compiled), which gives its own (u, v)
        public SdfNode nativeUvNode;
        public int tessellation = 64;
        public int areaSubdivisions = 3;
        // Whether an area light picks its sample points in proportion to the importance of the triangles for the receiving point
        // (otherwise uniformly by area)
        public bool importanceSampling = true;
        // Whether normals and the Newton polish use the closed-form gradients of the nodes (SdfNode.AnalyticGradient) instead of a
        // central difference of the whole field
        public bool analyticGradient = true;
        // The angle of a pixel in radians: the offset of the central difference of a normal is this times the distance of the hit
        // along its ray (0 keeps the fixed small offset)
        public Float normalFootprint = 0;
        // Convex volumes whose union holds the surface, each given by planes of four numbers (n . p <= offset inside): rays are
        // cut to them like to the box (null for none)
        public Float[][] clipHulls = null;
        // The angle of a pixel in radians: a ray stops once the surface is nearer than this times the distance along the ray (0
        // keeps the fixed tolerance)
        public Float hitFootprint = 0;
        // The number of cells along the longest side of the box of a grid of the cells that the surface may cross, which rays
        // walk to skip the others (0 for no grid)
        public int ddaResolution = 0;
        // With the grid: a cut-down field for each of its cells, with only the operands that matter there (and whether these are
        // compiled)
        public bool prune = false;
        // Whether the relaxation factor of a step comes from how the distance changed over the last step, up to "relaxation",
        // instead of being "relaxation" for every step
        public bool slopeRelaxation = false;
        // Whether a ray steps by the bound of the field along its own direction (SdfNode.RayLipschitz) where that is smaller
        public bool rayBounds = false;
        // Whether a field that is a union of convex solids is traced with the steps of MarchConvex
        public bool convexSteps = true;
        // Whether the shape counts the values that marching asks for (SdfShape.marchEvaluations): for tests, since the count is
        // one place in memory that every thread would write to
        public bool countEvaluations = false;
        public bool pruneCompile = true;
        // Whether a step uses the bound of the field over its own ball (SdfNode.Lipschitz(center, radius)) instead of the bound of the
        // whole field: 1 yes, 0 no, -1 (the default) yes unless its gain in step length is less than the cost of the bound calls of a step (LocalBoundGainMargin)
        public int localBoundMode = -1;
        public const Float LocalBoundGainMargin = 3.0f;
        // The number of hits in a cell after which the field of the cell is compiled
        public int pruneCompileHits = 16;
        // Whether the fields of the cells are cut down level by level: a block of cells first, then each half of it along every
        // axis from the field of the block, down to the cells
        public bool pruneHierarchy = true;
    }

    // SdfShape Definition
    public sealed unsafe class SdfShape : Shape
    {
        // SdfShape Public Methods
        public SdfShape(Transform renderFromObject, Transform objectFromRender, bool reverseOrientation, SdfNode field,
                        Point3f lower, Point3f upper, SdfShapeOptions options)
        {
            this.renderFromObject = renderFromObject;
            this.objectFromRender = objectFromRender;
            this.reverseOrientation = reverseOrientation;
            transformSwapsHandedness = renderFromObject.SwapsHandedness();
            this.field = field;
            this.options = options;
            this.lower = new Vector3f(lower.x, lower.y, lower.z);
            this.upper = new Vector3f(upper.x, upper.y, upper.z);
            lipschitz = field.Lipschitz() * options.lipschitzFactor;
            localBounds = field.HasLocalBounds() && (options.localBoundMode > 0 || (options.localBoundMode < 0 && !LocalBoundCostsTooMuch()));
            rigorousField = field.IsRigorous();
            int parts = field.ConvexParts();
            convexParts = rigorousField && parts <= 64 ? parts : 0;
            if (convexParts > 0)
            {
                List<SdfNode> partNodes = new List<SdfNode>();
                field.ConvexPartFields(partNodes, (SdfNode part) => part);
                convexFields = new SdfNode[partNodes.Count];
                for (int k = 0; k < partNodes.Count; ++k)
                {
                    convexFields[k] = partNodes.Count == 1 ? partNodes[k] : SdfCompiledNode.Compile(partNodes[k]);
                }
                convexParts = convexFields.Length;
            }
            Vector3f extent = this.upper - this.lower;
            scale = Length(extent);
            epsilon = options.epsilon * scale;
            gradientStep = SdfNode.DifferenceStep * scale;
            objectFromRenderMatrix = Matrix3x4(objectFromRender);
            renderFromObjectMatrix = Matrix3x4(renderFromObject);
            if (options.ddaResolution > 0 && rigorousField)
            {
                if (options.prune && options.pruneHierarchy && options.lipschitzFactor == 1)
                {
                    PruneBlocks(options.ddaResolution, options.pruneCompile);
                }
                else
                {
                    BuildCells(options.ddaResolution);
                    if (options.prune)
                    {
                        PruneCells(options.pruneCompile);
                    }
                }
            }
        }

        private static Float[] Matrix3x4(Transform t)
        {
            SquareMatrix4 m = t.GetMatrix();
            Float[] r = new Float[12];
            for (int i = 0; i < 3; ++i)
            {
                for (int j = 0; j < 4; ++j)
                {
                    r[4 * i + j] = m[i][j];
                }
            }
            return r;
        }

        public SdfNode Field()
        {
            return field;
        }

        public override Bounds3f Bounds()
        {
            return renderFromObject.Apply(new Bounds3f(new Point3f((Float)lower.x, (Float)lower.y, (Float)lower.z),
                                                       new Point3f((Float)upper.x, (Float)upper.y, (Float)upper.z)));
        }

        public override DirectionCone NormalBounds()
        {
            return DirectionCone.EntireSphere();
        }

        // Sphere tracing

        // Traces a ray between the distances u0 and u1. With the convex volumes of a carved bound (options.clipHulls) only the
        // parts of the ray inside one of them are traced, from the nearest on: the surface is inside their union.
        private bool March(Vector3f o, Vector3f w, Float u0, Float u1, bool polish, Float* uHit)
        {
            Float[][] hulls = options.clipHulls;
            if (hulls == null)
            {
                return MarchCells(o, w, u0, u1, polish, uHit);
            }
            int count = 0;
            Span<Float> from = stackalloc Float[hulls.Length];
            Span<Float> to = stackalloc Float[hulls.Length];
            for (int h = 0; h < hulls.Length; ++h)
            {
                Float[] planes = hulls[h];
                Float near = u0, far = u1;
                for (int i = 0; i < planes.Length && near <= far; i += 4)
                {
                    Float along = planes[i] * w.x + planes[i + 1] * w.y + planes[i + 2] * w.z;
                    Float room = planes[i + 3] - (planes[i] * o.x + planes[i + 1] * o.y + planes[i + 2] * o.z);
                    if (along > 0)
                    {
                        far = std.min(far, room / along);
                    }
                    else if (along < 0)
                    {
                        near = std.max(near, room / along);
                    }
                    else if (room < 0)
                    {
                        far = near - 1;
                    }
                }
                if (near <= far)
                {
                    // Kept in the order of their start
                    int at = count++;
                    while (at > 0 && from[at - 1] > near)
                    {
                        from[at] = from[at - 1];
                        to[at] = to[at - 1];
                        --at;
                    }
                    from[at] = near;
                    to[at] = far;
                }
            }
            for (int i = 0; i < count; )
            {
                // Spans that overlap are traced as one
                Float near = from[i], far = to[i];
                for (++i; i < count && from[i] <= far; ++i)
                {
                    far = std.max(far, to[i]);
                }
                if (MarchCells(o, w, near, far, polish, uHit))
                {
                    return true;
                }
            }
            *uHit = 0;
            return false;
        }

        // Traces a ray given in object space with a unit direction between the distances u0 and u1; returns the distance of the hit.
        // Over-relaxed sphere tracing (Keinert et al. 2014): a step is omega times the radius of the safe sphere, and when the new
        // sphere does not overlap the previous one the step is taken back to the unrelaxed one. The step is signed, so a step that
        // overshoots the surface is followed by one that comes back, from either side of the surface.
        // Traces a ray between u0 and u1 through the grid of cells that the surface may cross (options.ddaResolution): the cells
        // along the ray are walked one by one, as in the traversal of a voxel grid by Amanatides and Woo, and only the runs of
        // cells that may hold the surface are traced, from the nearest on. The others cost no value of the field.
        private bool MarchCells(Vector3f o, Vector3f w, Float u0, Float u1, bool polish, Float* uHit)
        {
            if (occupied == null)
            {
                return MarchSpan(o, w, u0, u1, polish, uHit);
            }
            *uHit = 0;
            // The cell of the point a little way into the span, and for each axis the distance at which the ray leaves it
            Vector3f start = o + w * (u0 + 1e-5f * (u1 - u0));
            int ix = std.min(std.max((int)std.floor((start.x - lower.x) / cellSize.x), 0), cellsX - 1);
            int iy = std.min(std.max((int)std.floor((start.y - lower.y) / cellSize.y), 0), cellsY - 1);
            int iz = std.min(std.max((int)std.floor((start.z - lower.z) / cellSize.z), 0), cellsZ - 1);
            int stepX = w.x > 0 ? 1 : -1, stepY = w.y > 0 ? 1 : -1, stepZ = w.z > 0 ? 1 : -1;
            Float deltaX = w.x != 0 ? cellSize.x / std.abs(w.x) : Float.PositiveInfinity;
            Float deltaY = w.y != 0 ? cellSize.y / std.abs(w.y) : Float.PositiveInfinity;
            Float deltaZ = w.z != 0 ? cellSize.z / std.abs(w.z) : Float.PositiveInfinity;
            Float nextX = w.x != 0 ? (lower.x + (ix + (w.x > 0 ? 1 : 0)) * cellSize.x - o.x) / w.x : Float.PositiveInfinity;
            Float nextY = w.y != 0 ? (lower.y + (iy + (w.y > 0 ? 1 : 0)) * cellSize.y - o.y) / w.y : Float.PositiveInfinity;
            Float nextZ = w.z != 0 ? (lower.z + (iz + (w.z > 0 ? 1 : 0)) * cellSize.z - o.z) / w.z : Float.PositiveInfinity;
            Float from = u0, runStart = -1;
            while (true)
            {
                Float to = std.min(std.min(nextX, nextY), std.min(nextZ, u1));
                if (occupied[(iz * cellsY + iy) * cellsX + ix])
                {
                    if (runStart < 0)
                    {
                        runStart = from;
                    }
                }
                else if (runStart >= 0)
                {
                    if (MarchSpan(o, w, runStart, from, polish, uHit))
                    {
                        return true;
                    }
                    runStart = -1;
                }
                if (to >= u1)
                {
                    break;
                }
                // Into the next cell across the nearest of the three walls
                if (nextX <= nextY && nextX <= nextZ)
                {
                    ix += stepX;
                    nextX += deltaX;
                    if (ix < 0 || ix >= cellsX)
                    {
                        break;
                    }
                }
                else if (nextY <= nextZ)
                {
                    iy += stepY;
                    nextY += deltaY;
                    if (iy < 0 || iy >= cellsY)
                    {
                        break;
                    }
                }
                else
                {
                    iz += stepZ;
                    nextZ += deltaZ;
                    if (iz < 0 || iz >= cellsZ)
                    {
                        break;
                    }
                }
                from = to;
            }
            if (runStart >= 0)
            {
                return MarchSpan(o, w, runStart, u1, polish, uHit);
            }
            *uHit = 0;
            return false;
        }

        // The field to ask at p: that of the cell of p where the cells have their own cut-down fields, the whole field elsewhere
        private SdfNode FieldAt(Vector3f p)
        {
            if (cellFields == null)
            {
                return field;
            }
            int ix = (int)std.floor((p.x - lower.x) / cellSize.x), iy = (int)std.floor((p.y - lower.y) / cellSize.y);
            int iz = (int)std.floor((p.z - lower.z) / cellSize.z);
            if (ix < 0 || iy < 0 || iz < 0 || ix >= cellsX || iy >= cellsY || iz >= cellsZ)
            {
                return field;
            }
            int index = (iz * cellsY + iy) * cellsX + ix;
            SdfNode cell = cellFields[index];
            if (cell == null)
            {
                return field;
            }
            return cell;
        }

        // Counts a hit in the cell of p and, once the cell has had enough of them, gives it the compiled form of its field.
        // Compiling a field takes about as long as 300000 values of it save, and a field serves several cells: a cell that
        // few rays hit keeps the field that is walked, and a short render does not pay for functions it hardly calls. Every
        // 64 hits a cell also takes the compiled form if another cell with the same field has had it made.
        private void CountHit(Vector3f p)
        {
            int ix = (int)std.floor((p.x - lower.x) / cellSize.x), iy = (int)std.floor((p.y - lower.y) / cellSize.y);
            int iz = (int)std.floor((p.z - lower.z) / cellSize.z);
            if (ix < 0 || iy < 0 || iz < 0 || ix >= cellsX || iy >= cellsY || iz >= cellsZ)
            {
                return;
            }
            int index = (iz * cellsY + iy) * cellsX + ix;
            SdfNode cell = cellFields[index];
            if (cell == null || cell is SdfCompiledNode)
            {
                return;
            }
            int hits = ++cellHits[index];
            if (hits >= options.pruneCompileHits)
            {
                cellFields[index] = compiledCells.GetOrAdd(cell, (SdfNode source) =>
                {
                    return SdfCompiledNode.Compile(source);
                });
            }
            else if ((hits & 63) == 0 && compiledCells.TryGetValue(cell, out SdfNode made))
            {
                cellFields[index] = made;
            }
        }

        // A cut-down field for every cell that the surface may cross (SdfNode.Prune over the ball about the cell), compiled once
        // for each different one. Rays, their polish and the normals then ask the field of the cell that the point is in, which
        // has the values of the whole field there.
        private void PruneCells(bool compile)
        {
            Float reach = 0.5f * Length(cellSize) * 1.001f + 4 * gradientStep;
            pruneReach = reach;
            cellFields = new SdfNode[occupied.Length];
            Dictionary<string, SdfNode> made = new Dictionary<string, SdfNode>();
            System.Text.StringBuilder key = new System.Text.StringBuilder();
            for (int iz = 0; iz < cellsZ; ++iz)
            {
                for (int iy = 0; iy < cellsY; ++iy)
                {
                    for (int ix = 0; ix < cellsX; ++ix)
                    {
                        int index = (iz * cellsY + iy) * cellsX + ix;
                        if (!occupied[index])
                        {
                            continue;
                        }
                        Vector3f center = new Vector3f(lower.x + (ix + 0.5f) * cellSize.x, lower.y + (iy + 0.5f) * cellSize.y,
                                                         lower.z + (iz + 0.5f) * cellSize.z);
                        SdfNode pruned = field.Prune(center, reach, out Float least, out Float most);
                        cellFields[index] = Shared(pruned, made, key);
                    }
                }
            }
            CompileCells(made, compile);
        }

        // The one field for all the cells whose cut-down fields are built alike
        private static SdfNode Shared(SdfNode pruned, Dictionary<string, SdfNode> made, System.Text.StringBuilder key)
        {
            key.Clear();
            pruned.Signature(key);
            string text = key.ToString();
            if (!made.TryGetValue(text, out SdfNode shared))
            {
                shared = pruned;
                made.Add(text, shared);
            }
            return shared;
        }

        // The fields of the cells are compiled once enough rays have hit them (CountHit): compiling them all took most of the
        // time that the cells take to set up, and paid for itself only in the cells that many rays cross
        private void CompileCells(Dictionary<string, SdfNode> made, bool compile)
        {
            prunedFields = made.Count;
            compiledCells = compile ? new System.Collections.Concurrent.ConcurrentDictionary<SdfNode, SdfNode>() : null;
            cellHits = compile ? new int[cellFields.Length] : null;
        }

        // The cells and their fields at once, from the top down (the hierarchy of Barbier et al., "Lipschitz pruning: hierarchical
        // simplification of primitive-based SDFs", 2025, section 3.5): the field is cut down for a block of cells, a block whose
        // values cannot reach 0 is left out with all its cells, and the others are split in two along every axis, each part
        // cut down from the field of the block. A part's ball lies inside the ball of its block, where the field of the block
        // has the values of the whole field. Neither the whole field nor the whole grid is gone through.
        private void PruneBlocks(int resolution, bool compile)
        {
            SizeCells(resolution);
            occupied = new bool[cellsX * cellsY * cellsZ];
            cellFields = new SdfNode[occupied.Length];
            pruneReach = 0.5f * Length(cellSize) * 1.001f + 4 * gradientStep;
            int size = 1;
            while (size < cellsX || size < cellsY || size < cellsZ)
            {
                size *= 2;
            }
            Dictionary<string, SdfNode> made = new Dictionary<string, SdfNode>();
            PruneBlock(field, 0, 0, 0, size, made, new System.Text.StringBuilder());
            CompileCells(made, compile);
        }

        // The block of size cells along every axis from the cell (x, y, z), of which node has the values
        private void PruneBlock(SdfNode node, int x, int y, int z, int size, Dictionary<string, SdfNode> made, System.Text.StringBuilder key)
        {
            if (x >= cellsX || y >= cellsY || z >= cellsZ)
            {
                return;
            }
            Vector3f center = new Vector3f(lower.x + (x + 0.5f * size) * cellSize.x, lower.y + (y + 0.5f * size) * cellSize.y,
                                             lower.z + (z + 0.5f * size) * cellSize.z);
            SdfNode pruned = node.Prune(center, 0.5f * size * Length(cellSize) * 1.001f + 4 * gradientStep, out Float least, out Float most);
            if (least > 0 || most < 0)
            {
                return;
            }
            // The range of a blend is wider than its values; the value at the center tells as much as it does for BuildCells
            if (std.abs(pruned.Evaluate(center)) > lipschitz * 0.5f * size * Length(cellSize) * (1 + 1e-5f))
            {
                return;
            }
            if (size == 1)
            {
                int index = (z * cellsY + y) * cellsX + x;
                occupied[index] = true;
                cellFields[index] = Shared(pruned, made, key);
                return;
            }
            int half = size / 2;
            for (int k = 0; k < 8; ++k)
            {
                PruneBlock(pruned, x + (k & 1) * half, y + ((k >> 1) & 1) * half, z + ((k >> 2) & 1) * half, half, made, key);
            }
        }

        // The number of different cut-down fields of the cells
        public int PrunedFields()
        {
            return prunedFields;
        }

        // The cells of the box that the surface may cross: a cell whose value at the center is farther from 0 than the field can
        // change over half the diagonal of the cell holds no point of the surface
        private void SizeCells(int resolution)
        {
            Vector3f extent = upper - lower;
            Float size = std.max(extent.x, std.max(extent.y, extent.z)) / resolution;
            cellsX = std.max(1, (int)std.ceil(extent.x / size - 1e-5f));
            cellsY = std.max(1, (int)std.ceil(extent.y / size - 1e-5f));
            cellsZ = std.max(1, (int)std.ceil(extent.z / size - 1e-5f));
            cellSize = new Vector3f(extent.x / cellsX, extent.y / cellsY, extent.z / cellsZ);
        }

        // Whether a local bound does not pay: its gain in step length against the cost of its calls, measured at points of the box (a field that
        // is a long formula has a bound that walks all of it in interval arithmetic at every step, and that outweighs its longer steps)
        private bool LocalBoundCostsTooMuch()
        {
            const int samples = 64;
            Vector3f extent = upper - lower;
            Float radius = 0.05f * Length(extent);
            Vector3f[] points = new Vector3f[samples];
            RNG random = new RNG(12345);
            for (int i = 0; i < samples; ++i)
            {
                points[i] = new Vector3f(lower.x + random.Uniform<Float>() * extent.x, lower.y + random.Uniform<Float>() * extent.y, lower.z + random.Uniform<Float>() * extent.z);
            }
            Float sink = 0;
            for (int i = 0; i < samples; ++i)
            {
                sink += field.Evaluate(points[i]) + field.Lipschitz(points[i], radius);
            }
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            for (int repeat = 0; repeat < 64; ++repeat)
            {
                for (int i = 0; i < samples; ++i)
                {
                    sink += field.Evaluate(points[i]);
                }
            }
            long evaluateTicks = System.Diagnostics.Stopwatch.GetTimestamp() - start;
            start = System.Diagnostics.Stopwatch.GetTimestamp();
            for (int i = 0; i < samples; ++i)
            {
                sink += field.Lipschitz(points[i], radius);
            }
            long boundTicks = System.Diagnostics.Stopwatch.GetTimestamp() - start;
            // What a local bound gains: the global bound over the local one at the points nearest to the surface (the steps that
            // dominate), against the cost of the bound calls that a step makes (a value, the bound, and the bisections of the step)
            List<KeyValuePair<Float, Vector3f>> nearest = new List<KeyValuePair<Float, Vector3f>>();
            for (int i = 0; i < 512; ++i)
            {
                Vector3f q = new Vector3f(lower.x + random.Uniform<Float>() * extent.x, lower.y + random.Uniform<Float>() * extent.y, lower.z + random.Uniform<Float>() * extent.z);
                nearest.Add(new KeyValuePair<Float, Vector3f>(std.abs(field.Evaluate(q)), q));
            }
            nearest.Sort((a, b) => a.Key.CompareTo(b.Key));
            Float gain = 0;
            int used = 0;
            for (int i = 0; i < 64; ++i)
            {
                if (nearest[i].Key > 0)
                {
                    gain += lipschitz / std.min(field.Lipschitz(nearest[i].Value, nearest[i].Key / lipschitz) * options.lipschitzFactor, lipschitz);
                    ++used;
                }
            }
            gain = used > 0 ? gain / used : 1;
            Float cost = 1 + (1 + options.stepBisections) * boundTicks * 64.0f / std.max(evaluateTicks, 1);
            GC.KeepAlive(sink.ToString());
            return gain < SdfShapeOptions.LocalBoundGainMargin * cost;
        }

        private void BuildCells(int resolution)
        {
            SizeCells(resolution);
            Float reach = 0.5f * Length(cellSize);
            occupied = new bool[cellsX * cellsY * cellsZ];
            for (int iz = 0; iz < cellsZ; ++iz)
            {
                for (int iy = 0; iy < cellsY; ++iy)
                {
                    for (int ix = 0; ix < cellsX; ++ix)
                    {
                        Vector3f center = new Vector3f(lower.x + (ix + 0.5f) * cellSize.x, lower.y + (iy + 0.5f) * cellSize.y,
                                                         lower.z + (iz + 0.5f) * cellSize.z);
                        Float bound = localBounds ? std.min(field.Lipschitz(center, reach) * options.lipschitzFactor, lipschitz) : lipschitz;
                        occupied[(iz * cellsY + iy) * cellsX + ix] = std.abs(field.Evaluate(center)) <= bound * reach * (1 + 1e-5f);
                    }
                }
            }
        }

        // Traces a ray through a field that is the minimum of convex fields (SdfNode.ConvexParts), from a point outside. Along the ray
        // each part is convex, so beyond the current point it stays above the line through its previous and its current value: a part
        // that does not fall never reaches zero, and one that falls cannot reach it before that line does. The step is the smallest
        // of those distances over the parts (never less than the step of sphere tracing), which converges on the surface like the
        // secant method instead of by a fixed ratio a step, and a ray that passes the solid by is left as soon as no part falls.
        // (The bound of first order of Thonat et al., "Regression multi-mipmaps for tessellation-free displacement ray tracing",
        // 2026, Sec. 5.2, with the convexity of the parts in place of a fitted error.) False with `outside` false when the ray starts
        // inside, where the caller traces as before.
        private bool MarchConvex(Vector3f o, Vector3f w, Float u0, Float u1, bool polish, Float* uHit, bool* outside)
        {
            *uHit = 0;
            *outside = true;
            Span<Float> current = stackalloc Float[convexParts];
            Span<Float> previous = stackalloc Float[convexParts];
            Float u = u0, previousU = u0;
            bool hasPrevious = false;
            for (int step = 0; step < options.maxSteps; ++step)
            {
                Vector3f p = o + w * u;
                if (options.countEvaluations)
                {
                    ++marchEvaluations;
                }
                Float f = Float.MaxValue;
                for (int k = 0; k < convexParts; ++k)
                {
                    current[k] = convexFields[k].Evaluate(p);
                    f = std.min(f, current[k]);
                }
                if (Float.IsNaN(f))
                {
                    return false;
                }
                if (std.abs(f) <= std.max(epsilon, options.hitFootprint * u))
                {
                    *uHit = polish ? Polish(o, w, u, f) : u;
                    return *uHit <= u1 * (1 + 1e-5f);
                }
                if (f < 0)
                {
                    // (inside: at the start of the span, or after a step that rounding carried past the surface)
                    *outside = false;
                    return false;
                }
                Float advance = Float.PositiveInfinity;
                for (int k = 0; k < convexParts; ++k)
                {
                    Float reach = current[k] / lipschitz;
                    if (hasPrevious)
                    {
                        Float slope = (current[k] - previous[k]) / (u - previousU);
                        reach = slope >= 0 ? Float.PositiveInfinity : std.max(reach, current[k] / -slope);
                    }
                    advance = std.min(advance, reach);
                }
                if (Float.IsPositiveInfinity(advance))
                {
                    return false;
                }
                Span<Float> swap = previous;
                previous = current;
                current = swap;
                previousU = u;
                hasPrevious = true;
                u += advance;
                if (u > u1)
                {
                    return false;
                }
            }
            return false;
        }

        private bool MarchSpan(Vector3f o, Vector3f w, Float u0, Float u1, bool polish, Float* uHit)
        {
            if (convexParts > 0 && options.convexSteps)
            {
                bool outside;
                if (MarchConvex(o, w, u0, u1, polish, uHit, &outside))
                {
                    return true;
                }
                if (outside)
                {
                    return false;
                }
            }
            *uHit = 0;
            Float u = u0;
            Float previousRadius = 0, stepLength = 0, omega = rigorousField ? options.relaxation : 1.0f, previousU = u0;
            Float side = FieldAt(o + w * u0).Evaluate(o + w * u0) < 0 ? -1 : 1;
            bool validate = !rigorousField && options.validation > 0;
            Float previousSigned = 0;
            int plainSteps = 0;
            // The bound of the field along this stretch of the ray, where the field has one that depends on the direction
            Float rayBound = options.rayBounds && rigorousField ?
                std.min(field.RayLipschitz(o + w * u0, o + w * u1) * options.lipschitzFactor, lipschitz) : lipschitz;
            for (int step = 0; step < options.maxSteps; ++step)
            {
                Vector3f p = o + w * u;
                Float f = FieldAt(p).Evaluate(p);
                if (options.countEvaluations)
                {
                    ++marchEvaluations;
                }
                if (Float.IsNaN(f) || Float.IsNaN(u))
                {
                    // A value that is not a number makes every later step one too: leave the ray as a miss
                    return false;
                }
                Float distance = std.abs(f);
                if (validate && step > 0 && std.abs(stepLength) > 8 * epsilon &&
                    previousSigned - side * f > options.validation * std.abs(stepLength))
                {
                    // The estimate fell faster than a distance can along this step, so it overestimated the distance at the previous
                    // point: take half of the step instead (the previous point stays the reference)
                    stepLength *= 0.5f;
                    u = previousU + stepLength;
                    omega = 1;
                    continue;
                }
                previousSigned = side * f;
                Float signedRadius = side * f / std.min(StepBound(p, distance), rayBound);
                Float radius = std.abs(signedRadius);
                if (omega > 1 && radius + previousRadius < stepLength)
                {
                    // The spheres do not overlap: go back to the safe step of the previous sphere and trace without relaxation
                    // (for the rest of the ray with the fixed factor, for the next step with the factor from the slope)
                    u = previousU + previousRadius;
                    stepLength = previousRadius;
                    if (options.slopeRelaxation)
                    {
                        plainSteps = 2;
                    }
                    else
                    {
                        omega = 1;
                    }
                    continue;
                }
                // (Quilez, "binary search for SDFs": a hit once the surface is nearer than the size of a pixel at this distance)
                if (distance <= std.max(epsilon, options.hitFootprint * u))
                {
                    *uHit = u;
                    if (polish)
                    {
                        *uHit = Polish(o, w, u, f);
                    }
                    return *uHit <= u1 * (1 + 1e-5f);
                }
                Float factor = omega;
                if (options.slopeRelaxation && omega > 1)
                {
                    // The factor that makes the next ball touch this one if the distance keeps changing along the ray as it did
                    // over the last step (Balint and Valasek, "Accelerating sphere tracing", 2018): 2 / (1 - slope), a little
                    // short of it, and none right after a step that had to be taken back
                    factor = 1;
                    if (plainSteps > 0)
                    {
                        --plainSteps;
                    }
                    else if (step > 0 && stepLength > 0)
                    {
                        Float slope = std.min((radius - previousRadius) / stepLength, 0.5f);
                        factor = std.min(std.max(0.9f * 2 / (1 - slope), 1), options.relaxation);
                    }
                }
                previousU = u;
                previousRadius = radius;
                stepLength = factor * signedRadius;
                u += stepLength;
                if (u > u1)
                {
                    if (omega > 1 && stepLength > previousRadius)
                    {
                        // The relaxed step left the box; the unrelaxed one may still reach a surface inside it
                        u = previousU + previousRadius;
                        stepLength = previousRadius;
                        omega = 1;
                        if (u > u1)
                        {
                            return false;
                        }
                        continue;
                    }
                    return false;
                }
            }
            return false;
        }

        // The Lipschitz bound to divide the distance by at p: the global one, or for a field with local bounds the bound over a ball
        // that the step stays in (segment tracing). A step of radius r is safe when the bound over the ball of radius r is at most
        // distance / r. The bound over the ball of radius distance is one such bound (the step distance / bound is inside that ball);
        // a second try with the bound over the smaller ball is used when the larger step it allows passes its own test.
        private Float StepBound(Vector3f p, Float distance)
        {
            if (!localBounds || distance == 0)
            {
                return lipschitz;
            }
            Float bound = std.min(LocalBound(p, distance) * options.lipschitzFactor, lipschitz);
            if (bound < 1)
            {
                // A step of distance / bound would leave the ball that the bound was found for
                return lipschitz;
            }
            // The largest step radius r with bound(ball of r) * r <= distance is safe, and the bound grows with r, so a step radius that
            // is safe stays safe when it is made larger up to that one: bisect between the safe radius of the first bound and the
            // radius that the bound of the safe ball allows
            Float safe = distance / bound;
            Float allowed = distance / std.max(std.min(LocalBound(p, safe) * options.lipschitzFactor, bound), 1.0f);
            if (!(allowed > safe * (1 + 1e-5f)))
            {
                return bound;
            }
            for (int i = 0; i < options.stepBisections; ++i)
            {
                Float middle = 0.5f * (safe + allowed);
                Float atMiddle = std.min(LocalBound(p, middle) * options.lipschitzFactor, bound);
                if (middle * atMiddle <= distance)
                {
                    safe = middle;
                }
                else
                {
                    allowed = middle;
                }
            }
            return distance / safe;
        }

        // The Lipschitz bound of the field over the ball of the radius r about p: from the cut-down field of the cell of p when the
        // ball is inside the ball that the cell's field stands for the whole field in, which spares a walk of the whole tree
        private Float LocalBound(Vector3f p, Float r)
        {
            if (cellFields != null && r < pruneReach)
            {
                int ix = (int)std.floor((p.x - lower.x) / cellSize.x), iy = (int)std.floor((p.y - lower.y) / cellSize.y);
                int iz = (int)std.floor((p.z - lower.z) / cellSize.z);
                if (ix >= 0 && iy >= 0 && iz >= 0 && ix < cellsX && iy < cellsY && iz < cellsZ)
                {
                    SdfNode cell = cellFields[(iz * cellsY + iy) * cellsX + ix];
                    Vector3f center = new Vector3f(lower.x + (ix + 0.5f) * cellSize.x, lower.y + (iy + 0.5f) * cellSize.y,
                                                     lower.z + (iz + 0.5f) * cellSize.z);
                    if (cell != null && Length(p - center) + r <= pruneReach)
                    {
                        return cell.Lipschitz(p, r);
                    }
                }
            }
            return field.Lipschitz(p, r);
        }

        // How near the surface a point of a ray has to come to be a hit: the epsilon of the options times the size of the box
        public Float HitEpsilon()
        {
            return epsilon;
        }

        // Two Newton steps along the ray from a point that is already within the tolerance of the surface
        private Float Polish(Vector3f o, Vector3f w, Float u, Float f)
        {
            for (int i = 0; i < 2; ++i)
            {
                Vector3f p = o + w * u;
                Vector3f g = FieldAt(p).Gradient(p, gradientStep, options.analyticGradient);
                Float slope = Dot(g, w);
                if (std.abs(slope) < 0.05f * Length(g) || Length(g) == 0)
                {
                    break;
                }
                Float next = u - f / slope;
                if (std.abs(next - u) > 100 * epsilon)
                {
                    break;
                }
                u = next;
                f = FieldAt(o + w * u).Evaluate(o + w * u);
            }
            return u;
        }

        // The ray in object space: origin, unit direction, the length of the transformed direction, and the box interval in distance
        private bool PrepareRay(Ray ray, Float tMax, Vector3f* o, Vector3f* w, Float* dirLength, Float* u0,
                                Float* u1)
        {
            Float[] m = objectFromRenderMatrix;
            Float ox = ray.o.x, oy = ray.o.y, oz = ray.o.z, dx = ray.d.x, dy = ray.d.y, dz = ray.d.z;
            *o = new Vector3f(m[0] * ox + m[1] * oy + m[2] * oz + m[3], m[4] * ox + m[5] * oy + m[6] * oz + m[7],
                              m[8] * ox + m[9] * oy + m[10] * oz + m[11]);
            Vector3f d = new Vector3f(m[0] * dx + m[1] * dy + m[2] * dz, m[4] * dx + m[5] * dy + m[6] * dz,
                                        m[8] * dx + m[9] * dy + m[10] * dz);
            *dirLength = Length(d);
            *w = d / *dirLength;
            *u0 = 0;
            *u1 = Float.IsInfinity(tMax) ? Float.MaxValue : tMax * *dirLength;
            for (int axis = 0; axis < 3; ++axis)
            {
                Float near, far;
                if ((*w)[axis] == 0)
                {
                    if ((*o)[axis] < lower[axis] || (*o)[axis] > upper[axis])
                    {
                        return false;
                    }
                    continue;
                }
                near = (lower[axis] - (*o)[axis]) / (*w)[axis];
                far = (upper[axis] - (*o)[axis]) / (*w)[axis];
                if (near > far)
                {
                    Float swap = near;
                    near = far;
                    far = swap;
                }
                *u0 = std.max(*u0, near);
                *u1 = std.min(*u1, far * (1 + 1e-5f));
                if (*u0 > *u1)
                {
                    return false;
                }
            }
            return true;
        }

        public override bool IntersectP(Ray ray, Float tMax = Infinity)
        {
            SdfTime.Current = ray.time;
            Float u1;
            Float u0;
            Float dirLength;
            Vector3f w;
            Vector3f o;
            if (!PrepareRay(ray, tMax, &o, &w, &dirLength, &u0, &u1))
            {
                return false;
            }
            Float u;
            if (!March(o, w, u0, u1, false, &u))
            {
                return false;
            }
            return u / dirLength > 0 && u / dirLength <= tMax;
        }

        public override pstd.optional<ShapeIntersection> Intersect(Ray ray, Float tMax = Infinity)
        {
            SdfTime.Current = ray.time;
            Float u1;
            Float u0;
            Float dirLength;
            Vector3f w;
            Vector3f o;
            if (!PrepareRay(ray, tMax, &o, &w, &dirLength, &u0, &u1))
            {
                return default;
            }
            Float u;
            if (!March(o, w, u0, u1, true, &u))
            {
                return default;
            }
            Float tHit = u / dirLength;
            if (!(tHit > 0) || tHit > tMax)
            {
                return default;
            }
            Vector3f pObject = o + w * u;
            // The offset of the normal's central difference grows with the distance along the ray when a footprint is given
            // (Quilez, "normals for an SDF": an offset of the size of the pixel filters the detail that the pixel cannot show)
            SurfaceInteraction intr = InteractionFromPoint(pObject, objectFromRender.Apply(-ray.d), ray.time,
                                                           std.max(gradientStep, options.normalFootprint * u));
            return new ShapeIntersection(intr, (Float)tHit);
        }

        // The unit outward normal (the normalized gradient) at an object space point, from the field of the cell of the point:
        // the whole field has the same values, at the cost of all its parts (a hit asks for four normals around it and
        // three values besides the normal itself, which with the whole field took four times as long as finding the hit)
        private Vector3f NormalAt(Vector3f p)
        {
            return SafeNormalize(FieldAt(p).Gradient(p, gradientStep, options.analyticGradient));
        }

        // The mapping from the position to (u, v), with the gradients of u and v with respect to the position
        private void UvMapping(Vector3f p, Vector3f n, Point2f* uv, Vector3f* gradU, Vector3f* gradV)
        {
            Float twoPi = 2 * Pi;
            Float rho2 = p.x * p.x + p.y * p.y;
            Float rho = std.sqrt(rho2);
            Float rho2Safe = std.max(rho2, 1e-30f);
            Float phi = std.atan2(p.y, p.x);
            if (phi < 0)
            {
                phi += twoPi;
            }
            Vector3f gradPhi = new Vector3f(-p.y / rho2Safe, p.x / rho2Safe, 0);
            SdfUvMapping mode = options.uvMapping;
            if (mode == SdfUvMapping.Native && options.nativeUvNode != null && options.nativeUvNode.NativeUv(p, out Float nativeU, out Float nativeV))
            {
                // The gradients of u and v by central differences of the native (u, v) of the nearest point of the surface (the
                // difference is taken the short way about the seam, where u or v wraps from 1 to 0)
                Float step = gradientStep;
                Float[] gradient = new Float[6];
                for (int axis = 0; axis < 3; ++axis)
                {
                    Vector3f offset = new Vector3f(axis == 0 ? step : 0, axis == 1 ? step : 0, axis == 2 ? step : 0);
                    options.nativeUvNode.NativeUv(p + offset, out Float uAhead, out Float vAhead);
                    options.nativeUvNode.NativeUv(p - offset, out Float uBehind, out Float vBehind);
                    Float du = uAhead - uBehind, dv = vAhead - vBehind;
                    gradient[axis] = (du - std.rint(du)) / (2 * step);
                    gradient[3 + axis] = (dv - std.rint(dv)) / (2 * step);
                }
                *uv = new Point2f((Float)nativeU, (Float)nativeV);
                *gradU = new Vector3f(gradient[0], gradient[1], gradient[2]);
                *gradV = new Vector3f(gradient[3], gradient[4], gradient[5]);
                return;
            }
            if (mode == SdfUvMapping.Box)
            {
                int axis = std.abs(n.x) >= std.abs(n.y) && std.abs(n.x) >= std.abs(n.z) ? 0 : (std.abs(n.y) >= std.abs(n.z) ? 1 : 2);
                if (axis == 0)
                {
                    *uv = new Point2f((Float)p.y, (Float)p.z);
                    *gradU = new Vector3f(0, 1, 0);
                    *gradV = new Vector3f(0, 0, 1);
                }
                else if (axis == 1)
                {
                    *uv = new Point2f((Float)p.x, (Float)p.z);
                    *gradU = new Vector3f(1, 0, 0);
                    *gradV = new Vector3f(0, 0, 1);
                }
                else
                {
                    *uv = new Point2f((Float)p.x, (Float)p.y);
                    *gradU = new Vector3f(1, 0, 0);
                    *gradV = new Vector3f(0, 1, 0);
                }
                return;
            }
            if (mode == SdfUvMapping.Planar)
            {
                *uv = new Point2f((Float)p.x, (Float)p.y);
                *gradU = new Vector3f(1, 0, 0);
                *gradV = new Vector3f(0, 1, 0);
                return;
            }
            if (mode == SdfUvMapping.PlanarYZ)
            {
                *uv = new Point2f((Float)p.y, (Float)p.z);
                *gradU = new Vector3f(0, 1, 0);
                *gradV = new Vector3f(0, 0, 1);
                return;
            }
            if (mode == SdfUvMapping.PlanarXZ)
            {
                *uv = new Point2f((Float)p.x, (Float)p.z);
                *gradU = new Vector3f(1, 0, 0);
                *gradV = new Vector3f(0, 0, 1);
                return;
            }
            if (mode == SdfUvMapping.Cylindrical)
            {
                *uv = new Point2f((Float)(phi / twoPi), (Float)p.z);
                *gradU = gradPhi / twoPi;
                *gradV = new Vector3f(0, 0, 1);
                return;
            }
            Float r = Length(p);
            Float r2 = std.max(r * r, 1e-30f);
            Float theta = std.acos(std.min(std.max(p.z / std.max(r, 1e-30f), -1), 1));
            *uv = new Point2f((Float)(phi / twoPi), (Float)(theta / Pi));
            *gradU = gradPhi / twoPi;
            Float rhoSafe = std.max(rho, 1e-6f);
            Vector3f gradTheta = new Vector3f(p.x * p.z / (r2 * rhoSafe), p.y * p.z / (r2 * rhoSafe), -rho / r2);
            *gradV = gradTheta / Pi;
        }

        private SurfaceInteraction InteractionFromPoint(Vector3f pObject, Vector3f woObject, Float time, Float normalStep)
        {
            if (compiledCells != null)
            {
                CountHit(pObject);
            }
            Vector3f n = SafeNormalize(FieldAt(pObject).Gradient(pObject, normalStep, options.analyticGradient));
            Vector3f gradV;
            Vector3f gradU;
            Point2f uv;
            UvMapping(pObject, n, &uv, &gradU, &gradV);

            // The tangent vectors dual to the gradients of u and v, restricted to the tangent plane
            Vector3f tangentU = gradU - n * Dot(gradU, n);
            Vector3f tangentV = gradV - n * Dot(gradV, n);
            Float g00 = Dot(tangentU, tangentU), g01 = Dot(tangentU, tangentV),
                   g11 = Dot(tangentV, tangentV);
            Float determinant = g00 * g11 - g01 * g01;
            Vector3f dpdu, dpdv;
            if (determinant > 1e-24f * g00 * g11 && determinant > 0)
            {
                dpdu = tangentU * (g11 / determinant) - tangentV * (g01 / determinant);
                dpdv = tangentV * (g00 / determinant) - tangentU * (g01 / determinant);
            }
            else
            {
                Vector3f nf = new Vector3f((Float)n.x, (Float)n.y, (Float)n.z);
                Vector3f t1, t2;
                pbrt.CoordinateSystem(nf, &t1, &t2);
                dpdu = new Vector3f(t1.x, t1.y, t1.z);
                dpdv = new Vector3f(t2.x, t2.y, t2.z);
            }

            // The change of the normal along the tangent vectors
            Vector3f dndu = NormalDerivative(pObject, dpdu), dndv = NormalDerivative(pObject, dpdv);

            // The residual of the field bounds the distance of the point to the true surface
            Float residual = std.abs(FieldAt(pObject).Evaluate(pObject)) / std.max(lipschitz, 1e-30f);
            Vector3f pError = pbrt.gamma(5) * pbrt.Abs(new Vector3f((Float)pObject.x, (Float)pObject.y, (Float)pObject.z)) +
                              new Vector3f((Float)residual, (Float)residual, (Float)residual);

            bool flipNormal = reverseOrientation ^ transformSwapsHandedness;
            SurfaceInteraction si = new SurfaceInteraction(
                new Point3fi(new Point3f((Float)pObject.x, (Float)pObject.y, (Float)pObject.z), pError), uv, woObject,
                ToVector(dpdu), ToVector(dpdv), new Normal3f((Float)dndu.x, (Float)dndu.y, (Float)dndu.z),
                new Normal3f((Float)dndv.x, (Float)dndv.y, (Float)dndv.z), time, flipNormal);
            // The geometric normal is the outward gradient, not the cross product of the tangents (their order depends on the mapping)
            Normal3f normal = new Normal3f((Float)n.x, (Float)n.y, (Float)n.z);
            if (flipNormal)
            {
                normal *= -1;
            }
            si.n = normal;
            si.shading.n = normal;
            return renderFromObject.Apply(si);
        }

        private static Vector3f ToVector(Vector3f v)
        {
            return new Vector3f((Float)v.x, (Float)v.y, (Float)v.z);
        }

        // The derivative of the unit normal along a tangent vector, by a central difference of normals a fixed distance away
        private Vector3f NormalDerivative(Vector3f p, Vector3f tangent)
        {
            Float length = Length(tangent);
            if (length == 0)
            {
                return new Vector3f(0, 0, 0);
            }
            Float distance = 1e-3f * scale;
            Vector3f move = tangent * (distance / length);
            Vector3f difference = NormalAt(p + move) - NormalAt(p - move);
            return difference * (length / (2 * distance));
        }

        // Sampling by area (see SdfSurfaceSampler)

        private SdfSurfaceSampler Sampler()
        {
            if (sampler == null)
            {
                lock (samplerLock)
                {
                    if (sampler == null)
                    {
                        sampler = new SdfSurfaceSampler(field, lipschitz, lower, upper, renderFromObjectMatrix,
                                                        options.tessellation, options.areaSubdivisions, gradientStep,
                                                        options.analyticGradient);
                    }
                }
            }
            return sampler;
        }

        public override Float Area()
        {
            return (Float)Sampler().Area();
        }

        // The interaction at a point of the surface (object space)
        private Interaction SurfacePoint(Vector3f pObject)
        {
            Vector3f n = NormalAt(pObject);
            Normal3f nObject = new Normal3f((Float)n.x, (Float)n.y, (Float)n.z);
            Normal3f normal = pbrt.Normalize(renderFromObject.Apply(nObject));
            if (reverseOrientation ^ transformSwapsHandedness)
            {
                normal *= -1;
            }
            Vector3f gradV;
            Vector3f gradU;
            Point2f uv;
            UvMapping(pObject, n, &uv, &gradU, &gradV);
            Float residual = std.abs(FieldAt(pObject).Evaluate(pObject)) / std.max(lipschitz, 1e-30f);
            Vector3f pError = pbrt.gamma(5) * pbrt.Abs(new Vector3f((Float)pObject.x, (Float)pObject.y, (Float)pObject.z)) +
                              new Vector3f((Float)residual, (Float)residual, (Float)residual);
            Point3fi pi = renderFromObject.Apply(
                new Point3fi(new Point3f((Float)pObject.x, (Float)pObject.y, (Float)pObject.z), pError));
            return new Interaction(pi, normal, uv);
        }

        public override pstd.optional<ShapeSample> Sample(Point2f u)
        {
            SdfSurfaceSampler surface = Sampler();
            Vector3f pObject = surface.Sample(u[0], u[1]);
            return new ShapeSample(SurfacePoint(pObject), 1 / (Float)surface.Area());
        }

        public override Float PDF(Interaction intr)
        {
            return 1 / Area();
        }

        public override pstd.optional<ShapeSample> Sample(ShapeSampleContext ctx, Point2f u)
        {
            // Sample by area (uniformly, or by the importance of the triangles for the receiving point) and convert the density to
            // solid angle
            pstd.optional<ShapeSample> ss;
            if (options.importanceSampling)
            {
                SdfSurfaceSampler surface = Sampler();
                Float areaDensity;
                Vector3f pObject = surface.SampleFrom(new Vector3f(ctx.p().x, ctx.p().y, ctx.p().z), u[0], u[1], &areaDensity);
                if (areaDensity <= 0)
                {
                    return default;
                }
                ss = new ShapeSample(SurfacePoint(pObject), (Float)areaDensity);
            }
            else
            {
                ss = Sample(u);
            }
            if (!ss)
            {
                return default;
            }
            ss.Ref().intr.time = ctx.time;
            Vector3f wi = ss.value().intr.p() - ctx.p();
            if (pbrt.LengthSquared(wi) == 0)
            {
                return default;
            }
            wi = pbrt.Normalize(wi);
            ss.Ref().pdf /= pbrt.AbsDot(ss.value().intr.n, -wi) / pbrt.DistanceSquared(ctx.p(), ss.value().intr.p());
            if (pbrt.IsInf(ss.value().pdf))
            {
                return default;
            }
            return ss;
        }

        public override Float PDF(ShapeSampleContext ctx, Vector3f wi)
        {
            // Intersect the sample ray with the surface and convert the density per area of the first hit to solid angle
            Ray ray = ctx.SpawnRay(wi);
            pstd.optional<ShapeIntersection> isect = Intersect(ray);
            if (!isect)
            {
                return 0;
            }
            Float areaDensity = 1 / Area();
            if (options.importanceSampling)
            {
                Point3f receiver = ctx.p(), hit = isect.value().intr.p();
                areaDensity = (Float)Sampler().DensityFrom(new Vector3f(receiver.x, receiver.y, receiver.z),
                                                           new Vector3f(hit.x, hit.y, hit.z));
            }
            Float pdf = areaDensity / (pbrt.AbsDot(isect.value().intr.n, -wi) /
                                        pbrt.DistanceSquared(ctx.p(), isect.value().intr.p()));
            if (pbrt.IsInf(pdf))
            {
                pdf = 0;
            }
            return pdf;
        }

        public override string ToString()
        {
            return pbrt.StringPrintf("[ SdfShape renderFromObject: %s reverseOrientation: %s lipschitz: %f epsilon: %f ]",
                                     renderFromObject, reverseOrientation, (Float)lipschitz, (Float)epsilon);
        }

        // Creates the shape from its parameters
        public static SdfShape Create(Transform renderFromObject, Transform objectFromRender, bool reverseOrientation,
                                      ParameterDictionary parameters, FileLoc loc)
        {
            string expression = parameters.GetOneString("sdf", "");
            if (expression.Length == 0)
            {
                pbrt.ErrorExit(loc, "sdf: the \"string sdf\" expression is required.");
            }
            Point3f lower = parameters.GetOnePoint3f("pmin", new Point3f(-1.5f, -1.5f, -1.5f));
            Point3f upper = parameters.GetOnePoint3f("pmax", new Point3f(1.5f, 1.5f, 1.5f));
            // Without a box the field is asked for its own (SdfNode.Bounds), by a first parse whose only use is the box; a field
            // that does not know one (a plane, a fractal, a mesh) keeps the default box
            bool boxGiven = parameters.GetPoint3fArray("pmin").Count > 0 || parameters.GetPoint3fArray("pmax").Count > 0;
            bool boxKnown = boxGiven;
            // Sphere Carving (sdfcarving.cs) needs a field that does not move with time
            bool carvable = !SdfCarving.MovesWithTime(expression);
            // The field is parsed more than once (for its box, for a carving, for the tracing): a mesh or a grid is loaded once
            Dictionary<string, SdfNode> loaded = new Dictionary<string, SdfNode>();
            Func<SdfParseContext> newContext = () =>
            {
                SdfParseContext made = new SdfParseContext();
                made.legacyPhases = parameters.GetOneBool("legacyphases", false);
                made.meshLoader = (string file, int resolution, Float padding, string sign) =>
                {
                    string key = "mesh|" + file + "|" + resolution + "|" + padding + "|" + sign;
                    if (!loaded.TryGetValue(key, out SdfNode node))
                    {
                        node = SdfMeshLoader.Load(file, resolution, padding, sign);
                        loaded.Add(key, node);
                    }
                    return node;
                };
                made.vdbLoader = (string file, string grid) =>
                {
                    string key = "vdb|" + file + "|" + grid;
                    if (!loaded.TryGetValue(key, out SdfNode node))
                    {
                        node = SdfVdbLoader.Load(file, grid);
                        loaded.Add(key, node);
                    }
                    return node;
                };
                return made;
            };
            if (!boxGiven)
            {
                SdfParseContext probe = newContext();
                probe.domainRadius = 1;
                probe.quiet = true;
                if (SdfParser.Parse(expression, probe).Bounds(out Vector3f fieldLower, out Vector3f fieldUpper, out bool grows))
                {
                    // A margin keeps the surfaces that lie in a face of the box inside it
                    Float margin = 0.02f * std.max(fieldUpper.x - fieldLower.x, std.max(fieldUpper.y - fieldLower.y, fieldUpper.z - fieldLower.z)) + 1e-6f;
                    lower = new Point3f((Float)(fieldLower.x - margin), (Float)(fieldLower.y - margin), (Float)(fieldLower.z - margin));
                    upper = new Point3f((Float)(fieldUpper.x + margin), (Float)(fieldUpper.y + margin), (Float)(fieldUpper.z + margin));
                    boxKnown = true;
                }
            }
            int carveSpheres = parameters.GetOneInt("carvespheres", 4000), carvePlanes = parameters.GetOneInt("carveplanes", 20);
            Float carveThreshold = parameters.GetOneFloat("carvethreshold", 0.05f), carveRadius = parameters.GetOneFloat("carveradius", 10);
            if (!boxKnown)
            {
                // A field that does not know its extent is carved from a large sphere about the origin for its box
                SdfCarving found = carvable ? SdfCarving.FromExpression(expression, newContext, new Vector3f(0, 0, 0), carveRadius, 1,
                                                                        0.01f * carveRadius, carveSpheres) : null;
                if (found != null)
                {
                    Vector3f fieldUpper;
                    Vector3f fieldLower;
                    found.Bounds(&fieldLower, &fieldUpper);
                    Float margin = 0.02f * std.max(fieldUpper.x - fieldLower.x, std.max(fieldUpper.y - fieldLower.y, fieldUpper.z - fieldLower.z)) + 1e-6f;
                    lower = new Point3f((Float)(fieldLower.x - margin), (Float)(fieldLower.y - margin), (Float)(fieldLower.z - margin));
                    upper = new Point3f((Float)(fieldUpper.x + margin), (Float)(fieldUpper.y + margin), (Float)(fieldUpper.z + margin));
                    boxKnown = true;
                }
                else
                {
                    pbrt.Warning(loc, pbrt.StringPrintf("sdf: the field does not know its own extent, carving a box for it from the sphere of " +
                                                        "radius %f did not work (the surface reaches that sphere, or the field is a fractal, a " +
                                                        "mesh or moves with time), and no \"pmin\" and \"pmax\" are given: the box from -1.5 " +
                                                        "to 1.5 is used.", carveRadius));
                }
            }
            Float[][] carvedHulls = null;
            Float carvedEpsilon = 0;
            if (parameters.GetOneBool("carve", false))
            {
                Vector3f boxCenter = new Vector3f(0.5f * (lower.x + upper.x), 0.5f * (lower.y + upper.y), 0.5f * (lower.z + upper.z));
                Float reach = 0.5f * std.sqrt((Float)((upper.x - lower.x) * (upper.x - lower.x) + (upper.y - lower.y) * (upper.y - lower.y) +
                                               (upper.z - lower.z) * (upper.z - lower.z)));
                // V0 far away for an exact distance (twelve points cover it), closer for the small balls of a looser bound
                SdfCarving carving = carvable ? SdfCarving.FromExpression(expression, newContext, boxCenter, 4 * reach, 1.5f / 4,
                                                                          carveThreshold * reach, carveSpheres) : null;
                if (carving != null)
                {
                    carvedHulls = SdfCarvedHulls.FromCarving(carving, std.max(1, parameters.GetOneInt("carvehulls", 1)), carvePlanes);
                    carvedEpsilon = 0.01f * reach;
                    // The box of the carved points, within the box so far
                    Vector3f carvedUpper;
                    Vector3f carvedLower;
                    carving.Bounds(&carvedLower, &carvedUpper);
                    Float margin = 0.01f * reach + 1e-6f;
                    Point3f tightLower = new Point3f((Float)std.max(lower.x, carvedLower.x - margin), (Float)std.max(lower.y, carvedLower.y - margin),
                                                     (Float)std.max(lower.z, carvedLower.z - margin));
                    Point3f tightUpper = new Point3f((Float)std.min(upper.x, carvedUpper.x + margin), (Float)std.min(upper.y, carvedUpper.y + margin),
                                                     (Float)std.min(upper.z, carvedUpper.z + margin));
                    if (tightLower.x < tightUpper.x && tightLower.y < tightUpper.y && tightLower.z < tightUpper.z)
                    {
                        lower = tightLower;
                        upper = tightUpper;
                    }
                }
                else
                {
                    pbrt.Warning(loc, "sdf: \"carve\" did not work for this field (the surface reaches out of its box, or the field is a " +
                                      "fractal, a mesh or moves with time): it is traced without the carved bound.");
                }
            }
            if (lower.x >= upper.x || lower.y >= upper.y || lower.z >= upper.z)
            {
                pbrt.ErrorExit(loc, "sdf: \"pmin\" must be below \"pmax\" in every coordinate.");
            }
            SdfShapeOptions options = new SdfShapeOptions();
            options.epsilon = parameters.GetOneFloat("epsilon", (Float)options.epsilon);
            options.maxSteps = parameters.GetOneInt("maxsteps", options.maxSteps);
            options.relaxation = std.max(1.0f, parameters.GetOneFloat("relaxation", (Float)options.relaxation));
            options.stepBisections = std.max(0, parameters.GetOneInt("stepbisections", options.stepBisections));
            options.validation = std.max(0.0f, parameters.GetOneFloat("validation", (Float)options.validation));
            options.lipschitzFactor = parameters.GetOneFloat("lipschitz", 1);
            options.tessellation = parameters.GetOneInt("tessellation", options.tessellation);
            options.areaSubdivisions = parameters.GetOneInt("areasubdivisions", options.areaSubdivisions);
            options.importanceSampling = parameters.GetOneBool("importance", options.importanceSampling);
            options.analyticGradient = parameters.GetOneBool("analyticgradient", options.analyticGradient);
            options.normalFootprint = std.max(0.0f, parameters.GetOneFloat("normalfootprint", 0));
            options.hitFootprint = std.max(0.0f, parameters.GetOneFloat("hitfootprint", 0));
            options.ddaResolution = std.max(0, parameters.GetOneInt("dda", 0));
            options.localBoundMode = parameters.GetOneBool("localbounds", true) ? (parameters.GetOneBool("autolocalbounds", true) ? -1 : 1) : 0;
            options.prune = parameters.GetOneBool("prune", false);
            options.slopeRelaxation = parameters.GetOneBool("sloperelaxation", false);
            options.rayBounds = parameters.GetOneBool("raybounds", false);
            options.convexSteps = parameters.GetOneBool("convexsteps", true);
            options.pruneHierarchy = parameters.GetOneBool("prunehierarchy", true);
            options.pruneCompileHits = parameters.GetOneInt("prunecompilehits", 16);
            options.pruneCompile = parameters.GetOneBool("compile", true) && parameters.GetOneBool("prunecompile", true);
            if (options.ddaResolution > 0 && SdfCarving.MovesWithTime(expression))
            {
                pbrt.Warning(loc, "sdf: \"dda\" is not used for a field that moves with time.");
                options.ddaResolution = 0;
            }
            string mapping = parameters.GetOneString("uvmapping", "spherical");
            if (mapping == "spherical")
            {
                options.uvMapping = SdfUvMapping.Spherical;
            }
            else if (mapping == "cylindrical")
            {
                options.uvMapping = SdfUvMapping.Cylindrical;
            }
            else if (mapping == "planar")
            {
                options.uvMapping = SdfUvMapping.Planar;
            }
            else if (mapping == "box" || mapping == "triplanar")
            {
                // The face is chosen by the dominant axis of the normal (a blend of three lookups is the "triplanar" texture)
                options.uvMapping = SdfUvMapping.Box;
            }
            else if (mapping == "planaryz" || mapping == "yz")
            {
                options.uvMapping = SdfUvMapping.PlanarYZ;
            }
            else if (mapping == "planarxz" || mapping == "xz")
            {
                options.uvMapping = SdfUvMapping.PlanarXZ;
            }
            else if (mapping == "native")
            {
                // The parametrization of the shape itself, for the shapes that have one (the sheets and the curve tubes); any other
                // field is mapped as the default, spherically
                options.uvMapping = SdfUvMapping.Native;
            }
            else
            {
                pbrt.ErrorExit(loc, pbrt.StringPrintf("%s: unknown sdf \"uvmapping\".", mapping));
            }
            SdfParseContext context = newContext();
            context.domainRadius = std.sqrt((Float)(std.max(lower.x * lower.x, upper.x * upper.x) +
                                             std.max(lower.y * lower.y, upper.y * upper.y) +
                                             std.max(lower.z * lower.z, upper.z * upper.z)));
            SdfLocalBounds.warps = parameters.GetOneBool("warpbounds", false);
            SdfNode field = SdfParser.Parse(expression, context);
            SdfLocalBounds.warps = false;
            if (options.uvMapping == SdfUvMapping.Native)
            {
                options.nativeUvNode = field;
                if (!field.NativeUv(new Vector3f(0, 0, 0), out Float nativeU, out Float nativeV))
                {
                    pbrt.Warning(loc, "sdf: this shape has no native (u, v); \"uvmapping\" \"native\" maps it spherically.");
                }
            }
            int proxyNodes = parameters.GetOneInt("proxies", 0);
            if (proxyNodes > 0)
            {
                // (not in the course, sdflod.cs) "bool paperproxies" "float papertransition": the proxy nodes of Hubert-Brierre et al. 2025
                SdfProxy.PaperNodes = parameters.GetOneBool("paperproxies", false);
                SdfProxy.PaperTransition = parameters.GetOneFloat("papertransition", 0.5f);
                SdfProxy.PaperLipschitz = parameters.GetOneBool("paperlipschitz", false);
                field = field.WithProxies(proxyNodes, 0);
                SdfProxy.PaperNodes = false;
                SdfProxy.PaperLipschitz = false;
            }
            if (parameters.GetOneBool("compile", true))
            {
                field = SdfCompiledNode.Compile(field, parameters.GetOneBool("cull", false));
            }
            if (carvedHulls != null)
            {
                string use = parameters.GetOneString("carveuse", "clip");
                if (use == "proxy")
                {
                    field = new SdfCarvedField(field, carvedHulls, carvedEpsilon);
                }
                else if (use == "clip")
                {
                    // A margin as for the box: a carved point may lie on the surface
                    options.clipHulls = carvedHulls;
                    for (int h = 0; h < carvedHulls.Length; ++h)
                    {
                        for (int i = 3; i < carvedHulls[h].Length; i += 4)
                        {
                            carvedHulls[h][i] += carvedEpsilon;
                        }
                    }
                }
                else
                {
                    pbrt.ErrorExit(loc, pbrt.StringPrintf("%s: unknown sdf \"carveuse\" (\"proxy\" or \"clip\").", use));
                }
            }
            return new SdfShape(renderFromObject, objectFromRender, reverseOrientation, field, lower, upper, options);
        }

        // SdfShape Private Members
        private readonly Transform renderFromObject, objectFromRender;
        private readonly bool reverseOrientation, transformSwapsHandedness;
        private readonly SdfNode field;
        private readonly SdfShapeOptions options;
        private readonly Vector3f lower, upper;
        private bool[] occupied;
        private SdfNode[] cellFields;
        private int[] cellHits;
        private System.Collections.Concurrent.ConcurrentDictionary<SdfNode, SdfNode> compiledCells;
        private int prunedFields;
        // The values of the field asked for by the marching so far (a count for tests and timings; not exact across threads)
        public long marchEvaluations;
        private Float pruneReach;
        private int cellsX, cellsY, cellsZ;
        private Vector3f cellSize;
        private readonly Float lipschitz, scale, epsilon, gradientStep;
        private readonly bool localBounds, rigorousField;
        // The number of convex fields that the field is the minimum of (SdfNode.ConvexParts), 0 where MarchConvex does not apply
        private readonly int convexParts;
        private readonly SdfNode[] convexFields;
        private readonly Float[] objectFromRenderMatrix, renderFromObjectMatrix;
        private SdfSurfaceSampler sampler;
        private readonly object samplerLock = new object();
    }

}  // namespace pbrt
