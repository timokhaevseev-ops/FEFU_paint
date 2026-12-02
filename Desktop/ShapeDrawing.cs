using System.Drawing.Drawing2D;
using VectorEditor.Model;
using ModelPoint = VectorEditor.Model.Point;

namespace VectorEditor.Desktop;

internal static class ShapeDrawing
{
    public static GraphicsPath Path(Shape shape)
    {
        var path = new GraphicsPath();
        switch (shape)
        {
            case RectangleShape r:
                path.AddRectangle(Box(r.Origin, r.Width, r.Height));
                break;
            case EllipseShape e:
                path.AddEllipse(Box(e.Origin, e.Width, e.Height));
                break;
            case LineShape l:
                path.AddLine(ToScreenPoint(l.Start), ToScreenPoint(l.End));
                break;
            case PolygonShape p:
                path.AddPolygon(p.Points.Select(ToScreenPoint).ToArray());
                break;
        }
        return path;
    }

    public static void Draw(Graphics graphics, Shape shape)
    {
        using var path = Path(shape);
        if (shape is not LineShape && shape.Style.Fill != "none")
        {
            using var brush = new SolidBrush(ColorTranslator.FromHtml(shape.Style.Fill));
            graphics.FillPath(brush, path);
        }
        if (shape.Style.Stroke != "none" && shape.Style.StrokeWidth > 0)
        {
            using var pen = new Pen(ColorTranslator.FromHtml(shape.Style.Stroke),
                (float)shape.Style.StrokeWidth) { LineJoin = LineJoin.Round };
            graphics.DrawPath(pen, path);
        }
    }

    public static RectangleF Bounds(Shape shape)
    {
        using var path = Path(shape);
        return path.GetBounds();
    }

    public static PointF ToScreenPoint(ModelPoint point) => new((float)point.X, (float)point.Y);

    private static RectangleF Box(ModelPoint origin, double width, double height) =>
        new((float)origin.X, (float)origin.Y, (float)width, (float)height);
}
