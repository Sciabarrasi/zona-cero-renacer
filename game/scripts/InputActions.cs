using Godot;

namespace ZonaCero.Game;

/// <summary>Keys of the game. They are registered as Godot actions so that a later options menu can change them.</summary>
public static class InputActions
{
    public const string CameraForward = "camera_forward", CameraBack = "camera_back", CameraLeft = "camera_left",
        CameraRight = "camera_right", RotateLeft = "camera_rotate_left", RotateRight = "camera_rotate_right",
        ToolMeasure = "tool_measure", ToolClean = "tool_clean", ToolBuild = "tool_build",
        ToolDemolish = "tool_demolish", ToolCable = "tool_cable", Furnish = "furnish", Turn = "turn_piece", Rotate = "rotate", Objectives = "objectives", State = "state", HeatMap = "heat_map", Roofs = "toggle_roofs", Colony = "colony", Pause = "pause_simulation",
        Slower = "speed_slower", Faster = "speed_faster",
        AlarmNone = "alarm_none", AlarmYellow = "alarm_yellow", AlarmOrange = "alarm_orange", AlarmRed = "alarm_red", Save = "save_game", Fullscreen = "fullscreen",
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
        [ToolBuild] = [Key.B],
        [ToolDemolish] = [Key.X],
        [ToolCable] = [Key.K],
        [Furnish] = [Key.F],
        [Turn] = [Key.R],
        [Rotate] = [Key.T],
        [Objectives] = [Key.O],
        [State] = [Key.P],
        [HeatMap] = [Key.H],
        [Roofs] = [Key.Tab],
        [Colony] = [Key.C],
        [Pause] = [Key.Space],
        [Slower] = [Key.Comma, Key.KpSubtract],
        [Faster] = [Key.Period, Key.KpAdd],
        // The four together, for a hurry.
        [AlarmNone] = [Key.Key1],
        [AlarmYellow] = [Key.Key2],
        [AlarmOrange] = [Key.Key3],
        [AlarmRed] = [Key.Key4],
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
