using System;
using Godot;
using InfiniteCity.Core;
using InfiniteCity.Render;

namespace InfiniteCity.Sim;

/// <summary>
/// Dynamic weather: clear <-> rain with smooth intensity ramps, wet surfaces
/// (global wetness shader parameter), rain particles around the player, and
/// sky cloud cover. Weather state is runtime simulation state (not part of
/// deterministic world generation).
/// </summary>
public sealed class WeatherSystem
{
    private readonly MaterialLib _materials;
    private readonly DayNightCycle _dayNight;
    private GpuParticles3D _rain;
    private ParticleProcessMaterial _rainProc;
    private readonly Random _rng = new(); // runtime weather is not world-deterministic

    public WeatherMode Mode { get; private set; }
    public float TargetIntensity { get; private set; }
    public float Intensity { get; private set; }     // current rain intensity 0..1
    public float Wetness { get; private set; }       // accumulated surface wetness 0..1
    public bool IsRaining => Intensity > 0.04f;

    private double _autoTimer;
    private bool _autoRaining;
    private const double AutoMinDuration = 90.0;
    private const double AutoMaxDuration = 300.0;

    public WeatherSystem(MaterialLib materials, DayNightCycle dayNight, AppSettings settings)
    {
        _materials = materials;
        _dayNight = dayNight;
        Mode = settings.Weather;
        TargetIntensity = Mode switch
        {
            WeatherMode.Rain => MathF.Max(0.15f, settings.RainIntensity),
            WeatherMode.Clear => 0f,
            _ => 0f
        };
        _autoRaining = false;
        _autoTimer = 120.0;
        _dayNight.WetnessTarget = 0f;
    }

    public void SetMode(WeatherMode mode, float intensitySetting)
    {
        Mode = mode;
        switch (mode)
        {
            case WeatherMode.Clear: TargetIntensity = 0f; break;
            case WeatherMode.Rain: TargetIntensity = MathF.Max(0.15f, intensitySetting); break;
            case WeatherMode.Auto:
                // Don't inherit a forced-rain intensity from the previous mode.
                TargetIntensity = 0f;
                _autoTimer = 30.0; // re-evaluate soon
                break;
        }
    }

    /// <summary>Build the rain particle system (main thread, play mode only).</summary>
    public void AttachRain(Node3D parent)
    {
        var quad = new QuadMesh { Size = new Vector2(0.5f, 0.035f) };
        parent.AddChild(_rain = new GpuParticles3D
        {
            Name = "Rain",
            Amount = 3000,
            Lifetime = 1.35,
            VisibilityAabb = new Aabb(new Vector3(-45, -40, -45), new Vector3(90, 80, 90)),
            ProcessMaterial = BuildRainProcess(),
            DrawOrder = GpuParticles3D.DrawOrderEnum.Index,
            DrawPass1 = quad,
            MaterialOverride = BuildRainMaterial(),
            Emitting = false
        });
    }

    private ParticleProcessMaterial BuildRainProcess()
    {
        _rainProc = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(45, 38, 45),
            Direction = new Vector3(0.06f, -1, 0.03f),
            Spread = 4f,
            Gravity = new Vector3(0, -16f, 0),
            InitialVelocityMin = 2f,
            InitialVelocityMax = 3f,
            LifetimeRandomness = 0.35f
        };
        return _rainProc;
    }

    private static Material BuildRainMaterial()
    {
        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0.65f, 0.72f, 0.85f, 0.16f),
            BillboardMode = BaseMaterial3D.BillboardModeEnum.FixedY,
            DisableAmbientLight = true
        };
        return mat;
    }

    public void Tick(double delta, Vector3 playerLocalPos)
    {
        // Auto mode transitions
        if (Mode == WeatherMode.Auto)
        {
            _autoTimer -= delta;
            if (_autoTimer <= 0)
            {
                _autoRaining = !_autoRaining && _rng.NextDouble() < 0.45;
                TargetIntensity = _autoRaining ? 0.3f + (float)_rng.NextDouble() * 0.6f : 0f;
                _autoTimer = _autoRaining
                    ? AutoMinDuration + _rng.NextDouble() * (AutoMaxDuration - AutoMinDuration) * 0.4
                    : AutoMinDuration + _rng.NextDouble() * (AutoMaxDuration - AutoMinDuration);
            }
        }

        // Smooth intensity ramp (about 10 s)
        Intensity = Mathf.MoveToward(Intensity, TargetIntensity, (float)delta * 0.1f);

        // Wetness accumulates while raining, dries slowly afterwards
        if (Intensity > 0.05f) Wetness = Mathf.MoveToward(Wetness, Intensity, (float)delta * 0.04f);
        else Wetness = Mathf.MoveToward(Wetness, 0f, (float)delta * 0.006f);

        _dayNight.WetnessTarget = Wetness;
        MaterialLib.SetGlobal("wetness", Wetness);
        MaterialLib.SetGlobal("rain_intensity", Intensity);

        // Sky uniforms
        float cloudCover = Mathf.Lerp(0.3f, 0.88f, MathF.Max(Intensity, Wetness * 0.4f));
        _materials.SkyProxy.Set("cloud_cover", cloudCover);
        _materials.SkyProxy.Set("rain_intensity", Intensity);

        // Rain particles follow the player
        if (_rain != null)
        {
            _rain.Position = playerLocalPos + new Vector3(0, 22f, 0);
            bool raining = Intensity > 0.05f;
            _rain.Emitting = raining;
            _rain.AmountRatio = Mathf.Clamp(Intensity, 0.05f, 1f);
        }
    }
}
