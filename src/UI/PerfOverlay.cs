using System;
using System.Collections.Generic;
using Godot;
using InfiniteCity.Gen;
using InfiniteCity.Sim;

namespace InfiniteCity.UI;

/// <summary>
/// F3 performance overlay. All values are real measurements taken from engine
/// APIs; metrics that cannot be reliably queried are explicitly shown as "n/a"
/// rather than zero. Includes a scrolling frame-time graph.
/// </summary>
public sealed partial class PerfOverlay : Control
{
    private readonly Label _text = new();
    private readonly float[] _frameTimes = new float[180];
    private int _frameIndex;
    private double _avgFps, _low1;
    private readonly List<double> _fpsSamples = new(240);
    private double _sampleTimer;
    private double _refresh;

    private readonly PerfFrameTimeGraph _graph = new();
    private Panel _panel;

    public bool Shown { get; private set; }

    // filled by GameApp each refresh
    public Func<string> InfoProvider;

    public PerfOverlay()
    {
        AnchorsPreset = (int)LayoutPreset.FullRect;
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;

        _panel = new Panel();
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.02f, 0.03f, 0.045f, 0.82f),
            CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8,
            ContentMarginLeft = 12, ContentMarginRight = 12,
            ContentMarginTop = 10, ContentMarginBottom = 10
        };
        _panel.AddThemeStyleboxOverride("panel", style);
        _panel.Position = new Vector2(14, 52);
        _panel.Size = new Vector2(430, 620);
        AddChild(_panel);

        _text.AddThemeFontSizeOverride("font_size", 13);
        _text.AddThemeColorOverride("font_color", UiTheme.TextMain);
        _text.Position = new Vector2(10, 8);
        _text.Size = new Vector2(410, 420);
        _panel.AddChild(_text);

        _graph.Position = new Vector2(10, 455);
        _graph.Size = new Vector2(410, 150);
        _panel.AddChild(_graph);
    }

    public double AvgFps => _avgFps;
    public double Low1 => _low1;
    public double LastFrameMs => _frameTimes[(_frameIndex + _frameTimes.Length - 1) % _frameTimes.Length];
    public double AvgFrameMs { get; private set; }

    public void Toggle()
    {
        Shown = !Shown;
        Visible = Shown;
    }

    public void SampleFrame(double delta)
    {
        // always sample so the graph has history when opened
        _frameTimes[_frameIndex] = (float)(delta * 1000.0);
        _frameIndex = (_frameIndex + 1) % _frameTimes.Length;

        _sampleTimer += delta;
        if (_sampleTimer >= 0.25)
        {
            _sampleTimer = 0;
            double fps = 1.0 / Math.Max(delta, 1e-6);
            _fpsSamples.Add(fps);
            while (_fpsSamples.Count > 240) _fpsSamples.RemoveAt(0);
            double sum = 0;
            foreach (var f in _fpsSamples) sum += f;
            _avgFps = sum / Math.Max(1, _fpsSamples.Count);
            var sorted = new List<double>(_fpsSamples);
            sorted.Sort();
            _low1 = sorted[Math.Max(0, (int)(sorted.Count * 0.01))];
            AvgFrameMs = 1000.0 / Math.Max(1, _avgFps);
        }
    }

    public override void _Process(double delta)
    {
        if (!Shown) return;
        _refresh -= delta;
        if (_refresh > 0) return;
        _refresh = 0.25;
        _text.Text = InfoProvider?.Invoke() ?? "";
        _graph.FrameTimes = _frameTimes;
        _graph.Head = _frameIndex;
        _graph.AvgMs = _frameTimes[(_frameIndex + _frameTimes.Length - 1) % _frameTimes.Length];
        _graph.Low1Fps = _low1;
        _graph.QueueRedraw();
    }
}

/// <summary>Scrolling frame-time graph drawn with _Draw().</summary>
public sealed partial class PerfFrameTimeGraph : Control
{
    public float[] FrameTimes;
    public int Head;
    public double AvgMs { get; set; }
    public double Low1Fps { get; set; }

    public override void _Draw()
    {
        if (FrameTimes == null || FrameTimes.Length < 2) return;
        var size = Size;
        DrawRect(new Rect2(Vector2.Zero, size), new Color(0.05f, 0.07f, 0.09f), true);

        for (int i = 0; i < FrameTimes.Length; i++)
        {
            int idx = (Head + i) % FrameTimes.Length;
            float ms = FrameTimes[idx];
            float h = Math.Clamp(ms / 33.3f, 0f, 1f) * size.Y; // 33.3ms = graph top
            Color c = ms < 8.3f ? new Color(0.2f, 0.9f, 0.4f)
                     : ms < 16.7f ? new Color(0.95f, 0.8f, 0.2f)
                     : new Color(0.95f, 0.3f, 0.25f);
            DrawRect(new Rect2(i, size.Y - h, 1, h), c, false);
        }
        // 60fps reference line
        float y60 = size.Y - (16.7f / 33.3f) * size.Y;
        DrawLine(new Vector2(0, y60), new Vector2(size.X, y60), new Color(1, 1, 1, 0.25f));
        DrawString(ThemeDB.FallbackFont, new Vector2(4, y60 - 2), "16.7 ms (60 fps)",
            HorizontalAlignment.Left, -1, 10, new Color(1, 1, 1, 0.5f));
        DrawString(ThemeDB.FallbackFont, new Vector2(4, 14), $"avg {AvgMs:0.0} ms    1% low {Low1Fps:0.0} FPS",
            HorizontalAlignment.Left, -1, 10, new Color(1, 1, 1, 0.6f));
    }
}
