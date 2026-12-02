using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace VectorEditor.Model;

public sealed class VectorProject
{
    public const int UndoLimit = 5;

    private ImmutableArray<Shape> shapes = ImmutableArray<Shape>.Empty;
    private readonly LinkedList<ImmutableArray<Shape>> history = new();

    // Последняя фигура рисуется сверху
    public ImmutableArray<Shape> Shapes => shapes;
    public bool CanUndo => history.Count > 0;

    public Guid Add(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        shape.Validate();
        if (shapes.Any(existing => existing.Id == shape.Id))
            throw new ArgumentException("Фигура с таким идентификатором уже существует.");
        Commit(shapes.Add(shape));
        return shape.Id;
    }

    public void Move(Guid id, double dx, double dy)
    {
        Shape shape = shapes[IndexOf(id)];
        if (dx == 0 && dy == 0)
            return;
        Update(shape.Transform(p => new Point(p.X + dx, p.Y + dy), 1, 1));
    }

    public void Resize(Guid id, double scaleX, double scaleY)
    {
        Shape shape = shapes[IndexOf(id)];
        if (scaleX <= 0 || scaleY <= 0 || !double.IsFinite(scaleX) || !double.IsFinite(scaleY))
            throw new ArgumentException("Коэффициенты масштаба должны быть положительными числами.");
        if (scaleX == 1 && scaleY == 1)
            return;

        Point anchor = shape.Anchor;
        Update(shape.Transform(ScalePoint, scaleX, scaleY));

        Point ScalePoint(Point point)
        {
            double x = anchor.X + (point.X - anchor.X) * scaleX;
            double y = anchor.Y + (point.Y - anchor.Y) * scaleY;
            return new Point(x, y);
        }
    }

    public void SetStyle(Guid id, ShapeStyle style) =>
        Update(shapes[IndexOf(id)] with { Style = style });

    // Записывает итоговую геометрию
    public void Update(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        int index = IndexOf(shape.Id);
        Shape previous = shapes[index];
        if (previous.GetType() != shape.GetType())
            throw new ArgumentException("Тип существующей фигуры изменить нельзя.");
        shape.Validate();
        if (previous == shape)
            return;

        // Сравниваем координаты вершин
        if (previous is PolygonShape oldPolygon && shape is PolygonShape newPolygon &&
            oldPolygon.Style == newPolygon.Style && oldPolygon.Points.SequenceEqual(newPolygon.Points))
            return;

        Commit(shapes.SetItem(index, shape));
    }

    public void Remove(Guid id) => Commit(shapes.RemoveAt(IndexOf(id)));

    public bool Undo()
    {
        var previous = history.Last;
        if (previous == null)
            return false;
        shapes = previous.Value;
        history.RemoveLast();
        return true;
    }

    internal static VectorProject FromShapes(ImmutableArray<Shape> items)
    {
        if (items.IsDefault)
            throw new ArgumentException("Список фигур отсутствует.");
        var ids = new HashSet<Guid>();
        foreach (Shape shape in items)
        {
            ArgumentNullException.ThrowIfNull(shape);
            shape.Validate();
            if (!ids.Add(shape.Id))
                throw new ArgumentException("В проекте повторяется идентификатор фигуры.");
        }
        return new VectorProject { shapes = items };
    }

    private int IndexOf(Guid id)
    {
        for (int i = 0; i < shapes.Length; i++)
            if (shapes[i].Id == id)
                return i;
        throw new KeyNotFoundException($"Фигура {id} отсутствует в проекте.");
    }

    private void Commit(ImmutableArray<Shape> next)
    {
        history.AddLast(shapes);
        if (history.Count > UndoLimit)
            history.RemoveFirst();
        shapes = next;
    }
}
