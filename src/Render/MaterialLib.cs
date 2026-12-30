using Godot;

namespace InfiniteCity.Render;

/// <summary>
/// Central material library. All materials are created once and shared;
/// per-instance variation travels through MultiMesh instance colors/custom data.
/// Global shader parameters (night_factor, wetness, rain_intensity) are declared
/// in project.godot and driven by the simulation.
/// </summary>
public sealed class MaterialLib
{
    public ShaderMaterial Surface { get; }
    public ShaderMaterial Markings { get; }
    public ShaderMaterial Water { get; }
    public ShaderMaterial Impostor { get; }
    public ShaderMaterial Building { get; }
    public ShaderMaterial BasicTint { get; }
    public ShaderMaterial Foliage { get; }
    public ShaderMaterial Lamp { get; }
    public ShaderMaterial Vehicle { get; }
    public ShaderMaterial Emissive { get; }
    public Sky Sky { get; }
    public SkyShaderProxy SkyProxy { get; }

    private readonly Shader _skyShader;

    public MaterialLib()
    {
        Surface = Load("res://shaders/city_surface.gdshader");
        Markings = Load("res://shaders/markings.gdshader");
        Water = Load("res://shaders/water.gdshader");
        Impostor = Load("res://shaders/impostor.gdshader");
        Building = Load("res://shaders/building.gdshader");
        BasicTint = Load("res://shaders/basic_tint.gdshader");
        Foliage = Load("res://shaders/foliage.gdshader");
        Lamp = Load("res://shaders/props_lamp.gdshader");
        Vehicle = Load("res://shaders/vehicle.gdshader");
        Emissive = Load("res://shaders/emissive.gdshader");

        _skyShader = GD.Load<Shader>("res://shaders/sky.gdshader");
        _skyMaterial = new ShaderMaterial { Shader = _skyShader };
        Sky = new Sky { SkyMaterial = _skyMaterial };
        SkyProxy = new SkyShaderProxy(_skyMaterial);
    }

    private readonly ShaderMaterial _skyMaterial;

    private static ShaderMaterial Load(string path)
    {
        var shader = GD.Load<Shader>(path);
        return new ShaderMaterial { Shader = shader };
    }

    // ------------------------------------------------------------------
    // Global shader parameters (project.godot [shader_globals])
    // ------------------------------------------------------------------

    public static void SetGlobal(string name, float value) => RenderingServer.GlobalShaderParameterSet(name, value);

    public static void SetGlobal(string name, in Color value) => RenderingServer.GlobalShaderParameterSet(name, value);

    public static void SetGlobal(string name, in Vector3 value) => RenderingServer.GlobalShaderParameterSet(name, value);
}

/// <summary>Small helper for pushing per-frame uniforms into the sky shader material.</summary>
public sealed class SkyShaderProxy
{
    private readonly ShaderMaterial _material;
    public SkyShaderProxy(ShaderMaterial material) { _material = material; }

    public void Set(string param, in Variant value) => _material.SetShaderParameter(param, value);
}
