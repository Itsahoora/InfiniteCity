using Godot;

namespace InfiniteCity.Core;

/// <summary>
/// Registers every input action programmatically at startup so the action set
/// always matches what the code consumes (no hand-edited project.godot input map to drift).
/// </summary>
public static class InputActions
{
    // Movement
    public const string MoveForward = "move_forward";
    public const string MoveBack = "move_back";
    public const string MoveLeft = "move_left";
    public const string MoveRight = "move_right";
    public const string Jump = "jump";
    public const string Sprint = "sprint";
    public const string Descend = "descend";
    public const string ToggleMode = "toggle_mode";

    // System / UI
    public const string Pause = "pause";
    public const string PerfOverlay = "perf_overlay";
    public const string Screenshot = "screenshot";
    public const string ToggleUi = "toggle_ui";
    public const string Help = "help";

    public static void RegisterAll()
    {
        Action("move_forward", Key.W);
        Action("move_back", Key.S);
        Action("move_left", Key.A);
        Action("move_right", Key.D);
        Action("jump", Key.Space);
        Action("sprint", Key.Shift);
        Action("descend", Key.Ctrl);
        Action("toggle_mode", Key.F);
        Action("pause", Key.Escape);
        Action("perf_overlay", Key.F3);
        Action("screenshot", Key.F12);
        Action("toggle_ui", Key.F11);
        Action("help", Key.F1);
    }

    private static void Action(string name, params Key[] keys)
    {
        if (!InputMap.HasAction(name))
            InputMap.AddAction(name, 0.4f);
        foreach (Key key in keys)
        {
            var ev = new InputEventKey { PhysicalKeycode = key };
            if (!InputMap.ActionHasEvent(name, ev))
                InputMap.ActionAddEvent(name, ev);
        }
    }
}
