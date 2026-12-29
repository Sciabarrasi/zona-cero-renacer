using Godot;

namespace ZonaCero.Game;

/// <summary>Keys of the game. They are registered as Godot actions so that a later options menu can change them.</summary>
public static class InputActions
{
    public const string CameraForward = "camera_forward", CameraBack = "camera_back", CameraLeft = "camera_left",
        CameraRight = "camera_right", RotateLeft = "camera_rotate_left", RotateRight = "camera_rotate_right",
        ToolMeasure = "tool_measure", ToolClean = "tool_clean", ToolMark = "tool_mark", ToolBuild = "tool_build",
        ToolDemolish = "tool_demolish", HeatMap = "heat_map", Colony = "colony", Pause = "pause_simulation",
        Speed1 = "speed_1", Speed2 = "speed_2", Speed4 = "speed_4", Save = "save_game", Fullscreen = "fullscreen",
        Cancel = "cancel";

    private static readonly Dictionary<string, Key[]> Defaults = new()
    {
        [CameraForward] = [Key.W, Key.Up],
        [CameraBack] = [Key.S, Key.Down],
        [CameraLeft] = [Key.A, Key.Left],
        [CameraRight] = [Key.D, Key.Right],
        [RotateLeft] = [Key.Q],
        [RotateRight] = [Key.E],
        [ToolMeasure] = [Key.G],
        [ToolClean] = [Key.L],
        [ToolMark] = [Key.M],
        [ToolBuild] = [Key.B],
        [ToolDemolish] = [Key.X],
        [HeatMap] = [Key.H],
        [Colony] = [Key.C],
        [Pause] = [Key.Space],
        [Speed1] = [Key.Key1],
        [Speed2] = [Key.Key2],
        [Speed4] = [Key.Key3],
        [Save] = [Key.F5],
        [Fullscreen] = [Key.F11],
        [Cancel] = [Key.Escape],
    };

    public static void Register()
    {
        foreach (var (action, keys) in Defaults)
        {
            if (InputMap.HasAction(action)) continue;
            InputMap.AddAction(action);
            foreach (var key in keys)
                // Physical position, so that WASD also works on other keyboard layouts.
                InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
        }
    }
}
