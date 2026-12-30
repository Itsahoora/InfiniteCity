using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Godot;

namespace InfiniteCity.Core;

/// <summary>Graphics preset levels. Each preset fully configures rendering + generation parameters.</summary>
public enum GraphicsPreset { Low = 0, Medium = 1, High = 2, Ultra = 3, Custom = 4 }

/// <summary>Weather mode.</summary>
public enum WeatherMode { Clear = 0, Rain = 1, Auto = 2 }

/// <summary>Shadow quality levels.</summary>
public enum ShadowQuality { Off = 0, Low = 1, Medium = 2, High = 3 }

/// <summary>MSAA levels.</summary>
public enum AntiAlias { Off = 0, Msaa2x = 1, Msaa4x = 2, Msaa8x = 3 }

/// <summary>
/// All persistent application settings. Stored as JSON under user://settings.json.
/// Every field is actually consumed by the engine application.
/// </summary>
public class AppSettings
{
    // ---- World ----
    public string WorldSeed { get; set; } = "";
    public int ViewDistance { get; set; } = 5;             // chunks radius (3..8)
    public WeatherMode Weather { get; set; } = WeatherMode.Auto;
    public float RainIntensity { get; set; } = 0.6f;       // 0..1
    public int TrafficDensity { get; set; } = 40;          // simulated vehicles near player (0..120)
    public List<string> RecentSeeds { get; set; } = new(); // recently played worlds

    // ---- Graphics ----
    public GraphicsPreset Preset { get; set; } = GraphicsPreset.High;
    public bool VSync { get; set; } = true;
    public int FpsCap { get; set; } = 0;                   // 0 = unlimited
    public bool Fullscreen { get; set; }                   // borderless fullscreen
    public AntiAlias AntiAliasing { get; set; } = AntiAlias.Msaa4x;
    public bool UseTaa { get; set; } = true;
    public bool UseFxaa { get; set; } = true;
    public ShadowQuality Shadows { get; set; } = ShadowQuality.High;
    public bool SsaoEnabled { get; set; } = true;
    public bool GlowEnabled { get; set; } = true;
    public float RenderScale { get; set; } = 1.0f;         // 0.5..1.0

    // ---- Time of day at world start (hours 0..24) ----
    public float TimeOfDay { get; set; } = 10.0f;

    // ---- Controls ----
    public float MouseSensitivity { get; set; } = 2.6f;     // arbitrary 0.5..8
    public bool InvertY { get; set; }
    public float Fov { get; set; } = 82f;
    public float FlySpeed { get; set; } = 24f;             // base fly speed m/s

    // ---- Streaming ----
    public bool ShowChunkBorders { get; set; }             // debug aid

    // ------------------------------------------------------------------
    // Derived per-preset values (generation + rendering tunables)
    // ------------------------------------------------------------------
    public int ViewDistanceForPreset => Preset switch
    {
        GraphicsPreset.Low => 3,
        GraphicsPreset.Medium => 4,
        GraphicsPreset.High => 5,
        GraphicsPreset.Ultra => 7,
        _ => ViewDistance
    };

    public static ShadowQuality ShadowForPreset(GraphicsPreset p) => p switch
    {
        GraphicsPreset.Low => ShadowQuality.Low,
        GraphicsPreset.Medium => ShadowQuality.Medium,
        GraphicsPreset.High => ShadowQuality.High,
        GraphicsPreset.Ultra => ShadowQuality.High,
        _ => ShadowQuality.High
    };

    public static AntiAlias AaForPreset(GraphicsPreset p) => p switch
    {
        GraphicsPreset.Low => AntiAlias.Off,
        GraphicsPreset.Medium => AntiAlias.Msaa2x,
        GraphicsPreset.High => AntiAlias.Msaa4x,
        GraphicsPreset.Ultra => AntiAlias.Msaa8x,
        _ => AntiAlias.Msaa4x
    };

    /// <summary>Apply a named preset to this settings object (individual settings can then be overridden).</summary>
    public void ApplyPreset(GraphicsPreset p)
    {
        Preset = p;
        switch (p)
        {
            case GraphicsPreset.Low:
                ViewDistance = 3; Shadows = ShadowQuality.Low; AntiAliasing = AntiAlias.Off;
                SsaoEnabled = false; GlowEnabled = true; RenderScale = 0.7f;
                UseTaa = false; UseFxaa = true; TrafficDensity = 20;
                break;
            case GraphicsPreset.Medium:
                ViewDistance = 4; Shadows = ShadowQuality.Medium; AntiAliasing = AntiAlias.Msaa2x;
                SsaoEnabled = true; GlowEnabled = true; RenderScale = 0.85f;
                UseTaa = true; UseFxaa = false; TrafficDensity = 40;
                break;
            case GraphicsPreset.High:
                ViewDistance = 5; Shadows = ShadowQuality.High; AntiAliasing = AntiAlias.Msaa4x;
                SsaoEnabled = true; GlowEnabled = true; RenderScale = 1.0f;
                UseTaa = true; UseFxaa = false; TrafficDensity = 50;
                break;
            case GraphicsPreset.Ultra:
                ViewDistance = 7; Shadows = ShadowQuality.High; AntiAliasing = AntiAlias.Msaa8x;
                SsaoEnabled = true; GlowEnabled = true; RenderScale = 1.0f;
                UseTaa = true; UseFxaa = false; TrafficDensity = 80;
                break;
        }
    }

    // ------------------------------------------------------------------
    // Persistence (user://settings.json via System.Text.Json)
    // ------------------------------------------------------------------
    private static string SettingsPath =>
        ProjectSettings.GlobalizePath("user://settings.json");

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        IncludeFields = false
    };

    public static AppSettings Load()
    {
        try
        {
            string path = SettingsPath;
            if (File.Exists(path))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), JsonOpts);
                if (s != null)
                {
                    s.Sanitize();
                    return s;
                }
            }
        }
        catch (Exception e)
        {
            GD.PushWarning($"InfiniteCity: settings load failed: {e.Message}");
        }
        var fresh = new AppSettings();
        fresh.ApplyPreset(GraphicsPreset.High);
        return fresh;
    }

    public void Save()
    {
        try
        {
            string path = SettingsPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
            File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOpts));
        }
        catch (Exception e)
        {
            GD.PushWarning($"InfiniteCity: settings save failed: {e.Message}");
        }
    }

    /// <summary>Clamp everything into safe ranges so a corrupted settings file can never break the app.</summary>
    public void Sanitize()
    {
        WorldSeed ??= "";
        ViewDistance = Math.Clamp(ViewDistance, 2, 8);
        RainIntensity = Mathf.Clamp(RainIntensity, 0f, 1f);
        TrafficDensity = Math.Clamp(TrafficDensity, 0, 120);
        FpsCap = Math.Clamp(FpsCap, 0, 480);
        MouseSensitivity = Mathf.Clamp(MouseSensitivity, 0.2f, 10f);
        Fov = Math.Clamp(Fov, 50f, 110f);
        FlySpeed = Math.Clamp(FlySpeed, 4f, 300f);
        RenderScale = Math.Clamp(RenderScale, 0.5f, 1.0f);
        TimeOfDay = ((TimeOfDay % 24f) + 24f) % 24f;
    }
}
