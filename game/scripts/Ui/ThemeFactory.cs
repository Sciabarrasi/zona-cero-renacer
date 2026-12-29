using Godot;

namespace ZonaCero.Game.Ui;

/// <summary>Colours and styles shared by the whole interface.</summary>
public static class ThemeFactory
{
    public static readonly Color Ink = new("eef0e6"), Muted = new("aab3a6"), Accent = new("b6dd7c"), Warm = new("ffc766"),
        Danger = new("ff8370"), Panel = new(0.085f, 0.105f, 0.1f, 0.97f), Raised = new("2c3734"), Line = new("46544f");

    public static Theme Create()
    {
        var theme = new Theme { DefaultFontSize = 15 };
        theme.SetColor("font_color", "Label", Ink);
        theme.SetColor("default_color", "RichTextLabel", Ink);

        theme.SetStylebox("panel", "PanelContainer", Box(Panel, 10, Line, 1, 12));
        theme.SetStylebox("panel", "TooltipPanel", Box(new Color(0.06f, 0.075f, 0.07f, 0.97f), 6, Line, 1, 9));
        theme.SetColor("font_color", "TooltipLabel", Ink);
        theme.SetFontSize("font_size", "TooltipLabel", 14);

        theme.SetStylebox("normal", "Button", Box(Raised, 7, Line, 1, 9, 6));
        theme.SetStylebox("hover", "Button", Box(new Color("3b4a45"), 7, Accent, 1, 9, 6));
        theme.SetStylebox("pressed", "Button", Box(new Color("56743a"), 7, Accent, 2, 9, 6));
        theme.SetStylebox("hover_pressed", "Button", Box(new Color("628444"), 7, Accent, 2, 9, 6));
        theme.SetStylebox("disabled", "Button", Box(new Color("1f2624"), 7, new Color("323b38"), 1, 9, 6));
        theme.SetStylebox("focus", "Button", Box(Colors.Transparent, 7, Warm, 2, 9, 6));
        theme.SetColor("font_color", "Button", Ink);
        theme.SetColor("font_hover_color", "Button", Colors.White);
        theme.SetColor("font_pressed_color", "Button", Colors.White);
        theme.SetColor("font_disabled_color", "Button", new Color("77807a"));

        theme.SetStylebox("background", "ProgressBar", Box(new Color("1a211f"), 3, Line, 0, 0));
        theme.SetStylebox("fill", "ProgressBar", Box(Accent, 3, Line, 0, 0));
        theme.SetConstant("separation", "VBoxContainer", 6);
        theme.SetConstant("separation", "HBoxContainer", 6);
        return theme;
    }

    public static StyleBoxFlat Box(Color color, int radius, Color border, int borderWidth, int marginX, int? marginY = null)
    {
        var box = new StyleBoxFlat { BgColor = color, BorderColor = border };
        box.SetCornerRadiusAll(radius);
        box.SetBorderWidthAll(borderWidth);
        box.ContentMarginLeft = box.ContentMarginRight = marginX;
        box.ContentMarginTop = box.ContentMarginBottom = marginY ?? marginX;
        return box;
    }
}
