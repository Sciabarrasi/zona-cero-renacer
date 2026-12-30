using Godot;

namespace ZonaCero.Game.Ui;

/// <summary>Shortcuts to create interface nodes.</summary>
public static class Make
{
    public static Texture2D Icon(string name) => GD.Load<Texture2D>($"res://icons/{name}.svg");

    public static TextureRect Image(string icon, float size, Color? color = null) => new()
    {
        Texture = Icon(icon), CustomMinimumSize = new Vector2(size, size), Modulate = color ?? ThemeFactory.Ink,
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
    };

    public static Label Label(string text = "", int size = 15, Color? color = null, bool wrap = false)
    {
        var label = new Label
        {
            Text = text, MouseFilter = Control.MouseFilterEnum.Ignore,
            AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off,
        };
        label.AddThemeFontSizeOverride("font_size", size);
        if (color is { } c) label.AddThemeColorOverride("font_color", c);
        return label;
    }

    public static Button Button(string text, Action pressed, string? icon = null, string? tooltip = null)
    {
        var button = new Button
        {
            Text = text, TooltipText = tooltip ?? "",
            // The space bar pauses the game: it must not press the last button used.
            FocusMode = Control.FocusModeEnum.None,
        };
        if (icon is not null)
        {
            button.Icon = Icon(icon);
            button.AddThemeConstantOverride("icon_max_width", 22);
        }
        button.Pressed += pressed;
        return button;
    }

    /// <summary>Minus, value and plus. Returns the label of the value.</summary>
    public static Label Stepper(Container line, float width, Action<int> change)
    {
        Step("−", -1);
        var value = Label().Into(line);
        value.CustomMinimumSize = new Vector2(width, 0);
        value.HorizontalAlignment = HorizontalAlignment.Center;
        Step("+", 1);
        return value;

        void Step(string text, int by)
        {
            var button = Button(text, () => change(by)).Into(line);
            button.CustomMinimumSize = new Vector2(28, 0);
            foreach (var style in new[] { "normal", "hover", "pressed" })
                button.AddThemeStyleboxOverride(style, ThemeFactory.Box(ThemeFactory.Raised, 6, style == "normal" ? ThemeFactory.Line : ThemeFactory.Accent, 1, 6, 1));
        }
    }

    public static T Into<T>(this T node, Node parent) where T : Node
    {
        parent.AddChild(node);
        return node;
    }

    public static PanelContainer Panel(float width = 0) => new() { CustomMinimumSize = new Vector2(width, 0) };

    /// <summary>Changes the colour only when needed: overriding it on every refresh would redo the layout.</summary>
    public static void Tint(this Label label, Color color)
    {
        if (label.GetThemeColor("font_color") != color) label.AddThemeColorOverride("font_color", color);
    }
}

/// <summary>Name on the left, value on the right and, optionally, a bar underneath.</summary>
public readonly record struct Row(string Name, string Value = "", Color? Color = null, double? Fraction = null, bool Heading = false);

/// <summary>List of rows that reuses its nodes between refreshes.</summary>
public sealed partial class RowList : VBoxContainer
{
    private sealed record Line(VBoxContainer Box, Label Name, Label Value, ProgressBar Bar);

    private readonly List<Line> _lines = [];

    public int FontSize { get; init; } = 14;

    public RowList() => AddThemeConstantOverride("separation", 3);

    public void Show(IReadOnlyList<Row> rows)
    {
        while (_lines.Count < rows.Count) _lines.Add(Create());
        for (var i = 0; i < _lines.Count; i++)
        {
            var line = _lines[i];
            line.Box.Visible = i < rows.Count;
            if (i >= rows.Count) continue;
            var row = rows[i];
            line.Name.Text = row.Name;
            line.Name.Tint(row.Heading ? ThemeFactory.Accent : row.Value == "" ? row.Color ?? ThemeFactory.Ink : ThemeFactory.Muted);
            line.Value.Text = row.Value;
            line.Value.Visible = row.Value != "";
            line.Value.Tint(row.Color ?? ThemeFactory.Ink);
            line.Bar.Visible = row.Fraction is not null;
            if (row.Fraction is not { } fraction) continue;
            line.Bar.Value = fraction;
            line.Bar.SelfModulate = row.Color ?? Colors.White;
        }
    }

    private Line Create()
    {
        var box = new VBoxContainer().Into(this);
        box.AddThemeConstantOverride("separation", 1);
        var texts = new HBoxContainer().Into(box);
        var name = Make.Label(size: FontSize, wrap: true).Into(texts);
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var value = Make.Label(size: FontSize).Into(texts);
        value.HorizontalAlignment = HorizontalAlignment.Right;
        var bar = new ProgressBar
        {
            MaxValue = 1, Step = 0, ShowPercentage = false, CustomMinimumSize = new Vector2(0, 6), MouseFilter = MouseFilterEnum.Ignore,
        }.Into(box);
        return new Line(box, name, value, bar);
    }
}
