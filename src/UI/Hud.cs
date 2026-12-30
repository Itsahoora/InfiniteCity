using System.Collections.Generic;
using Godot;

namespace InfiniteCity.UI;

/// <summary>
/// In-game HUD: crosshair, location/status line, fading notification stack,
/// screenshot flash effect and the F1 help card.
/// </summary>
public sealed partial class Hud : Control
{
    private Label _info;
    private Label _mode;
    private readonly List<(Label label, double life)> _notes = new();
    private VBoxContainer _noteBox;
    private ColorRect _flash;
    private PanelContainer _help;
    public bool UiHidden;

    public Hud()
    {
        AnchorsPreset = (int)LayoutPreset.FullRect;
        MouseFilter = MouseFilterEnum.Ignore;

        // Crosshair dot
        var dot = new ColorRect
        {
            Color = new Color(1, 1, 1, 0.75f),
            Size = new Vector2(3, 3)
        };
        dot.SetAnchorsPreset(LayoutPreset.Center);
        dot.Position = new Vector2(-1.5f, -1.5f);
        AddChild(dot);

        // Bottom-left info
        _info = UiTheme.MakeLabel("", 15);
        _info.SetAnchorsPreset(LayoutPreset.BottomLeft);
        _info.Position = new Vector2(18, -52);
        _info.AddThemeConstantOverride("shadow_offset_x", 1);
        _info.AddThemeConstantOverride("shadow_offset_y", 1);
        _info.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.7f));
        AddChild(_info);

        // Top-left mode indicator
        _mode = UiTheme.MakeLabel("", 13, true);
        _mode.SetAnchorsPreset(LayoutPreset.TopLeft);
        _mode.Position = new Vector2(18, 14);
        AddChild(_mode);

        // Notifications (top center)
        _noteBox = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        _noteBox.AddThemeConstantOverride("separation", 4);
        _noteBox.SetAnchorsPreset(LayoutPreset.CenterTop);
        _noteBox.Position = new Vector2(0, 46);
        AddChild(_noteBox);

        // Screenshot flash
        _flash = new ColorRect
        {
            Color = new Color(1, 1, 1, 0),
            AnchorsPreset = (int)LayoutPreset.FullRect,
            MouseFilter = MouseFilterEnum.Ignore
        };
        AddChild(_flash);

        // Help card (F1)
        var helpBox = new VBoxContainer();
        helpBox.AddThemeConstantOverride("separation", 6);
        helpBox.AddChild(UiTheme.MakeLabel("CONTROLS", 18));
        helpBox.AddChild(UiTheme.MakeLabel("WASD  move     Space  jump / ascend     Ctrl  crouch / descend", 14));
        helpBox.AddChild(UiTheme.MakeLabel("Shift  sprint / fly boost     F  switch walk / fly", 14));
        helpBox.AddChild(UiTheme.MakeLabel("Mouse wheel  flight speed     Esc  pause menu", 14));
        helpBox.AddChild(UiTheme.MakeLabel("F1  help     F3  performance overlay     F11  hide UI", 14));
        helpBox.AddChild(UiTheme.MakeLabel("F12  screenshot (saved to user://screenshots)", 14));
        _help = new PanelContainer();
        _help.AddChild(helpBox);
        _help.CustomMinimumSize = new Vector2(600, 0);
        _help.Visible = false;
        _help.SetAnchorsPreset(LayoutPreset.Center);
        AddChild(_help);
    }

    public void SetHelpVisible(bool visible) => _help.Visible = visible;
    public bool IsHelpVisible => _help.Visible;

    public void Notify(string message, double life = 3.5)
    {
        var l = UiTheme.MakeLabel(message, 15);
        l.HorizontalAlignment = HorizontalAlignment.Center;
        l.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.8f));
        _noteBox.AddChild(l);
        _notes.Add((l, life));
    }

    public void Flash()
    {
        _flash.Color = new Color(1, 1, 1, 0.55f);
    }

    public void SetInfo(string district, string time, string weather, string speed)
    {
        _info.Text = $"{district}    ·    {time}    ·    {weather}    ·    {speed}";
    }

    public void SetMode(string mode) => _mode.Text = mode;

    public override void _Process(double delta)
    {
        for (int i = _notes.Count - 1; i >= 0; i--)
        {
            var n = _notes[i];
            n.life -= delta;
            if (n.label != null)
            {
                float a = (float)Mathf.Clamp(n.life, 0, 1);
                n.label.Modulate = new Color(1, 1, 1, a);
            }
            if (n.life <= 0)
            {
                n.label.QueueFree();
                _notes.RemoveAt(i);
            }
            else
            {
                _notes[i] = n;
            }
        }
        var f = _flash.Color;
        if (f.A > 0.001)
            _flash.Color = new Color(f.R, f.G, f.B, Mathf.MoveToward(f.A, 0, (float)delta * 2.4f));
    }
}
