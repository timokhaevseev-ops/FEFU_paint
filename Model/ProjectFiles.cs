using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Xml.Linq;

namespace VectorEditor.Model;

public static class ProjectFiles
{
    private const int FormatVersion = 1;
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    private sealed record ProjectData(int Version, ImmutableArray<Shape> Shapes);

    public static void Save(VectorProject project, string path)
    {
        string json = JsonSerializer.Serialize(new ProjectData(FormatVersion, project.Shapes), JsonOptions);
        path = Path.GetFullPath(path);
        string temporary = Path.Combine(Path.GetDirectoryName(path)!, $".{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporary, json);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    public static VectorProject Load(string path)
    {
        string json = File.ReadAllText(path);
        try
        {
            var data = JsonSerializer.Deserialize<ProjectData>(json, JsonOptions);
            if (data is null || data.Version != FormatVersion)
                throw new InvalidDataException("Версия формата проекта не поддерживается.");
            return VectorProject.FromShapes(data.Shapes);
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            throw new InvalidDataException("Файл проекта содержит некорректные данные.", exception);
        }
    }

    public static void ExportSvg(VectorProject project, string path)
    {
        ImmutableArray<Shape> shapes = project.Shapes;
        var root = new XElement(Svg + "svg", new XAttribute("viewBox", GetViewBox(shapes)),
            shapes.Select(ToSvg));
        new XDocument(root).Save(path);
    }

    private static XElement ToSvg(Shape shape)
    {
        XElement element = shape switch
        {
            RectangleShape r => new XElement(Svg + "rect", Number("x", r.Origin.X),
                Number("y", r.Origin.Y), Number("width", r.Width), Number("height", r.Height)),
            EllipseShape e => CreateSvgEllipse(e),
            LineShape l => new XElement(Svg + "line", Number("x1", l.Start.X), Number("y1", l.Start.Y),
                Number("x2", l.End.X), Number("y2", l.End.Y)),
            PolygonShape p => new XElement(Svg + "polygon",
                new XAttribute("points", string.Join(" ", p.Points.Select(point => $"{Format(point.X)},{Format(point.Y)}")))),
            _ => throw new InvalidOperationException("Тип фигуры не поддерживается.")
        };
        element.Add(new XAttribute("fill", shape is LineShape ? "none" : shape.Style.Fill),
            new XAttribute("stroke", shape.Style.Stroke), Number("stroke-width", shape.Style.StrokeWidth),
            new XAttribute("stroke-linejoin", "round"));
        return element;
    }

    private static XElement CreateSvgEllipse(EllipseShape ellipse)
    {
        double radiusX = ellipse.Width / 2;
        double radiusY = ellipse.Height / 2;
        double centerX = ellipse.Origin.X + radiusX;
        double centerY = ellipse.Origin.Y + radiusY;

        return new XElement(Svg + "ellipse", Number("cx", centerX), Number("cy", centerY),
            Number("rx", radiusX), Number("ry", radiusY));
    }

    private static string GetViewBox(ImmutableArray<Shape> shapes)
    {
        if (shapes.IsEmpty)
            return "0 0 800 600";

        double left = double.PositiveInfinity, top = double.PositiveInfinity;
        double right = double.NegativeInfinity, bottom = double.NegativeInfinity;
        foreach (Shape shape in shapes)
        {
            double padding = 8 + (shape.Style.Stroke == "none" ? 0 : shape.Style.StrokeWidth / 2);
            foreach (Point point in BoundsPoints(shape))
            {
                left = Math.Min(left, point.X - padding);
                top = Math.Min(top, point.Y - padding);
                right = Math.Max(right, point.X + padding);
                bottom = Math.Max(bottom, point.Y + padding);
            }
        }
        double width = Math.Max(1, right - left);
        double height = Math.Max(1, bottom - top);
        if (!double.IsFinite(width) || !double.IsFinite(height))
            throw new InvalidOperationException("Размер области рисунка превышает диапазон SVG-экспорта.");
        return string.Join(" ", Format(left), Format(top), Format(width), Format(height));
    }

    private static IEnumerable<Point> BoundsPoints(Shape shape) => shape switch
    {
        RectangleShape r => new[] { r.Origin, new Point(r.Origin.X + r.Width, r.Origin.Y + r.Height) },
        EllipseShape e => new[] { e.Origin, new Point(e.Origin.X + e.Width, e.Origin.Y + e.Height) },
        LineShape l => new[] { l.Start, l.End },
        PolygonShape p => p.Points,
        _ => throw new InvalidOperationException("Тип фигуры не поддерживается.")
    };

    private static XAttribute Number(string name, double value) => new(name, Format(value));
    private static string Format(double value) => value.ToString("R", CultureInfo.InvariantCulture);
}
