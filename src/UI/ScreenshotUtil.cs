using System;
using System.IO;
using Godot;

namespace InfiniteCity.UI;

/// <summary>
/// F12 screenshot capture. Hides the UI, waits for the next completed frame,
/// captures the viewport, saves a timestamped PNG to user://screenshots
/// (which resolves to %AppData%/Godot/app_userdata/Infinite City on Windows),
/// and reports the outcome through a notification callback.
/// </summary>
public static class ScreenshotUtil
{
    public static async System.Threading.Tasks.Task CaptureAsync(CanvasLayer uiLayer, Action<string> notify)
    {
        try
        {
            bool wasVisible = uiLayer.Visible;
            uiLayer.Visible = false;
            // Wait until a frame with the UI hidden has actually been drawn:
            // one ProcessFrame for the hidden frame to render, one more so the
            // viewport texture reflects it.
            await uiLayer.ToSignal(uiLayer.GetTree(), SceneTree.SignalName.ProcessFrame);
            await uiLayer.ToSignal(uiLayer.GetTree(), SceneTree.SignalName.ProcessFrame);

            Image image = uiLayer.GetViewport().GetTexture().GetImage();
            uiLayer.Visible = wasVisible;

            string dir = ProjectSettings.GlobalizePath("user://screenshots");
            Directory.CreateDirectory(dir);
            DateTime now = DateTime.Now;
            string path = Path.Combine(dir, $"InfiniteCity_{now:yyyyMMdd}_{now:HHmmss}.png");
            image.SavePng(path);

            notify?.Invoke($"Screenshot saved: {path}");
        }
        catch (Exception e)
        {
            uiLayer.Visible = true;
            notify?.Invoke($"Screenshot failed: {e.Message}");
            GD.PushError($"InfiniteCity: screenshot failed: {e}");
        }
    }
}
