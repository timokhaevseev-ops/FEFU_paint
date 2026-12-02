using System;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json.Serialization;

namespace VectorEditor.Model;

public readonly record struct Point(double X, double Y);

public sealed record ShapeStyle(string Fill = "#FFFFFF", string Stroke = "#000000",
    double StrokeWidth = 2)
{
    internal void Validate()
    {
        if (!IsColor(Fill) || !IsColor(Stroke))
            throw new ArgumentException("Цвет должен быть в формате #RRGGBB или none.");
        if (!double.IsFinite(StrokeWidth) || StrokeWidth < 0)
            throw new ArgumentOutOfRangeException(nameof(StrokeWidth));
    }

    private static bool IsColor(string? color) =>
        color == "none" || (color is { Length: 7 } && color[0] == '#' &&
            color.Skip(1).All(Uri.IsHexDigit));
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(RectangleShape), "rectangle")]
[JsonDerivedType(typeof(EllipseShape), "ellipse")]
[JsonDerivedType(typeof(LineShape), "line")]
[JsonDerivedType(typeof(PolygonShape), "polygon")]
public abstract record Shape(Guid Id, ShapeStyle Style)
{
    internal abstract Point Anchor { get; }

    // Возвращает преобразованную копию
    public abstract Shape Transform(Func<Point, Point> map, double scaleX, double scaleY);

    internal virtual void Validate()
    {
        if (Id == Guid.Empty)
            throw new ArgumentException("Идентификатор фигуры не может быть пустым.");
        ArgumentNullException.ThrowIfNull(Style);
        Style.Validate();
    }

    protected static void ValidatePoint(Point point)
    {
        if (!double.IsFinite(point.X) || !double.IsFinite(point.Y))
            throw new ArgumentException("Координаты должны быть конечными числами.");
    }

    protected static void ValidateSize(Point origin, double width, double height)
    {
        ValidatePoint(origin);
        if (width <= 0 || height <= 0 || !double.IsFinite(width) || !double.IsFinite(height))
            throw new ArgumentException("Ширина и высота должны быть положительными числами.");
        ValidatePoint(new Point(origin.X + width, origin.Y + height));
    }
}

public sealed record RectangleShape(Guid Id, ShapeStyle Style, Point Origin,
    double Width, double Height) : Shape(Id, Style)
{
    internal override Point Anchor => Origin;

    public override Shape Transform(Func<Point, Point> map, double scaleX, double scaleY) =>
        this with { Origin = map(Origin), Width = Width * scaleX, Height = Height * scaleY };

    internal override void Validate()
    {
        base.Validate();
        ValidateSize(Origin, Width, Height);
    }
}

public sealed record EllipseShape(Guid Id, ShapeStyle Style, Point Origin,
    double Width, double Height) : Shape(Id, Style)
{
    internal override Point Anchor => Origin;

    public override Shape Transform(Func<Point, Point> map, double scaleX, double scaleY) =>
        this with { Origin = map(Origin), Width = Width * scaleX, Height = Height * scaleY };

    internal override void Validate()
    {
        base.Validate();
        ValidateSize(Origin, Width, Height);
    }
}

public sealed record LineShape(Guid Id, ShapeStyle Style, Point Start, Point End) : Shape(Id, Style)
{
    internal override Point Anchor => new(Math.Min(Start.X, End.X), Math.Min(Start.Y, End.Y));

    public override Shape Transform(Func<Point, Point> map, double scaleX, double scaleY)
    {
        Point newStart = map(Start);
        Point newEnd = map(End);
        return this with { Start = newStart, End = newEnd };
    }

    internal override void Validate()
    {
        base.Validate();
        ValidatePoint(Start);
        ValidatePoint(End);
    }
}

public sealed record PolygonShape(Guid Id, ShapeStyle Style, ImmutableArray<Point> Points)
    : Shape(Id, Style)
{
    internal override Point Anchor => new(Points.Min(p => p.X), Points.Min(p => p.Y));

    public override Shape Transform(Func<Point, Point> map, double scaleX, double scaleY) =>
        this with { Points = Points.Select(map).ToImmutableArray() };

    internal override void Validate()
    {
        base.Validate();
        if (Points.IsDefault || Points.Length < 3)
            throw new ArgumentException("Многоугольник должен иметь не менее трёх вершин.");
        foreach (Point point in Points)
            ValidatePoint(point);
    }
}
