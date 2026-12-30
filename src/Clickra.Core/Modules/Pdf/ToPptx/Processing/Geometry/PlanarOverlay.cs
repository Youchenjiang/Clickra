namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;

/// <summary>How two shapes are combined.</summary>
internal enum OverlayOperation
{
    Union,
    Intersection,
    Difference
}

/// <summary>
/// Combines two shapes given as rings. All edges are put on a fine grid and cut where they cross; an edge belongs
/// to the result when exactly one of its two sides is inside. Kept edges are then joined into rings.
/// </summary>
internal static class PlanarOverlay
{
    // Grid steps per point. Page coordinates stay below 2^25 steps, so the products below are exact in a double.
    private const double Grid = 512;
    private const int MaxEdges = 12000;
    private const int MaxCutPasses = 5;

    /// <summary>The rings of one shape and the rule that tells its inside from its outside.</summary>
    internal readonly record struct Operand(IReadOnlyList<IReadOnlyList<PointD>> Rings, bool EvenOdd)
    {
        public bool Covers(int winding) => EvenOdd ? (winding & 1) != 0 : winding != 0;
    }

    private readonly record struct Node(long X, long Y) : IComparable<Node>
    {
        public int CompareTo(Node other) => X != other.X ? X.CompareTo(other.X) : Y.CompareTo(other.Y);
    }

    private readonly record struct Edge(Node From, Node To, int Owner)
    {
        public long MinX => Math.Min(From.X, To.X);
        public long MaxX => Math.Max(From.X, To.X);
        public long MinY => Math.Min(From.Y, To.Y);
        public long MaxY => Math.Max(From.Y, To.Y);
    }

    /// <summary>One undirected edge with how often each shape passes along it, counted from low to high node.</summary>
    private sealed class SharedEdge(Node low, Node high)
    {
        public Node Low { get; } = low;
        public Node High { get; } = high;

        private readonly int[] _winding = new int[2];

        public int WindingOf(int owner) => _winding[owner];

        public void Wind(int owner, int turns) => _winding[owner] += turns;
    }

    /// <summary>
    /// Returns rings with the inside always on the same side, or null when the shapes have too many edges.
    /// </summary>
    public static List<PointD[]>? Combine(Operand first, Operand second, OverlayOperation operation)
    {
        var edges = new List<Edge>();
        AddEdges(edges, first.Rings, 0);
        AddEdges(edges, second.Rings, 1);
        if (edges.Count > MaxEdges)
            return null;

        for (int pass = 0; pass < MaxCutPasses && CutAtCrossings(edges); pass++)
        {
            if (edges.Count > 2 * MaxEdges)
                return null;
        }

        List<SharedEdge> shared = Share(edges);
        bool IsInside(int[] winding) => Holds(operation, first.Covers(winding[0]), second.Covers(winding[1]));

        var kept = new List<(Node From, Node To)>();
        int[] left = new int[2], right = new int[2];
        foreach (SharedEdge edge in shared)
        {
            ReadSides(shared, edge, left, right);
            bool insideLeft = IsInside(left), insideRight = IsInside(right);
            if (insideLeft != insideRight)
                kept.Add(insideLeft ? (edge.Low, edge.High) : (edge.High, edge.Low));
        }
        return JoinRings(kept);
    }

    private static bool Holds(OverlayOperation operation, bool inFirst, bool inSecond) => operation switch
    {
        OverlayOperation.Union => inFirst || inSecond,
        OverlayOperation.Intersection => inFirst && inSecond,
        _ => inFirst && !inSecond,
    };

    private static void AddEdges(List<Edge> edges, IReadOnlyList<IReadOnlyList<PointD>> rings, int owner)
    {
        foreach (IReadOnlyList<PointD> ring in rings)
        {
            if (ring.Count < 3)
                continue;
            Node previous = Snap(ring[^1]);
            foreach (PointD point in ring)
            {
                Node node = Snap(point);
                if (node != previous)
                    edges.Add(new Edge(previous, node, owner));
                previous = node;
            }
        }
    }

    private static Node Snap(PointD point) =>
        new((long)Math.Round(point.X * Grid), (long)Math.Round(point.Y * Grid));

    /// <summary>Cuts edges where they cross or touch. Returns false when nothing had to be cut.</summary>
    private static bool CutAtCrossings(List<Edge> edges)
    {
        List<Node>?[] cuts = FindAllCuts(edges);
        bool changed = false;
        for (int i = 0; i < cuts.Length; i++)
        {
            if (cuts[i] is not { } nodes)
                continue;
            changed = true;
            CutEdge(edges, i, nodes);
        }
        return changed;
    }

    private static List<Node>?[] FindAllCuts(List<Edge> edges)
    {
        edges.Sort((a, b) => a.MinY.CompareTo(b.MinY));
        var cuts = new List<Node>?[edges.Count];
        for (int i = 0; i < edges.Count; i++)
        {
            for (int j = i + 1; j < edges.Count && edges[j].MinY <= edges[i].MaxY; j++)
            {
                if (edges[j].MinX <= edges[i].MaxX && edges[j].MaxX >= edges[i].MinX)
                    FindCuts(edges[i], edges[j], ref cuts[i], ref cuts[j]);
            }
        }

        return cuts;
    }

    /// <summary>The first piece takes the place of the edge, the others go to the end of the list.</summary>
    private static void CutEdge(List<Edge> edges, int index, List<Node> nodes)
    {
        Edge edge = edges[index];
        nodes.Sort((a, b) => Along(edge, a).CompareTo(Along(edge, b)));
        Node from = edge.From;
        bool first = true;
        foreach (Node node in nodes.Append(edge.To))
        {
            if (node == from)
                continue;
            var piece = new Edge(from, node, edge.Owner);
            if (first)
                edges[index] = piece;
            else
                edges.Add(piece);
            first = false;
            from = node;
        }
    }

    private static double Along(Edge edge, Node node) =>
        (double)(node.X - edge.From.X) * (edge.To.X - edge.From.X) +
        (double)(node.Y - edge.From.Y) * (edge.To.Y - edge.From.Y);

    private static double Side(Edge edge, Node node) =>
        (double)(edge.To.X - edge.From.X) * (node.Y - edge.From.Y) -
        (double)(edge.To.Y - edge.From.Y) * (node.X - edge.From.X);

    private static void FindCuts(Edge a, Edge b, ref List<Node>? cutsA, ref List<Node>? cutsB)
    {
        double a1 = Side(b, a.From), a2 = Side(b, a.To), b1 = Side(a, b.From), b2 = Side(a, b.To);
        AddTouch(a, b.From, b1, ref cutsA);
        AddTouch(a, b.To, b2, ref cutsA);
        AddTouch(b, a.From, a1, ref cutsB);
        AddTouch(b, a.To, a2, ref cutsB);
        if (a1 * a2 >= 0 || b1 * b2 >= 0)
            return;

        double t = a1 / (a1 - a2);
        var crossing = new Node(
            (long)Math.Round(a.From.X + t * (a.To.X - a.From.X)),
            (long)Math.Round(a.From.Y + t * (a.To.Y - a.From.Y)));
        AddCut(a, crossing, ref cutsA);
        AddCut(b, crossing, ref cutsB);
    }

    private static void AddTouch(Edge edge, Node node, double side, ref List<Node>? cuts)
    {
        if (side == 0 && node.X >= edge.MinX && node.X <= edge.MaxX && node.Y >= edge.MinY && node.Y <= edge.MaxY)
            AddCut(edge, node, ref cuts);
    }

    private static void AddCut(Edge edge, Node node, ref List<Node>? cuts)
    {
        if (node != edge.From && node != edge.To)
            (cuts ??= []).Add(node);
    }

    private static List<SharedEdge> Share(List<Edge> edges)
    {
        var byEnds = new Dictionary<(Node, Node), SharedEdge>();
        foreach (Edge edge in edges)
        {
            bool forward = edge.From.CompareTo(edge.To) < 0;
            (Node low, Node high) = forward ? (edge.From, edge.To) : (edge.To, edge.From);
            if (!byEnds.TryGetValue((low, high), out SharedEdge? shared))
                byEnds[(low, high)] = shared = new SharedEdge(low, high);
            shared.Wind(edge.Owner, forward ? 1 : -1);
        }
        return byEnds.Values.Where(edge => edge.WindingOf(0) != 0 || edge.WindingOf(1) != 0).ToList();
    }

    /// <summary>
    /// Winding numbers just left and right of an edge, seen from its low to its high node with y pointing down.
    /// A ray from the middle of the edge counts the edges it crosses; it runs along x, or along y when the edge
    /// itself is horizontal.
    /// </summary>
    private static void ReadSides(List<SharedEdge> edges, SharedEdge edge, int[] left, int[] right)
    {
        left[0] = left[1] = 0;
        bool horizontal = edge.Low.Y == edge.High.Y;
        double middleX = (edge.Low.X + edge.High.X) / 2.0, middleY = (edge.Low.Y + edge.High.Y) / 2.0;
        foreach (SharedEdge other in edges)
        {
            if (ReferenceEquals(other, edge))
                continue;
            int crossing = horizontal
                ? -Crossing(other.Low.Y, other.Low.X, other.High.Y, other.High.X, middleY, middleX)
                : Crossing(other.Low.X, other.Low.Y, other.High.X, other.High.Y, middleX, middleY);
            left[0] += crossing * other.WindingOf(0);
            left[1] += crossing * other.WindingOf(1);
        }

        // The ray looks towards smaller x (or y); the edge itself separates that side from the other one.
        int own = horizontal ? -1 : Math.Sign(edge.High.Y - edge.Low.Y);
        right[0] = left[0] + own * edge.WindingOf(0);
        right[1] = left[1] + own * edge.WindingOf(1);
        bool nearSideIsLeft = horizontal || edge.High.Y < edge.Low.Y;
        if (nearSideIsLeft)
            return;
        (left[0], right[0]) = (right[0], left[0]);
        (left[1], right[1]) = (right[1], left[1]);
    }

    /// <summary>+1 or -1 when the edge crosses the ray from (x, y) towards smaller x, by its y direction.</summary>
    private static int Crossing(double x0, double y0, double x1, double y1, double x, double y)
    {
        bool down = y0 <= y && y1 > y, up = y1 <= y && y0 > y;
        if (!down && !up)
            return 0;
        double at = x0 + (y - y0) / (y1 - y0) * (x1 - x0);
        if (at >= x)
            return 0;
        return down ? 1 : -1;
    }

    private static List<PointD[]> JoinRings(List<(Node From, Node To)> edges)
    {
        var outgoing = new Dictionary<Node, List<Node>>();
        foreach ((Node from, Node to) in edges)
        {
            if (!outgoing.TryGetValue(from, out List<Node>? targets))
                outgoing[from] = targets = [];
            targets.Add(to);
        }

        var rings = new List<PointD[]>();
        foreach ((Node start, Node _) in edges)
        {
            if (outgoing.TryGetValue(start, out List<Node>? open) && open.Count > 0 &&
                FollowRing(outgoing, start) is { Length: >= 3 } ring)
            {
                rings.Add(ring);
            }
        }
        return rings;
    }

    private static PointD[]? FollowRing(Dictionary<Node, List<Node>> outgoing, Node start)
    {
        var nodes = new List<Node> { start };
        Node previous = start, current = TakeNext(outgoing, start, start);
        while (current != start)
        {
            nodes.Add(current);
            if (!outgoing.TryGetValue(current, out List<Node>? targets) || targets.Count == 0)
                return null;
            Node next = TakeNext(outgoing, previous, current);
            previous = current;
            current = next;
        }
        return Simplify(nodes);
    }

    /// <summary>Where several rings meet, takes the sharpest turn so that they stay separate.</summary>
    private static Node TakeNext(Dictionary<Node, List<Node>> outgoing, Node previous, Node current)
    {
        List<Node> targets = outgoing[current];
        int best = 0;
        if (targets.Count > 1 && previous != current)
        {
            double back = Math.Atan2(previous.Y - current.Y, previous.X - current.X), bestTurn = double.MaxValue;
            for (int i = 0; i < targets.Count; i++)
            {
                double turn = Math.Atan2(targets[i].Y - current.Y, targets[i].X - current.X) - back;
                while (turn <= 1e-12)
                    turn += 2 * Math.PI;
                if (turn < bestTurn)
                    (bestTurn, best) = (turn, i);
            }
        }
        Node next = targets[best];
        targets.RemoveAt(best);
        return next;
    }

    private static PointD[] Simplify(List<Node> nodes)
    {
        var points = new List<PointD>(nodes.Count);
        for (int i = 0; i < nodes.Count; i++)
        {
            Node before = nodes[(i + nodes.Count - 1) % nodes.Count], node = nodes[i], after = nodes[(i + 1) % nodes.Count];
            if (Side(new Edge(before, after, 0), node) != 0)
                points.Add(new PointD(node.X / Grid, node.Y / Grid));
        }
        return points.ToArray();
    }
}
