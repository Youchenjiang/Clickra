using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Layers;

/// <summary>Draws the built-in shapes as outlines.</summary>
internal static class BasicOutline
{
    /// <summary>Handle length for a quarter circle of radius 1.</summary>
    private const double Quarter = 0.5522847498;

    public static OutlinePath Create(BasicShape shape)
    {
        RectD box = shape.Bounds;
        (double rx, double ry) = shape.Kind switch
        {
            BasicShapeKind.Ellipse => (box.Width / 2, box.Height / 2),
            BasicShapeKind.RoundedRectangle => (shape.Radius, shape.Radius),
            _ => (0, 0),
        };
        if (rx <= 0)
            return OutlinePath.FromRing(box.ToRing());

        var path = new OutlinePath(new PointD(box.X0 + rx, box.Y0)) { IsClosed = true };
        void Corner(PointD corner, PointD end)
        {
            PointD start = path.End;
            path.Steps.Add(new OutlineStep(end, start + (corner - start) * Quarter, end + (corner - end) * Quarter));
        }
        path.Steps.Add(new OutlineStep(new PointD(box.X1 - rx, box.Y0)));
        Corner(new PointD(box.X1, box.Y0), new PointD(box.X1, box.Y0 + ry));
        path.Steps.Add(new OutlineStep(new PointD(box.X1, box.Y1 - ry)));
        Corner(new PointD(box.X1, box.Y1), new PointD(box.X1 - rx, box.Y1));
        path.Steps.Add(new OutlineStep(new PointD(box.X0 + rx, box.Y1)));
        Corner(new PointD(box.X0, box.Y1), new PointD(box.X0, box.Y1 - ry));
        path.Steps.Add(new OutlineStep(new PointD(box.X0, box.Y0 + ry)));
        Corner(new PointD(box.X0, box.Y0), new PointD(box.X0 + rx, box.Y0));
        return path;
    }
}
