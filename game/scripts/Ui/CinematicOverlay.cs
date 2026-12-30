using Godot;

namespace ZonaCero.Game.Ui;

/// <summary>Black bars, caption and the way out of a cinematic.</summary>
public sealed partial class CinematicOverlay : CanvasLayer
{
    private Label _caption = null!;
    private Action _skip = null!;
    private string _key = "";

    public void Setup(Action skip)
    {
        _skip = skip;
        Layer = 5;
        var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Theme = GetTree().Root.Theme }.Into(this);
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        foreach (var top in new[] { true, false })
        {
            var bar = new ColorRect { Color = Colors.Black, MouseFilter = Control.MouseFilterEnum.Ignore }.Into(root);
            (bar.AnchorRight, bar.AnchorTop, bar.AnchorBottom) = (1, top ? 0 : 0.88f, top ? 0.1f : 1);
        }
        _caption = Make.Label(size: 19).Into(root);
        (_caption.AnchorRight, _caption.AnchorTop, _caption.AnchorBottom) = (1, 0.88f, 1);
        _caption.HorizontalAlignment = HorizontalAlignment.Center;
        _caption.VerticalAlignment = VerticalAlignment.Center;

        var button = Make.Button(Text.T("INTRO_SKIP"), skip, "fast").Into(root);
        (button.AnchorLeft, button.AnchorRight, button.AnchorTop, button.AnchorBottom) = (1, 1, 0, 0);
        (button.OffsetRight, button.OffsetTop) = (-14, 12);
        button.GrowHorizontal = Control.GrowDirection.Begin;
    }

    public void Show(string key, float opacity, int people)
    {
        if (key != _key) _caption.Text = Text.T(_key = key, people);
        _caption.Modulate = new Color(1, 1, 1, Mathf.Clamp(opacity, 0, 1));
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!@event.IsActionPressed(InputActions.Pause) && !@event.IsActionPressed(InputActions.Cancel)) return;
        GetViewport().SetInputAsHandled();
        _skip();
    }
}
