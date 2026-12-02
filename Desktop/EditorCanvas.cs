using System.Drawing.Drawing2D;
using VectorEditor.Model;
using ModelPoint = VectorEditor.Model.Point;

namespace VectorEditor.Desktop;

internal sealed class EditorCanvas : Control
{
    public static readonly Size SheetSize = new(880, 580);
    private static readonly Color Accent = Color.FromArgb(35, 103, 95);
    private VectorProject project = new();
    private Guid? selectedId;
    private Shape? dragOriginal;
    private Shape? preview;
    private ModelPoint dragStart;
    private RectangleF dragBounds;
    private int activeHandle = -1;
    private bool panning;
    private bool initialized;
    private PointF panStart;
    private System.Drawing.Point mouseStart;
    private PointF offset;
    private float zoom = 1;

    public event Action<Guid?>? SelectionChanged;
    public event Action<Shape>? EditCompleted;
    public event Action<float>? ZoomChanged;
    public bool GridVisible { get; set; } = true;
    public VectorProject Project
    {
        get => project;
        set
        {
            project = value;
            SelectShape(null);
        }
    }

    public EditorCanvas()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        TabStop = true;
        BackColor = Color.FromArgb(229, 235, 232);
        AccessibleName = "Холст";
    }

    public void SelectShape(Guid? id)
    {
        if (selectedId != id)
        {
            selectedId = id;
            SelectionChanged?.Invoke(id);
        }
        Invalidate();
    }

    public void FitSheet()
    {
        if (ClientSize.Width < 70 || ClientSize.Height < 70)
            return;
        zoom = Math.Clamp(Math.Min((ClientSize.Width - 64f) / SheetSize.Width,
            (ClientSize.Height - 64f) / SheetSize.Height), 0.1f, 4f);
        offset = new PointF((ClientSize.Width - SheetSize.Width * zoom) / 2,
            (ClientSize.Height - SheetSize.Height * zoom) / 2);
        initialized = true;
        ZoomChanged?.Invoke(zoom);
        Invalidate();
    }

    public void ZoomBy(float factor) =>
        ZoomAt(new System.Drawing.Point(ClientSize.Width / 2, ClientSize.Height / 2), factor);

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (!initialized)
            FitSheet();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var matrix = new Matrix(zoom, 0, 0, zoom, offset.X, offset.Y);
        graphics.Transform = matrix;
        using var shadow = new SolidBrush(Color.FromArgb(32, 33, 59, 51));
        graphics.FillRectangle(shadow, 5 / zoom, 7 / zoom, SheetSize.Width, SheetSize.Height);
        graphics.FillRectangle(Brushes.White, 0, 0, SheetSize.Width, SheetSize.Height);
        if (GridVisible && zoom >= 0.35f)
            DrawGrid(graphics);

        foreach (Shape shape in project.Shapes)
            ShapeDrawing.Draw(graphics, preview?.Id == shape.Id ? preview : shape);

        Shape? selected = preview ?? project.Shapes.FirstOrDefault(s => s.Id == selectedId);
        if (selected is not null)
            DrawSelection(graphics, selected);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        ZoomAt(e.Location, (float)Math.Pow(1.15, e.Delta / 120.0));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left && e.Button != MouseButtons.Middle)
            return;
        Focus();
        mouseStart = e.Location;
        if (e.Button == MouseButtons.Middle)
        {
            panning = true;
            panStart = offset;
            Cursor = Cursors.Hand;
            Capture = true;
            return;
        }

        dragStart = ModelLocation(e.Location);
        Shape? selected = project.Shapes.FirstOrDefault(s => s.Id == selectedId);
        activeHandle = selected is null ? -1 : HitHandle(selected, dragStart);
        dragOriginal = activeHandle >= 0 ? selected : HitShape(dragStart);
        SelectShape(dragOriginal?.Id);
        if (dragOriginal is not null)
        {
            dragBounds = ShapeDrawing.Bounds(dragOriginal);
            Capture = true;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (panning)
        {
            offset = new PointF(panStart.X + e.X - mouseStart.X, panStart.Y + e.Y - mouseStart.Y);
            Invalidate();
        }
        else if (dragOriginal is not null && (preview is not null || e.Location != mouseStart))
        {
            preview = PreviewAt(e.Location);
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if ((panning && e.Button != MouseButtons.Middle) ||
            (!panning && e.Button != MouseButtons.Left))
            return;
        Shape? result = dragOriginal is not null && e.Location != mouseStart
            ? PreviewAt(e.Location) : null;
        EndGesture();
        Capture = false;
        if (result is not null)
            EditCompleted?.Invoke(result);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture)
            EndGesture();
    }

    private void EndGesture()
    {
        panning = false;
        preview = null;
        dragOriginal = null;
        Cursor = Cursors.Default;
        Invalidate();
    }

    private Shape PreviewAt(System.Drawing.Point location)
    {
        Shape shape = dragOriginal!;
        ModelPoint point = ModelLocation(location);
        double dx = point.X - dragStart.X, dy = point.Y - dragStart.Y;
        if (activeHandle < 0)
            return shape.Transform(p => new ModelPoint(p.X + dx, p.Y + dy), 1, 1);
        if (shape is LineShape line)
            return activeHandle == 0
                ? line with { Start = new ModelPoint(line.Start.X + dx, line.Start.Y + dy) }
                : line with { End = new ModelPoint(line.End.X + dx, line.End.Y + dy) };

        double scaleX = dragBounds.Width <= 0 ? 1 : Math.Max(4, dragBounds.Width + dx) / dragBounds.Width;
        double scaleY = dragBounds.Height <= 0 ? 1 : Math.Max(4, dragBounds.Height + dy) / dragBounds.Height;
        return shape.Transform(p => new ModelPoint(
            dragBounds.Left + (p.X - dragBounds.Left) * scaleX,
            dragBounds.Top + (p.Y - dragBounds.Top) * scaleY), scaleX, scaleY);
    }

    private Shape? HitShape(ModelPoint location)
    {
        PointF point = ShapeDrawing.ToScreenPoint(location);
        for (int i = project.Shapes.Length - 1; i >= 0; i--)
        {
            Shape shape = project.Shapes[i];
            using var path = ShapeDrawing.Path(shape);
            using var hitPen = new Pen(Color.Black, Math.Max(10 / zoom, (float)shape.Style.StrokeWidth));
            if ((shape is not LineShape && path.IsVisible(point)) || path.IsOutlineVisible(point, hitPen))
                return shape;
        }
        return null;
    }

    private int HitHandle(Shape shape, ModelPoint point)
    {
        PointF[] handles = Handles(shape);
        for (int i = 0; i < handles.Length; i++)
            if (Math.Abs(handles[i].X - point.X) <= 9 / zoom &&
                Math.Abs(handles[i].Y - point.Y) <= 9 / zoom)
                return i;
        return -1;
    }

    private static PointF[] Handles(Shape shape)
    {
        if (shape is LineShape line)
            return [ShapeDrawing.ToScreenPoint(line.Start), ShapeDrawing.ToScreenPoint(line.End)];
        RectangleF bounds = ShapeDrawing.Bounds(shape);
        return [new PointF(bounds.Right, bounds.Bottom)];
    }

    private void DrawSelection(Graphics graphics, Shape selected)
    {
        using var pen = new Pen(Accent, 1.3f / zoom);
        if (selected is not LineShape)
        {
            RectangleF bounds = ShapeDrawing.Bounds(selected);
            pen.DashStyle = DashStyle.Dash;
            graphics.DrawRectangle(pen, bounds.X, bounds.Y, bounds.Width, bounds.Height);
            pen.DashStyle = DashStyle.Solid;
        }
        float radius = 4.5f / zoom;
        foreach (PointF point in Handles(selected))
        {
            graphics.FillRectangle(Brushes.White, point.X - radius, point.Y - radius, 2 * radius, 2 * radius);
            graphics.DrawRectangle(pen, point.X - radius, point.Y - radius, 2 * radius, 2 * radius);
        }
    }

    private void DrawGrid(Graphics graphics)
    {
        using var brush = new SolidBrush(Color.FromArgb(198, 214, 207));
        float dot = 1.7f / zoom;
        for (int x = 20; x < SheetSize.Width; x += 20)
            for (int y = 20; y < SheetSize.Height; y += 20)
                graphics.FillEllipse(brush, x - dot / 2, y - dot / 2, dot, dot);
    }

    private ModelPoint ModelLocation(System.Drawing.Point location) =>
        new((location.X - offset.X) / zoom, (location.Y - offset.Y) / zoom);

    private void ZoomAt(System.Drawing.Point location, float factor)
    {
        ModelPoint anchor = ModelLocation(location);
        zoom = Math.Clamp(zoom * factor, 0.1f, 4f);
        offset = new PointF(location.X - (float)anchor.X * zoom,
            location.Y - (float)anchor.Y * zoom);
        ZoomChanged?.Invoke(zoom);
        Invalidate();
    }
}
