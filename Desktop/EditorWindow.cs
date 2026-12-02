using System.Collections.Immutable;
using VectorEditor.Model;
using ModelPoint = VectorEditor.Model.Point;

namespace VectorEditor.Desktop;

internal sealed class EditorWindow : Form
{
    private enum Figure { Rectangle, Ellipse, Line, Polygon }

    private static readonly Color Ink = Color.FromArgb(28, 51, 45);
    private static readonly Color Muted = Color.FromArgb(65, 91, 81);
    private static readonly Color Border = Color.FromArgb(210, 224, 217);
    private static readonly Color Green = Color.FromArgb(28, 99, 87);
    private const string ProjectFilter = "Векторный проект (*.vector.json)|*.vector.json|Файлы JSON (*.json)|*.json";

    private readonly EditorCanvas canvas = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly ListBox layers = new()
    {
        Dock = DockStyle.Fill, IntegralHeight = false, BorderStyle = BorderStyle.FixedSingle,
        AccessibleName = "Список фигур"
    };
    private readonly Label selectionLabel = new() { AutoSize = true, ForeColor = Muted };
    private readonly ToolStripStatusLabel zoomLabel = new("100%");
    private readonly ToolStripStatusLabel countLabel = new();
    private readonly Button fillButton;
    private readonly Button strokeButton;
    private readonly Button undoButton;
    private readonly Button deleteButton;
    private readonly CheckBox transparentFill = new() { Text = "Без заливки", AutoSize = true };
    private ImmutableArray<Shape> savedShapes;
    private VectorProject project = new();
    private ShapeStyle defaults = new("#91D9BD", "#21594F", 3);
    private string? projectPath;
    private Guid? selectedId;
    private bool syncing;

    public EditorWindow()
    {
        Text = "Векторный редактор";
        ClientSize = new Size(1240, 790);
        MinimumSize = new Size(980, 670);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 10);
        ForeColor = Ink;
        BackColor = Color.White;
        AutoScaleMode = AutoScaleMode.Dpi;

        fillButton = CreateButton("Заливка", () => ChooseColor(fill: true));
        strokeButton = CreateButton("Обводка", () => ChooseColor(fill: false));
        undoButton = CreateButton("Отменить", Undo);
        deleteButton = CreateButton("Удалить", DeleteSelected);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 2, RowCount = 3
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 244));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));

        Control header = CreateHeader();
        layout.Controls.Add(header, 0, 0);
        layout.SetColumnSpan(header, 2);
        layout.Controls.Add(CreateSidebar(), 0, 1);
        layout.Controls.Add(canvas, 1, 1);
        Control status = CreateStatus();
        layout.Controls.Add(status, 0, 2);
        layout.SetColumnSpan(status, 2);
        Controls.Add(layout);

        canvas.SelectionChanged += id =>
        {
            selectedId = id;
            RefreshSelection();
        };
        canvas.EditCompleted += shape =>
        {
            project.Update(shape);
            RefreshProject();
        };
        canvas.ZoomChanged += zoom => zoomLabel.Text = $"{zoom:P0}";
        layers.SelectedIndexChanged += (_, _) =>
        {
            if (!syncing)
                canvas.SelectShape((layers.SelectedItem as LayerItem)?.Id);
        };
        transparentFill.CheckedChanged += (_, _) =>
        {
            if (!syncing)
                ChangeStyle(CurrentStyle() with { Fill = transparentFill.Checked ? "none" : "#91D9BD" });
        };
        FormClosing += (_, e) => e.Cancel = !ConfirmCloseProject();
        Shown += (_, _) =>
        {
            canvas.FitSheet();
            canvas.Focus();
        };

        savedShapes = project.Shapes;
        canvas.Project = project;
        RefreshProject();
    }

    private Control CreateHeader()
    {
        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty,
            Padding = new Padding(14, 12, 10, 8), BackColor = Color.FromArgb(246, 249, 247)
        };
        bar.Controls.Add(new Label
        {
            Text = "Векторный редактор", AutoSize = true, Font = new Font(Font, FontStyle.Bold),
            Margin = new Padding(2, 7, 18, 0)
        });
        bar.Controls.Add(CreateButton("Новый", NewProject));
        bar.Controls.Add(CreateButton("Открыть…", OpenProject));
        bar.Controls.Add(CreateButton("Сохранить", () => SaveProject(), primary: true));
        bar.Controls.Add(CreateButton("Экспорт SVG…", ExportSvg));
        bar.Controls.Add(CreateButton("−", () => canvas.ZoomBy(1 / 1.2f)));
        bar.Controls.Add(CreateButton("+", () => canvas.ZoomBy(1.2f)));
        bar.Controls.Add(CreateButton("Вписать лист", canvas.FitSheet));
        var grid = new CheckBox
        {
            Text = "Сетка", Checked = true, AutoSize = true, Margin = new Padding(6, 8, 0, 0)
        };
        grid.CheckedChanged += (_, _) =>
        {
            canvas.GridVisible = grid.Checked;
            canvas.Invalidate();
        };
        bar.Controls.Add(grid);
        return bar;
    }

    private Control CreateSidebar()
    {
        var sidebar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(12, 14, 10, 10),
            ColumnCount = 1, RowCount = 8
        };
        for (int i = 0; i < 6; i++)
            sidebar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        sidebar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        sidebar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        sidebar.Controls.Add(SectionTitle("Добавить фигуру"), 0, 0);
        var tools = CreateFlow();
        tools.Controls.Add(CreateButton("Прямоугольник", () => AddShape(Figure.Rectangle)));
        tools.Controls.Add(CreateButton("Эллипс", () => AddShape(Figure.Ellipse)));
        tools.Controls.Add(CreateButton("Линия", () => AddShape(Figure.Line)));
        tools.Controls.Add(CreateButton("Многоугольник", () => AddShape(Figure.Polygon)));
        sidebar.Controls.Add(tools, 0, 1);
        sidebar.Controls.Add(SectionTitle("Цвета"), 0, 2);
        var colors = CreateFlow();
        colors.Controls.Add(fillButton);
        colors.Controls.Add(strokeButton);
        colors.Controls.Add(transparentFill);
        sidebar.Controls.Add(colors, 0, 3);
        sidebar.Controls.Add(SectionTitle("Фигуры"), 0, 4);
        selectionLabel.Margin = new Padding(0, 0, 0, 8);
        sidebar.Controls.Add(selectionLabel, 0, 5);
        sidebar.Controls.Add(layers, 0, 6);
        var editing = CreateFlow();
        editing.Controls.Add(undoButton);
        editing.Controls.Add(deleteButton);
        sidebar.Controls.Add(editing, 0, 7);
        return sidebar;
    }

    private Control CreateStatus()
    {
        var status = new StatusStrip { Dock = DockStyle.Fill, BackColor = Color.FromArgb(246, 249, 247) };
        status.Items.Add(countLabel);
        status.Items.Add(new ToolStripStatusLabel("Колесо — масштаб · средняя кнопка — перемещение холста")
        {
            Spring = true, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Muted
        });
        status.Items.Add(zoomLabel);
        return status;
    }

    private static Label SectionTitle(string title) =>
        new() { Text = title, AutoSize = true, ForeColor = Ink, Margin = new Padding(0, 10, 0, 6) };

    private static FlowLayoutPanel CreateFlow() => new()
    {
        Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Margin = Padding.Empty
    };

    private static Button CreateButton(string caption, Action action, bool primary = false)
    {
        var button = new Button
        {
            Text = caption, AutoSize = true, Height = 33, FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Green : Color.White, ForeColor = primary ? Color.White : Ink,
            Padding = new Padding(6, 1, 6, 1), Margin = new Padding(0, 2, 5, 4)
        };
        button.FlatAppearance.BorderColor = primary ? Green : Border;
        button.Click += (_, _) => action();
        return button;
    }

    private void AddShape(Figure figure)
    {
        Guid id = Guid.NewGuid();
        int shift = (project.Shapes.Length % 9) * 23;
        var origin = new ModelPoint(180 + shift, 115 + shift);
        double x = origin.X, y = origin.Y;
        Shape shape = figure switch
        {
            Figure.Rectangle => new RectangleShape(id, defaults, origin, 170, 112),
            Figure.Ellipse => new EllipseShape(id, defaults, origin, 165, 105),
            Figure.Line => new LineShape(id, defaults, origin, new ModelPoint(x + 178, y + 98)),
            _ => new PolygonShape(id, defaults, ImmutableArray.Create(new ModelPoint(x + 74, y),
                new ModelPoint(x + 154, y + 52), new ModelPoint(x + 126, y + 135),
                new ModelPoint(x + 32, y + 135), new ModelPoint(x, y + 52)))
        };
        project.Add(shape);
        canvas.SelectShape(id);
        RefreshProject();
        canvas.Focus();
    }

    private Shape? CurrentShape() => project.Shapes.FirstOrDefault(shape => shape.Id == selectedId);
    private ShapeStyle CurrentStyle() => CurrentShape()?.Style ?? defaults;

    private void ChooseColor(bool fill)
    {
        ShapeStyle current = CurrentStyle();
        string initial = fill ? current.Fill : current.Stroke;
        using var dialog = new ColorDialog
        {
            Color = initial == "none" ? Color.White : ColorTranslator.FromHtml(initial), FullOpen = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        Color color = dialog.Color;
        string hex = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        ChangeStyle(fill ? current with { Fill = hex } : current with { Stroke = hex });
    }

    private void ChangeStyle(ShapeStyle style)
    {
        if (selectedId is Guid id)
            project.SetStyle(id, style);
        else
            defaults = style;
        RefreshProject();
    }

    private void Undo()
    {
        if (project.Undo())
            RefreshProject();
    }

    private void DeleteSelected()
    {
        if (selectedId is Guid id)
        {
            project.Remove(id);
            RefreshProject();
        }
    }

    private void RefreshProject()
    {
        if (selectedId.HasValue && CurrentShape() is null)
            canvas.SelectShape(null);
        syncing = true;
        layers.BeginUpdate();
        try
        {
            layers.Items.Clear();
            for (int i = project.Shapes.Length - 1; i >= 0; i--)
            {
                Shape shape = project.Shapes[i];
                layers.Items.Add(new LayerItem(shape.Id, $"{ShapeName(shape)} {i + 1}"));
            }
        }
        finally
        {
            layers.EndUpdate();
            syncing = false;
        }
        RefreshSelection();
        countLabel.Text = $"Фигур: {project.Shapes.Length}   ";
        string fileName = projectPath is null ? "Новый рисунок" : Path.GetFileName(projectPath);
        Text = $"{fileName}{(HasChanges ? " *" : "")} — Векторный редактор";
        canvas.Invalidate();
    }

    private void RefreshSelection()
    {
        syncing = true;
        try
        {
            layers.SelectedIndex = -1;
            for (int i = 0; i < layers.Items.Count; i++)
                if (((LayerItem)layers.Items[i]).Id == selectedId)
                {
                    layers.SelectedIndex = i;
                    break;
                }
            Shape? selected = CurrentShape();
            selectionLabel.Text = selected is null ? "Фигура не выбрана" : ShapeName(selected);
            ShapeStyle style = selected?.Style ?? defaults;
            ShowColor(fillButton, style.Fill);
            ShowColor(strokeButton, style.Stroke);
            fillButton.Enabled = transparentFill.Enabled = selected is not LineShape;
            transparentFill.Checked = style.Fill == "none";
            undoButton.Enabled = project.CanUndo;
            deleteButton.Enabled = selected is not null;
        }
        finally { syncing = false; }
    }

    private static void ShowColor(Button button, string hex)
    {
        Color color = hex == "none" ? Color.White : ColorTranslator.FromHtml(hex);
        button.BackColor = color;
        double brightness = (color.R * 299 + color.G * 587 + color.B * 114) / 1000d;
        button.ForeColor = brightness < 135 ? Color.White : Ink;
    }

    private static string ShapeName(Shape shape) => shape switch
    {
        RectangleShape => "Прямоугольник",
        EllipseShape => "Эллипс",
        LineShape => "Линия",
        _ => "Многоугольник"
    };

    private void NewProject()
    {
        if (ConfirmCloseProject())
            ShowProject(new VectorProject(), null);
    }

    private void OpenProject()
    {
        using var dialog = new OpenFileDialog { Filter = ProjectFilter };
        if (dialog.ShowDialog(this) != DialogResult.OK || !ConfirmCloseProject())
            return;
        TryFileAction(() => ShowProject(ProjectFiles.Load(dialog.FileName), dialog.FileName));
    }

    private bool SaveProject(bool choosePath = false)
    {
        string? path = projectPath;
        if (path is null || choosePath)
        {
            using var dialog = new SaveFileDialog
            {
                Filter = ProjectFilter, DefaultExt = "vector.json", FileName = "drawing.vector.json"
            };
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return false;
            path = dialog.FileName;
        }
        return TryFileAction(() =>
        {
            ProjectFiles.Save(project, path);
            projectPath = path;
            savedShapes = project.Shapes;
            RefreshProject();
        });
    }

    private void ExportSvg()
    {
        using var dialog = new SaveFileDialog
        {
            Filter = "Изображение SVG (*.svg)|*.svg", DefaultExt = "svg", FileName = "drawing.svg"
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            TryFileAction(() => ProjectFiles.ExportSvg(project, dialog.FileName));
    }

    private bool TryFileAction(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            MessageBox.Show(this, ex.Message, "Ошибка работы с файлом", MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return false;
        }
    }

    private void ShowProject(VectorProject next, string? path)
    {
        project = next;
        projectPath = path;
        savedShapes = project.Shapes;
        selectedId = null;
        canvas.Project = project;
        canvas.FitSheet();
        RefreshProject();
        canvas.Focus();
    }

    private bool HasChanges => savedShapes != project.Shapes;

    private bool ConfirmCloseProject()
    {
        if (!HasChanges)
            return true;
        DialogResult choice = MessageBox.Show(this, "Сохранить изменения в проекте?", "Векторный редактор",
            MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        return choice == DialogResult.No || (choice == DialogResult.Yes && SaveProject());
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Control | Keys.N: NewProject(); return true;
            case Keys.Control | Keys.O: OpenProject(); return true;
            case Keys.Control | Keys.S: SaveProject(); return true;
            case Keys.Control | Keys.Shift | Keys.S: SaveProject(choosePath: true); return true;
            case Keys.Control | Keys.Z: Undo(); return true;
            case Keys.Delete: DeleteSelected(); return true;
            case Keys.Escape: canvas.SelectShape(null); return true;
            default: return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    private sealed record LayerItem(Guid Id, string Label)
    {
        public override string ToString() => Label;
    }
}
