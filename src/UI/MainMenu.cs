using System;
using System.Collections.Generic;
using Godot;
using InfiniteCity.Core;
using InfiniteCity.MathX;

namespace InfiniteCity.UI;

/// <summary>
/// Main menu with animated procedural background, seed entry, recent worlds,
/// settings and quit. Fully code-built.
/// </summary>
public sealed partial class MainMenu : Control
{
    private LineEdit _seedEdit;
    private OptionButton _recent;
    public event Action<string> ExploreRequested;
    public event Action SettingsRequested;

    private ShaderMaterial _bgMaterial;

    public MainMenu()
    {
        AnchorsPreset = (int)LayoutPreset.FullRect;

        // Animated background
        var bg = new ColorRect { AnchorsPreset = (int)LayoutPreset.FullRect };
        var shader = GD.Load<Shader>("res://shaders/menu_bg.gdshader");
        _bgMaterial = new ShaderMaterial { Shader = shader };
        bg.Material = _bgMaterial;
        AddChild(bg);

        var layout = new VBoxContainer
        {
            AnchorsPreset = (int)LayoutPreset.Center,
            Alignment = BoxContainer.AlignmentMode.Center
        };
        layout.AddThemeConstantOverride("separation", 10);
        AddChild(layout);

        var title = new Label
        {
            Text = "I N F I N I T E   C I T Y",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        title.AddThemeFontSizeOverride("font_size", 54);
        title.AddThemeColorOverride("font_color", new Color(0.85f, 0.95f, 1.0f));
        layout.AddChild(title);

        var subtitle = UiTheme.MakeLabel("procedural worlds  ·  infinitely explorable", 17, true);
        subtitle.HorizontalAlignment = HorizontalAlignment.Center;
        layout.AddChild(subtitle);

        layout.AddChild(new Control { CustomMinimumSize = new Vector2(0, 26) });

        var seedRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        seedRow.AddThemeConstantOverride("separation", 8);
        seedRow.AddChild(UiTheme.MakeLabel("World seed:", 16));
        _seedEdit = new LineEdit
        {
            CustomMinimumSize = new Vector2(300, 42),
            PlaceholderText = "leave empty for random",
            Alignment = HorizontalAlignment.Center
        };
        _seedEdit.TextSubmitted += _ => TryExplore();
        seedRow.AddChild(_seedEdit);

        var dice = new Button { Text = "Random", CustomMinimumSize = new Vector2(96, 42) };
        dice.Pressed += () => _seedEdit.Text = RngSeedText();
        seedRow.AddChild(dice);
        layout.AddChild(seedRow);

        _recent = new OptionButton { CustomMinimumSize = new Vector2(420, 38), Alignment = HorizontalAlignment.Center };
        _recent.ItemSelected += idx =>
        {
            if (idx > 0) _seedEdit.Text = _recent.GetItemText((int)idx);
        };
        _recent.AddItem("Recent worlds", 0);
        _recent.SetItemDisabled(0, true);
        layout.AddChild(_recent);

        layout.AddChild(new Control { CustomMinimumSize = new Vector2(0, 18) });

        var explore = UiTheme.MakeButton("E X P L O R E", 19);
        explore.Pressed += TryExplore;
        explore.CustomMinimumSize = new Vector2(320, 52);
        layout.AddChild(explore);

        var settings = UiTheme.MakeButton("Settings", 15);
        settings.Pressed += () => SettingsRequested?.Invoke();
        layout.AddChild(settings);

        var quit = UiTheme.MakeButton("Quit", 15);
        quit.Pressed += () => GetTree().Quit();
        layout.AddChild(quit);

        layout.AddChild(new Control { CustomMinimumSize = new Vector2(0, 22) });
        var hint = UiTheme.MakeLabel("F1 controls · F3 performance · F12 screenshot · F switch walk/fly", 13, true);
        hint.HorizontalAlignment = HorizontalAlignment.Center;
        layout.AddChild(hint);
    }

    private static string RngSeedText()
    {
        var r = new Random();
        return r.NextInt64(1_000_000, 999_999_999).ToString();
    }

    private void TryExplore()
    {
        string seed = _seedEdit.Text.Trim();
        ExploreRequested?.Invoke(seed);
    }

    public void SetSeed(string seed) => _seedEdit.Text = seed;

    /// <summary>Refresh the recent-worlds dropdown from settings.</summary>
    public void RefreshRecent(List<string> recent)
    {
        while (_recent.ItemCount > 1) _recent.RemoveItem(1);
        foreach (string s in recent) _recent.AddItem(s);
    }

    public override void _Process(double delta)
    {
        _bgMaterial?.SetShaderParameter("u_time", (float)Time.GetTicksMsec() / 1000f);
    }
}
