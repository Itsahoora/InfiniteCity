using System;
using Godot;

namespace InfiniteCity.UI;

/// <summary>
/// Pause menu (Esc): resume, settings, world information, teleport,
/// regenerate world, main menu, quit. Inline expanding dialogs.
/// </summary>
public sealed partial class PauseMenu : Control
{
    public event Action ResumeRequested;
    public event Action SettingsRequested;
    public event Action<string> RegenerateRequested;   // new seed
    public event Action<long, long> TeleportRequested; // global coordinates
    public event Action MainMenuRequested;

    private PanelContainer _panel;
    private VBoxContainer _rows;
    private Label _worldInfo;
    private VBoxContainer _teleportBox;
    private LineEdit _tpX, _tpZ;
    private VBoxContainer _regenBox;
    private LineEdit _regenSeed;

    public bool IsOpen { get; private set; }

    public PauseMenu()
    {
        Visible = false;
        AnchorsPreset = (int)LayoutPreset.FullRect;

        var dim = new ColorRect
        {
            AnchorsPreset = (int)LayoutPreset.FullRect,
            Color = new Color(0.01f, 0.015f, 0.025f, 0.55f)
        };
        AddChild(dim);

        _panel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(430, 0)
        };
        _panel.SetAnchorsPreset(LayoutPreset.Center);
        AddChild(_panel);

        _rows = new VBoxContainer();
        _rows.AddThemeConstantOverride("separation", 8);
        _panel.AddChild(_rows);

        var title = UiTheme.MakeLabel("PAUSED", 24);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        _rows.AddChild(title);

        _worldInfo = UiTheme.MakeLabel("", 13, true);
        _worldInfo.HorizontalAlignment = HorizontalAlignment.Center;
        _rows.AddChild(_worldInfo);
        _rows.AddChild(new HSeparator());

        AddBtn("Resume", () => ResumeRequested?.Invoke());
        AddBtn("Settings", () => SettingsRequested?.Invoke());

        // Teleport dialog
        AddBtn("Teleport to coordinates...", () =>
        {
            _teleportBox.Visible = !_teleportBox.Visible;
            _regenBox.Visible = false;
        });
        _teleportBox = new VBoxContainer { Visible = false };
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddChild(UiTheme.MakeLabel("X:", 14));
        _tpX = new LineEdit { CustomMinimumSize = new Vector2(140, 36), PlaceholderText = "0" };
        row.AddChild(_tpX);
        row.AddChild(UiTheme.MakeLabel("Z:", 14));
        _tpZ = new LineEdit { CustomMinimumSize = new Vector2(140, 36), PlaceholderText = "0" };
        row.AddChild(_tpZ);
        _teleportBox.AddChild(row);
        var go = UiTheme.MakeButton("Go", 14);
        go.CustomMinimumSize = new Vector2(90, 34);
        go.Pressed += () =>
        {
            if (long.TryParse(_tpX.Text.Trim(), out long x) && long.TryParse(_tpZ.Text.Trim(), out long z))
                TeleportRequested?.Invoke(x, z);
        };
        _teleportBox.AddChild(go);
        _rows.AddChild(_teleportBox);

        // Regenerate dialog
        AddBtn("Regenerate world...", () =>
        {
            _regenBox.Visible = !_regenBox.Visible;
            _teleportBox.Visible = false;
        });
        _regenBox = new VBoxContainer { Visible = false };
        _regenSeed = new LineEdit { CustomMinimumSize = new Vector2(320, 36), PlaceholderText = "leave empty for random seed" };
        _regenSeed.TextSubmitted += _ => SubmitRegen();
        _regenBox.AddChild(_regenSeed);
        var regenGo = UiTheme.MakeButton("Generate", 14);
        regenGo.Pressed += SubmitRegen;
        _regenBox.AddChild(regenGo);
        _rows.AddChild(_regenBox);

        AddBtn("Return to main menu", () => MainMenuRequested?.Invoke());
        AddBtn("Quit application", () => GetTree().Quit());
    }

    private void SubmitRegen()
    {
        RegenerateRequested?.Invoke(_regenSeed.Text.Trim());
    }

    private void AddBtn(string text, Action onPressed)
    {
        var b = UiTheme.MakeButton(text, 15);
        b.Pressed += onPressed;
        _rows.AddChild(b);
    }

    public void Open(string worldInfoText)
    {
        IsOpen = true;
        Visible = true;
        _worldInfo.Text = worldInfoText;
        _teleportBox.Visible = false;
        _regenBox.Visible = false;
    }

    public void Close()
    {
        IsOpen = false;
        Visible = false;
    }
}
