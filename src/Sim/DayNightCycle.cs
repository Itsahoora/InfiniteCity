using System;
using Godot;
using InfiniteCity.Render;
using Environment = Godot.Environment;

namespace InfiniteCity.Sim;

/// <summary>
/// Day/night cycle: sun/moon direction, light color/energy, sky uniforms,
/// fog and ambient color transitions, global night_factor. Runs on the main
/// thread; the rest of the game reads the exposed state.
/// </summary>
public sealed class DayNightCycle
{
    /// <summary>Hours 0..24. One full cycle = 24 real minutes (1 game hour = 1 real minute).</summary>
    public double TimeOfDay { get; private set; }
    public const double CycleRealSeconds = 1440.0;

    public DirectionalLight3D Sun { get; }
    public DirectionalLight3D Moon { get; }
    public WorldEnvironment WorldEnv { get; }
    public Environment Env { get; }
    public Vector3 SunDir { get; private set; } = Vector3.Down;
    public float NightFactor { get; private set; }   // 0 day .. 1 night
    public float DuskFactor { get; private set; }    // peaks at sunrise/sunset
    public float WetnessTarget { get; set; }

    private readonly MaterialLib _materials;
    private double _elapsed;

    public DayNightCycle(MaterialLib materials, float startTime = 10f)
    {
        _materials = materials;
        TimeOfDay = startTime;

        Sun = new DirectionalLight3D
        {
            Name = "Sun",
            ShadowEnabled = true,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits,
            DirectionalShadowBlendSplits = true,
            DirectionalShadowMaxDistance = 380f,
            DirectionalShadowFadeStart = 0.85f,
            ShadowBlur = 1.0f
        };

        Moon = new DirectionalLight3D
        {
            Name = "Moon",
            ShadowEnabled = false,
            LightColor = new Color(0.55f, 0.66f, 0.95f)
        };

        Env = new Environment
        {
            BackgroundMode = Environment.BGMode.Sky,
            Sky = materials.Sky,
            AmbientLightSource = Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.6f, 0.7f, 0.9f),
            AmbientLightEnergy = 0.35f,
            TonemapMode = Environment.ToneMapper.Aces,
            TonemapExposure = 1.0f,
            GlowEnabled = true,
            GlowIntensity = 0.55f,
            GlowStrength = 1.05f,
            GlowBlendMode = Environment.GlowBlendModeEnum.Softlight,
            GlowHdrThreshold = 0.9f,
            SsaoEnabled = true,
            SsaoIntensity = 1.4f,
            SsaoRadius = 2.0f,
            FogEnabled = true,
            FogLightColor = new Color(0.55f, 0.62f, 0.70f),
            FogDensity = 0.0012f,
            FogHeight = 4f,
            FogHeightDensity = 0.06f,
            FogAerialPerspective = 0.35f,
            ReflectedLightSource = Godot.Environment.ReflectionSource.Sky
        };
        WorldEnv = new WorldEnvironment { Name = "WorldEnv", Environment = Env };
    }

    public void AddTo(Node3D parent)
    {
        parent.AddChild(WorldEnv);
        parent.AddChild(Sun);
        parent.AddChild(Moon);
    }

    public void SetTimeOfDay(float hours)
    {
        TimeOfDay = ((hours % 24f) + 24f) % 24f;
    }

    public void Tick(double delta)
    {
        TimeOfDay += delta * (24.0 / CycleRealSeconds);
        if (TimeOfDay >= 24.0) TimeOfDay -= 24.0;

        // Sun path: rises in the east (+X), arcs overhead, sets west (-X), tilted toward +Z.
        double ang = (TimeOfDay - 6.0) / 24.0 * Math.Tau; // 0 at 6:00, pi at 18:00
        Vector3 dir = new Vector3((float)Math.Cos(ang), (float)(Math.Sin(ang) * 0.92), 0.42f).Normalized();
        SunDir = dir;

        float dayness = MathF.Max(0f, dir.Y);
        NightFactor = Math.Clamp((0.08f - dir.Y) / 0.20f, 0f, 1f);
        float dusk = MathF.Abs(dir.Y) < 0.22f ? 1f - MathF.Abs(dir.Y) / 0.22f : 0f;
        DuskFactor = dusk;

        Sun.Position = dir * 2000f;
        Sun.LookAt(Vector3.Zero, Vector3.Up);
        Sun.LightEnergy = 1.55f * dayness;
        Sun.LightColor = new Color(
            Mathf.Lerp(1.0f, 0.98f, dayness),
            Mathf.Lerp(0.62f, 0.95f, dayness),
            Mathf.Lerp(0.38f, 0.88f, dayness));

        Vector3 moonDir = new Vector3(-dir.X, MathF.Max(0.30f, -dir.Y * 0.85f), -dir.Z).Normalized();
        Moon.Position = moonDir * 2000f;
        Moon.LookAt(Vector3.Zero, Vector3.Up);
        Moon.LightEnergy = 0.16f * NightFactor;

        // Ambient + fog
        Color dayAmb = new(0.58f, 0.66f, 0.85f);
        Color nightAmb = new(0.10f, 0.13f, 0.22f);
        Color duskAmb = new(0.42f, 0.30f, 0.26f);
        Color amb = dayAmb.Lerp(nightAmb, NightFactor).Lerp(duskAmb, dusk * 0.5f);
        Env.AmbientLightColor = amb;
        Env.AmbientLightEnergy = Mathf.Lerp(0.34f, 0.20f, NightFactor);

        Color dayFog = new(0.60f, 0.67f, 0.76f);
        Color nightFog = new(0.045f, 0.06f, 0.11f);
        Color duskFog = new(0.78f, 0.48f, 0.34f);
        Color fog = dayFog.Lerp(nightFog, NightFactor).Lerp(duskFog, dusk * 0.65f);
        Env.FogLightColor = fog;
        Env.FogDensity = Mathf.Lerp(0.0011f, 0.0022f, NightFactor) + WetnessTarget * 0.0025f;

        // Sky + globals
        _elapsed += delta;
        _materials.SkyProxy.Set("sun_dir", dir);
        _materials.SkyProxy.Set("night_factor", NightFactor);
        _materials.SkyProxy.Set("dusk_factor", dusk);
        _materials.SkyProxy.Set("u_time", (float)_elapsed);
        MaterialLib.SetGlobal("night_factor", NightFactor);
    }
}
