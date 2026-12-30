using System;
using Godot;
using InfiniteCity.Core;

namespace InfiniteCity.UI;

/// <summary>
/// Settings panel (usable from main menu and pause menu). Every control applies
/// its setting immediately through the provided callback and can be overridden
/// after picking a preset (which switches the preset to "Custom").
/// </summary>
public sealed partial class SettingsPanel : Control
{
    private readonly AppSettings _s;
    private readonly Action _onChanged;
    private bool _suppressEvents;

    private OptionButton _preset;
    private HSlider _viewDist, _fpsCap, _renderScale, _sens, _fov, _flySpeed, _timeOfDay, _rain;
    private CheckButton _vsync, _fullscreen, _taa, _fxaa, _ssao, _glow, _invertY;
    private OptionButton _msaa, _shadows, _weather;
    private HSlider _traffic;
    private Label _viewDistVal, _fpsCapVal, _renderScaleVal, _sensVal, _fovVal, _flyVal, _timeVal, _trafficVal, _rainVal;
    private Label _seedLabel;

    public event Action Closed;

    public SettingsPanel(AppSettings settings, Action onChanged)
    {
        _s = settings;
        _onChanged = onChanged;
        Visible = false;
        AnchorsPreset = (int)LayoutPreset.FullRect;

        var dim = new ColorRect
        {
            AnchorsPreset = (int)LayoutPreset.FullRect,
            Color = new Color(0.01f, 0.015f, 0.025f, 0.6f)
        };
        AddChild(dim);

        var panel = new PanelContainer();
        panel.SetAnchorsPreset(LayoutPreset.Center);
        panel.CustomMinimumSize = new Vector2(620, 640);
        AddChild(panel);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 6);
        panel.AddChild(root);

        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(600, 520) };
        var box = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        box.AddThemeConstantOverride("separation", 10);
        scroll.AddChild(box);
        root.AddChild(scroll);

        var title = UiTheme.MakeLabel("SETTINGS", 22);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        root.AddChild(title);

        // ---------------- World ----------------
        box.AddChild(Section("WORLD"));
        _seedLabel = RowLabel(box, "Current seed");
        _viewDist = RowSlider(box, "View distance (chunks)", 2, 8, 1, out _viewDistVal, "chunks");
        _viewDist.ValueChanged += v => { if (!_suppressEvents) { _s.ViewDistance = (int)v; MarkCustom(); Changed(); } };
        _timeOfDay = RowSlider(box, "Time of day (hours)", 0, 24, 0.25, out _timeVal, "h");
        _timeOfDay.ValueChanged += v => { if (!_suppressEvents) { _s.TimeOfDay = (float)v; Changed(); } };
        _traffic = RowSlider(box, "Traffic density (vehicles)", 0, 120, 5, out _trafficVal, "");
        _traffic.ValueChanged += v => { if (!_suppressEvents) { _s.TrafficDensity = (int)v; MarkCustom(); Changed(); } };
        _weather = RowOption(box, "Weather", "Clear", "Rain", "Auto");
        _weather.ItemSelected += i => { if (!_suppressEvents) { _s.Weather = (WeatherMode)i; Changed(); } };
        _rain = RowSlider(box, "Rain intensity", 0, 1, 0.05, out _rainVal, "");
        _rain.ValueChanged += v => { if (!_suppressEvents) { _s.RainIntensity = (float)v; Changed(); } };

        // ---------------- Graphics ----------------
        box.AddChild(Section("GRAPHICS"));
        _preset = RowOption(box, "Graphics preset", "Low", "Medium", "High", "Ultra", "Custom");
        _preset.ItemSelected += i =>
        {
            if (_suppressEvents) return;
            var p = (GraphicsPreset)(int)i;
            if (p == GraphicsPreset.Custom) return;
            _s.ApplyPreset(p);
            RefreshControls();
            Changed();
        };
        _vsync = RowCheck(box, "VSync");
        _vsync.Toggled += v => { if (!_suppressEvents) { _s.VSync = v; Changed(); } };
        _fpsCap = RowSlider(box, "FPS cap (0 = unlimited)", 0, 240, 10, out _fpsCapVal, "");
        _fpsCap.ValueChanged += v => { if (!_suppressEvents) { _s.FpsCap = (int)v; Changed(); } };
        _fullscreen = RowCheck(box, "Borderless fullscreen");
        _fullscreen.Toggled += v => { if (!_suppressEvents) { _s.Fullscreen = v; Changed(); } };
        _renderScale = RowSlider(box, "Render scale", 0.5, 1.0, 0.05, out _renderScaleVal, "");
        _renderScale.ValueChanged += v => { if (!_suppressEvents) { _s.RenderScale = (float)v; MarkCustom(); Changed(); } };
        _msaa = RowOption(box, "MSAA", "Off", "2x", "4x", "8x");
        _msaa.ItemSelected += i => { if (!_suppressEvents) { _s.AntiAliasing = (AntiAlias)(int)i; MarkCustom(); Changed(); } };
        _taa = RowCheck(box, "Temporal anti-aliasing (TAA)");
        _taa.Toggled += v => { if (!_suppressEvents) { _s.UseTaa = v; MarkCustom(); Changed(); } };
        _fxaa = RowCheck(box, "FXAA (screen space)");
        _fxaa.Toggled += v => { if (!_suppressEvents) { _s.UseFxaa = v; MarkCustom(); Changed(); } };
        _shadows = RowOption(box, "Shadow quality", "Off", "Low", "Medium", "High");
        _shadows.ItemSelected += i => { if (!_suppressEvents) { _s.Shadows = (ShadowQuality)(int)i; MarkCustom(); Changed(); } };
        _ssao = RowCheck(box, "Ambient occlusion (SSAO)");
        _ssao.Toggled += v => { if (!_suppressEvents) { _s.SsaoEnabled = v; MarkCustom(); Changed(); } };
        _glow = RowCheck(box, "Glow / bloom");
        _glow.Toggled += v => { if (!_suppressEvents) { _s.GlowEnabled = v; MarkCustom(); Changed(); } };

        // ---------------- Controls ----------------
        box.AddChild(Section("CONTROLS"));
        _sens = RowSlider(box, "Mouse sensitivity", 0.5, 8, 0.1, out _sensVal, "");
        _sens.ValueChanged += v => { if (!_suppressEvents) { _s.MouseSensitivity = (float)v; Changed(); } };
        _invertY = RowCheck(box, "Invert mouse Y");
        _invertY.Toggled += v => { if (!_suppressEvents) { _s.InvertY = v; Changed(); } };
        _fov = RowSlider(box, "Field of view", 50, 110, 1, out _fovVal, "°");
        _fov.ValueChanged += v => { if (!_suppressEvents) { _s.Fov = (float)v; Changed(); } };
        _flySpeed = RowSlider(box, "Base flight speed", 4, 300, 2, out _flyVal, " m/s");
        _flySpeed.ValueChanged += v => { if (!_suppressEvents) { _s.FlySpeed = (float)v; Changed(); } };

        // ---------------- Footer ----------------
        var footer = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        var saveClose = UiTheme.MakeButton("Save and Close", 15);
        saveClose.Pressed += () =>
        {
            _s.Save();
            Close();
        };
        footer.AddChild(saveClose);
        var defaults = UiTheme.MakeButton("Reset defaults", 14);
        defaults.CustomMinimumSize = new Vector2(160, 40);
        defaults.Pressed += () =>
        {
            var fresh = new AppSettings();
            fresh.ApplyPreset(GraphicsPreset.High);
            fresh.WorldSeed = _s.WorldSeed;
            Copy(fresh);
            RefreshControls();
            Changed();
        };
        footer.AddChild(defaults);
        root.AddChild(footer);
    }

    private void MarkCustom()
    {
        if (_s.Preset != GraphicsPreset.Custom)
        {
            _s.Preset = GraphicsPreset.Custom;
            _preset.Selected = (int)GraphicsPreset.Custom;
        }
    }

    private void Copy(AppSettings from)
    {
        _s.ViewDistance = from.ViewDistance;
        _s.Weather = from.Weather;
        _s.RainIntensity = from.RainIntensity;
        _s.TrafficDensity = from.TrafficDensity;
        _s.VSync = from.VSync;
        _s.FpsCap = from.FpsCap;
        _s.Fullscreen = from.Fullscreen;
        _s.AntiAliasing = from.AntiAliasing;
        _s.UseTaa = from.UseTaa;
        _s.UseFxaa = from.UseFxaa;
        _s.Shadows = from.Shadows;
        _s.SsaoEnabled = from.SsaoEnabled;
        _s.GlowEnabled = from.GlowEnabled;
        _s.RenderScale = from.RenderScale;
        _s.TimeOfDay = from.TimeOfDay;
        _s.MouseSensitivity = from.MouseSensitivity;
        _s.InvertY = from.InvertY;
        _s.Fov = from.Fov;
        _s.FlySpeed = from.FlySpeed;
        _s.Preset = from.Preset;
    }

    private void Changed()
    {
        _onChanged?.Invoke();
    }

    public void Open()
    {
        RefreshControls();
        Visible = true;
    }

    public void Close()
    {
        Visible = false;
        Closed?.Invoke();
    }

    public override void _Input(InputEvent e)
    {
        if (!Visible) return;
        if (e is InputEventKey { Pressed: true } k && k.PhysicalKeycode == Key.Escape)
        {
            AcceptEvent();
            _s.Save();
            Close();
        }
    }

    /// <summary>Push all current settings values into the controls.</summary>
    public void RefreshControls()
    {
        _suppressEvents = true;
        _seedLabel.Text = $"World seed: {(string.IsNullOrEmpty(_s.WorldSeed) ? "(random)" : _s.WorldSeed)}";
        _preset.Selected = (int)_s.Preset;
        _viewDist.Value = _s.ViewDistance;
        _viewDistVal.Text = $"{_s.ViewDistance} chunks";
        _timeOfDay.Value = _s.TimeOfDay;
        _timeVal.Text = $"{_s.TimeOfDay:0.#} h";
        _traffic.Value = _s.TrafficDensity;
        _trafficVal.Text = $"{_s.TrafficDensity}";
        _weather.Selected = (int)_s.Weather;
        _rain.Value = _s.RainIntensity;
        _rainVal.Text = $"{_s.RainIntensity:0.00}";
        _vsync.ButtonPressed = _s.VSync;
        _fpsCap.Value = _s.FpsCap;
        _fpsCapVal.Text = _s.FpsCap == 0 ? "unlimited" : $"{_s.FpsCap}";
        _fullscreen.ButtonPressed = _s.Fullscreen;
        _renderScale.Value = _s.RenderScale;
        _renderScaleVal.Text = $"{_s.RenderScale * 100:0}%";
        _msaa.Selected = (int)_s.AntiAliasing;
        _taa.ButtonPressed = _s.UseTaa;
        _fxaa.ButtonPressed = _s.UseFxaa;
        _shadows.Selected = (int)_s.Shadows;
        _ssao.ButtonPressed = _s.SsaoEnabled;
        _glow.ButtonPressed = _s.GlowEnabled;
        _sens.Value = _s.MouseSensitivity;
        _sensVal.Text = $"{_s.MouseSensitivity:0.0}";
        _invertY.ButtonPressed = _s.InvertY;
        _fov.Value = _s.Fov;
        _fovVal.Text = $"{_s.Fov:0}°";
        _flySpeed.Value = _s.FlySpeed;
        _flyVal.Text = $"{_s.FlySpeed:0} m/s";
        _suppressEvents = false;
    }

    // ------------------------------------------------------------------
    // Row builders
    // ------------------------------------------------------------------

    private static Label Section(string title)
    {
        var l = UiTheme.MakeLabel(title, 17);
        l.AddThemeColorOverride("font_color", UiTheme.Accent);
        return l;
    }

    private Label RowLabel(Control parent, string text)
    {
        var l = UiTheme.MakeLabel(text, 14);
        parent.AddChild(l);
        return l;
    }

    private HSlider RowSlider(Control parent, string label, double min, double max, double step, out Label valueLabel, string unit)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        var name = UiTheme.MakeLabel(label, 14);
        name.CustomMinimumSize = new Vector2(250, 0);
        row.AddChild(name);
        var slider = new HSlider
        {
            MinValue = min, MaxValue = max, Step = step,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(180, 24)
        };
        row.AddChild(slider);
        valueLabel = UiTheme.MakeLabel("", 13, true);
        valueLabel.CustomMinimumSize = new Vector2(90, 0);
        row.AddChild(valueLabel);
        parent.AddChild(row);
        return slider;
    }

    private CheckButton RowCheck(Control parent, string label)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        var name = UiTheme.MakeLabel(label, 14);
        name.CustomMinimumSize = new Vector2(250, 0);
        row.AddChild(name);
        var cb = new CheckButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddChild(cb);
        parent.AddChild(row);
        return cb;
    }

    private OptionButton RowOption(Control parent, string label, params string[] options)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        var name = UiTheme.MakeLabel(label, 14);
        name.CustomMinimumSize = new Vector2(250, 0);
        row.AddChild(name);
        var ob = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (string o in options) ob.AddItem(o);
        row.AddChild(ob);
        parent.AddChild(row);
        return ob;
    }
}
