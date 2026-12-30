using Godot;
using InfiniteCity.Core;

namespace InfiniteCity.UI;

/// <summary>
/// Non-blocking world loading screen. The scheduler keeps integrating chunks with a
/// large frame budget while this is visible, so the UI never freezes.
/// </summary>
public sealed partial class LoadingScreen : Control
{
    private ProgressBar _bar;
    private Label _status;
    private Label _tip;
    private Label _seedLabel;
    private double _shownProgress;

    private static readonly string[] Tips =
    {
        "Avenues form the traffic backbone - follow them to reach downtown cores.",
        "Press F to switch between walking and free flight at any time.",
        "Downtown cores repeat roughly every 1.6 km - each is unique.",
        "Rivers carve bridges into the road grid - look for the railings.",
        "F3 opens a complete performance and world-information overlay.",
        "Mouse wheel adjusts flight speed while flying.",
        "Districts blend gradually - parks and industrial zones hide between.",
        "Rain wets the asphalt: roads turn dark and mirror-like."
    };

    private int _tipIndex;

    public LoadingScreen()
    {
        Visible = false;
        AnchorsPreset = (int)LayoutPreset.FullRect;

        var dim = new ColorRect
        {
            AnchorsPreset = (int)LayoutPreset.FullRect,
            Color = new Color(0.015f, 0.02f, 0.03f, 0.96f)
        };
        AddChild(dim);

        var box = new VBoxContainer
        {
            AnchorsPreset = (int)LayoutPreset.Center,
            Alignment = BoxContainer.AlignmentMode.Center
        };
        box.AddThemeConstantOverride("separation", 14);
        AddChild(box);

        var title = new Label
        {
            Text = "I N F I N I T E   C I T Y",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        title.AddThemeFontSizeOverride("font_size", 38);
        title.AddThemeColorOverride("font_color", new Color(0.8f, 0.92f, 1f));
        box.AddChild(title);

        _bar = new ProgressBar
        {
            CustomMinimumSize = new Vector2(460, 14),
            ShowPercentage = false,
            MinValue = 0, MaxValue = 1
        };
        _bar.AddThemeStyleboxOverride("background", new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.09f, 0.12f),
            CornerRadiusTopLeft = 7, CornerRadiusTopRight = 7,
            CornerRadiusBottomLeft = 7, CornerRadiusBottomRight = 7
        });
        _bar.AddThemeStyleboxOverride("fill", new StyleBoxFlat
        {
            BgColor = UiTheme.Accent,
            CornerRadiusTopLeft = 7, CornerRadiusTopRight = 7,
            CornerRadiusBottomLeft = 7, CornerRadiusBottomRight = 7
        });
        box.AddChild(_bar);

        _status = UiTheme.MakeLabel("Preparing generation pipeline...", 15);
        _status.HorizontalAlignment = HorizontalAlignment.Center;
        box.AddChild(_status);

        _seedLabel = UiTheme.MakeLabel("seed: -", 14, true);
        _seedLabel.HorizontalAlignment = HorizontalAlignment.Center;
        box.AddChild(_seedLabel);

        box.AddChild(new Control { CustomMinimumSize = new Vector2(0, 10) });
        _tip = UiTheme.MakeLabel("", 14, true);
        _tip.HorizontalAlignment = HorizontalAlignment.Center;
        box.AddChild(_tip);
    }

    public void Begin(string seedText)
    {
        Visible = true;
        _seedLabel.Text = $"world seed: {(string.IsNullOrEmpty(seedText) ? "(random)" : seedText)}";
        _tipIndex = (int)(GD.Randi() % (ulong)Tips.Length);
        _tip.Text = "Tip: " + Tips[_tipIndex];
        _shownProgress = 0;
    }

    public void End() => Visible = false;

    public void SetProgress(double progress, string stage)
    {
        _shownProgress = progress;
        _status.Text = stage;
        _bar.Value = _shownProgress;
    }

    public override void _Process(double delta)
    {
        // Smooth the bar even when progress jumps.
        _bar.Value = Mathf.MoveToward((float)_bar.Value, (float)_shownProgress, delta * 1.2f);
    }
}
