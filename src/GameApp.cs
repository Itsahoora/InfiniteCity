using System;
using System.Collections.Generic;
using Godot;
using InfiniteCity.Core;
using InfiniteCity.Gen;
using InfiniteCity.MathX;
using InfiniteCity.Render;
using InfiniteCity.Sim;
using InfiniteCity.Stream;
using InfiniteCity.UI;
using PlayerController = InfiniteCity.Player.PlayerController;

namespace InfiniteCity;

/// <summary>
/// Application root. Owns the state machine (Menu / Loading / Playing / Paused),
/// the world lifecycle, all subsystems and the UI layer. All children are built
/// from code; the .tscn only attaches this script.
/// </summary>
public sealed partial class GameApp : Node
{
    public enum AppState { Menu, Loading, Playing, Paused }

    private AppState _state = AppState.Menu;
    private AppSettings _settings;

    // UI
    private CanvasLayer _uiLayer;
    private MainMenu _mainMenu;
    private LoadingScreen _loading;
    private Hud _hud;
    private PauseMenu _pauseMenu;
    private SettingsPanel _settingsPanel;
    private PerfOverlay _perf;

    // World
    private ChunkStreamer _streamer;
    private WorldStructure _structure;
    private WorldMaps _maps;
    private MaterialLib _materials;
    private DayNightCycle _dayNight;
    private WeatherSystem _weather;
    private TrafficSystem _traffic;
    private PlayerController _player;
    private ulong _worldSeed;
    private string _worldSeedText = "";

    private const double LoadingChunkRadius = 2;
    private double _loadingTimer;

    public override void _Ready()
    {
        // Self-test mode: `godot --headless --path . -- --selftest`
        string[] args = OS.GetCmdlineUserArgs();
        if (Array.IndexOf(args, "--selftest") >= 0)
        {
            Tests.SelfTest.Run(this);
            return;
        }
        bool autostart = Array.IndexOf(args, "--autostart") >= 0;

        InputActions.RegisterAll();
        MeshData.Calibrate();
        _settings = AppSettings.Load();
        _settings.Sanitize();

        var theme = UiTheme.Build();

        _uiLayer = new CanvasLayer { Name = "UI", Layer = 10 };
        AddChild(_uiLayer);

        _mainMenu = new MainMenu();
        _mainMenu.Theme = theme;
        _mainMenu.ExploreRequested += seed => StartWorld(seed);
        _mainMenu.SettingsRequested += () => { _settingsPanel.RefreshControls(); _settingsPanel.Open(); };
        _uiLayer.AddChild(_mainMenu);
        _mainMenu.RefreshRecent(_settings.RecentSeeds);

        _loading = new LoadingScreen();
        _uiLayer.AddChild(_loading);

        _hud = new Hud();
        _uiLayer.AddChild(_hud);

        _pauseMenu = new PauseMenu();
        _pauseMenu.Theme = theme;
        _pauseMenu.ResumeRequested += Resume;
        _pauseMenu.SettingsRequested += () => { _settingsPanel.RefreshControls(); _settingsPanel.Open(); };
        _pauseMenu.RegenerateRequested += seed => { _pauseMenu.Close(); StartWorld(seed); };
        _pauseMenu.TeleportRequested += (x, z) => { Teleport(x, z); _pauseMenu.Close(); };
        _pauseMenu.MainMenuRequested += ReturnToMenu;
        _uiLayer.AddChild(_pauseMenu);

        _settingsPanel = new SettingsPanel(_settings, OnSettingChanged);
        _settingsPanel.Theme = theme;
        _settingsPanel.Closed += OnSettingsClosed;
        _uiLayer.AddChild(_settingsPanel);

        _perf = new PerfOverlay();
        _perf.Theme = theme;
        _perf.InfoProvider = BuildPerfInfo;
        _uiLayer.AddChild(_perf);

        ApplyGraphics();
        DisplayServer.WindowSetTitle("Infinite City");
        GetWindow().Title = "Infinite City";

        _mainMenu.Visible = true;

        if (autostart)
        {
            var r = new Random();
            StartWorld(r.NextInt64(100_000, 999_999_999).ToString());
        }
    }

    // ------------------------------------------------------------------
    // World lifecycle
    // ------------------------------------------------------------------

    private void StartWorld(string seedText)
    {
        DisposeWorld();
        if (string.IsNullOrEmpty(seedText))
        {
            var r = new Random();
            seedText = r.NextInt64(100_000, 999_999_999).ToString();
        }
        _worldSeedText = seedText;
        _worldSeed = Hash64.SeedFromString(seedText);
        _settings.WorldSeed = seedText;
        PushRecentSeed(seedText);
        _settings.Save();

        _maps = new WorldMaps(_worldSeed);
        _structure = new WorldStructure(_worldSeed, _maps);
        _materials = new MaterialLib();

        _streamer = new ChunkStreamer { Name = "WorldRoot" };
        AddChild(_streamer);
        _streamer.Setup(_structure, _maps, _materials, _settings);

        _dayNight = new DayNightCycle(_materials, _settings.TimeOfDay);
        _dayNight.AddTo(_streamer);
        _weather = new WeatherSystem(_materials, _dayNight, _settings);
        _weather.AttachRain(_streamer);
        _traffic = new TrafficSystem(_structure);
        _traffic.SetDensity(_settings.TrafficDensity);
        _traffic.Attach(_streamer, _materials.Vehicle, _materials.Emissive);

        _player = new PlayerController();
        _player.Setup(_settings);
        _streamer.AddChild(_player);
        _player.SetSpawn(64, 64); // drop near the origin crossing

        ApplyGraphics();

        _state = AppState.Loading;
        _loadingTimer = 0;
        _loading.Begin(_worldSeedText);
        _mainMenu.Visible = false;
        _pauseMenu.Close();
        _perf.Visible = false;
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    private void PushRecentSeed(string seed)
    {
        _settings.RecentSeeds.Remove(seed);
        _settings.RecentSeeds.Insert(0, seed);
        while (_settings.RecentSeeds.Count > 8) _settings.RecentSeeds.RemoveAt(_settings.RecentSeeds.Count - 1);
        _mainMenu.RefreshRecent(_settings.RecentSeeds);
    }

    private void DisposeWorld()
    {
        if (_streamer != null)
        {
            _streamer.DisposeScheduler(); // joins worker threads cleanly
            _streamer.QueueFree();
            _streamer = null;
        }
        _player = null;
        _traffic = null;
        _weather = null;
        _dayNight = null;
        _materials = null;
        _structure = null;
        _maps = null;
    }

    private void ReturnToMenu()
    {
        DisposeWorld();
        _state = AppState.Menu;
        _pauseMenu.Close();
        _hud.Visible = false;
        _loading.End();
        _mainMenu.Visible = true;
        _mainMenu.RefreshRecent(_settings.RecentSeeds);
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    private void Teleport(long x, long z)
    {
        if (_player == null) return;
        _player.Teleport(x, z);
        _streamer.Update(_player.GlobalX, _player.GlobalZ, Vector3.Zero);
        _hud.Notify($"Teleported to ({x}, {z})");
    }

    private void Pause()
    {
        if (_state != AppState.Playing) return;
        _state = AppState.Paused;
        _pauseMenu.Open(BuildWorldInfoLine());
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    private void Resume()
    {
        if (_state != AppState.Paused) return;
        _state = AppState.Playing;
        _pauseMenu.Close();
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    // ------------------------------------------------------------------
    // Settings application
    // ------------------------------------------------------------------

    private void OnSettingChanged()
    {
        _settings.Sanitize();
        ApplyGraphics();
        if (_state == AppState.Playing || _state == AppState.Paused || _state == AppState.Loading)
        {
            _streamer?.SetViewDistance(_settings.ViewDistanceForPreset);
            _traffic?.SetDensity(_settings.TrafficDensity);
            _weather?.SetMode(_settings.Weather, _settings.RainIntensity);
            if (_dayNight != null) _dayNight.SetTimeOfDay(_settings.TimeOfDay);
            _player?.SetFov(_settings.Fov);
        }
        _settings.Save();
    }

    private void OnSettingsClosed()
    {
        if (_state == AppState.Menu)
        {
            _mainMenu.RefreshRecent(_settings.RecentSeeds);
        }
    }

    /// <summary>Apply all graphics-related settings to viewports, environment and lights.</summary>
    private void ApplyGraphics()
    {
        var win = GetWindow();
        DisplayServer.WindowSetVsyncMode(_settings.VSync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
        Engine.MaxFps = _settings.FpsCap;
        DisplayServer.WindowSetMode(_settings.Fullscreen ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Windowed);
        win.Msaa3D = _settings.AntiAliasing switch
        {
            AntiAlias.Msaa2x => Viewport.Msaa.Msaa2X,
            AntiAlias.Msaa4x => Viewport.Msaa.Msaa4X,
            AntiAlias.Msaa8x => Viewport.Msaa.Msaa8X,
            _ => Viewport.Msaa.Disabled
        };
        win.UseTaa = _settings.UseTaa;
        win.ScreenSpaceAA = _settings.UseFxaa ? Viewport.ScreenSpaceAAEnum.Fxaa : Viewport.ScreenSpaceAAEnum.Disabled;
        win.Scaling3DScale = _settings.RenderScale;

        if (_dayNight != null)
        {
            var sun = _dayNight.Sun;
            sun.ShadowEnabled = _settings.Shadows != ShadowQuality.Off;
            sun.DirectionalShadowMaxDistance = _settings.Shadows switch
            {
                ShadowQuality.Low => 160f,
                ShadowQuality.Medium => 260f,
                _ => 400f
            };
            sun.ShadowBlur = _settings.Shadows switch
            {
                ShadowQuality.Low => 0.4f,
                ShadowQuality.Medium => 0.9f,
                _ => 1.3f
            };
            _dayNight.Env.GlowEnabled = _settings.GlowEnabled;
            _dayNight.Env.SsaoEnabled = _settings.SsaoEnabled;
        }
    }

    // ------------------------------------------------------------------
    // Frame updates
    // ------------------------------------------------------------------

    public override void _Process(double delta)
    {
        _perf?.SampleFrame(delta);

        switch (_state)
        {
            case AppState.Menu:
                break;

            case AppState.Loading:
            {
                _streamer.Update(_player.GlobalX, _player.GlobalZ, Vector3.Zero);
                int integrated = _streamer.IntegrateResults(12.0);
                _streamer.ApplyLods(delta, 6);
                _streamer.TickLamps(delta);

                long pcx = (long)Math.Floor(_player.GlobalX / WorldStructure.ChunkSize);
                long pcz = (long)Math.Floor(_player.GlobalZ / WorldStructure.ChunkSize);
                int need = 0, have = 0;
                for (long dx = -2; dx <= 2; dx++)
                    for (long dz = -2; dz <= 2; dz++)
                    {
                        need++;
                        if (_streamer.HasChunk(pcx + dx, pcz + dz)) have++;
                    }
                double progress = have / (double)need;
                _loading.SetProgress(progress,
                    $"Generating city blocks...  {have}/{need} chunks   ·   seed {_worldSeedText}");

                _loadingTimer += delta;
                if (progress >= 1.0 && _loadingTimer > 0.75)
                {
                    _loading.End();
                    _state = AppState.Playing;
                    _hud.Visible = true;
                    _hud.Notify("Welcome to Infinite City - press F1 for controls");
                    Input.MouseMode = Input.MouseModeEnum.Captured;
                    GD.Print($"InfiniteCity: world '{_worldSeedText}' ready in {_loadingTimer:0.0}s " +
                             $"({_streamer.LoadedChunks} chunks loaded, view radius {_settings.ViewDistanceForPreset})");
                }
                break;
            }

            case AppState.Playing:
            case AppState.Paused:
            {
                _streamer.Update(_player.GlobalX, _player.GlobalZ, _player.Velocity);
                _streamer.IntegrateResults(2.5);
                _streamer.ApplyLods(delta);
                _streamer.TickLamps(delta);

                // keep origin consistent for the player
                _player.SetOrigin(_streamer.OriginX, _streamer.OriginZ);
                _traffic?.Render(_streamer.OriginX, _streamer.OriginZ, _player.GlobalX, _player.GlobalZ);

                if (_state == AppState.Playing)
                {
                    UpdateHud();
                }
                break;
            }
        }
    }

    private void UpdateHud()
    {
        double gx = _player.GlobalX, gz = _player.GlobalZ;
        var district = _maps.DistrictAt(gx, gz);
        string districtName = district switch
        {
            DistrictType.Downtown => "Downtown",
            DistrictType.Commercial => "Commercial",
            DistrictType.Residential => "Residential",
            DistrictType.Industrial => "Industrial",
            DistrictType.Park => "Park",
            DistrictType.Water => "Waterfront",
            _ => "Street"
        };
        string time = $"{(int)_dayNight.TimeOfDay:00}:{(int)(_dayNight.TimeOfDay % 1.0 * 60):00}";
        string weather = _weather.IsRaining ? "Rain" : (_weather.Wetness > 0.25f ? "Wet" : "Clear");
        _hud.SetInfo(districtName, time, weather, $"{_player.CurrentSpeed:0.0} m/s");
        _hud.SetMode($"{_player.Mode}   ·   fly x{_player.FlySpeedMultiplier:0.0}   ·   seed {_worldSeedText}");
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_state == AppState.Playing)
        {
            _dayNight?.Tick(delta);
            _weather?.Tick(delta, _player.Position);
            _traffic?.FixedTick(delta, _player.GlobalX, _player.GlobalZ);
            _streamer.LampsOn = _dayNight != null && _dayNight.NightFactor > 0.15f;
        }
        else if (_state == AppState.Loading)
        {
            // keep the sky/lights coherent while the first chunks stream in
            _dayNight?.Tick(0.0);
            _streamer.LampsOn = _dayNight != null && _dayNight.NightFactor > 0.15f;
        }
    }

    // ------------------------------------------------------------------
    // Input
    // ------------------------------------------------------------------

    public override void _Input(InputEvent e)
    {
        if (_settings == null) return;

        if (e is InputEventMouseButton mb && mb.Pressed && _player != null &&
            (_state == AppState.Playing) && _player.Mode == PlayerController.MoveMode.Fly)
        {
            if (mb.ButtonIndex == MouseButton.WheelUp) _player.AdjustFlySpeed(1.25f);
            else if (mb.ButtonIndex == MouseButton.WheelDown) _player.AdjustFlySpeed(0.8f);
        }

        if (e is InputEventMouseMotion mm && _state == AppState.Playing &&
            Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            _player?.LookInput(mm.Relative);
        }

        if (e is InputEventKey k && k.Pressed && !k.Echo)
        {
            if (k.IsActionPressed(InputActions.PerfOverlay)) { _perf.Toggle(); }
            if (_state == AppState.Playing || _state == AppState.Paused)
            {
                if (k.IsActionPressed(InputActions.Pause))
                {
                    if (_state == AppState.Paused) Resume(); else Pause();
                }
                if (k.IsActionPressed(InputActions.ToggleMode))
                {
                    _player.ToggleMode();
                    _hud.Notify(_player.Mode == PlayerController.MoveMode.Fly ? "Free flight" : "Walking");
                }
                if (k.IsActionPressed(InputActions.Help)) _hud.SetHelpVisible(!_hud.IsHelpVisible);
                if (k.IsActionPressed(InputActions.ToggleUi)) _hud.UiHidden = !_hud.UiHidden;
                if (k.IsActionPressed(InputActions.Screenshot))
                {
                    _hud.Flash();
                    _ = ScreenshotUtil.CaptureAsync(_uiLayer, msg => _hud.Notify(msg));
                }
            }
        }
    }

    // ------------------------------------------------------------------
    // Performance overlay content (real measurements only)
    // ------------------------------------------------------------------

    private string BuildWorldInfoLine()
    {
        double gx = _player.GlobalX, gz = _player.GlobalZ;
        long cx = (long)Math.Floor(gx / WorldStructure.ChunkSize);
        long cz = (long)Math.Floor(gz / WorldStructure.ChunkSize);
        string d = _maps?.DistrictAt(gx, gz).ToString() ?? "-";
        string time = _dayNight != null ? $"{(int)_dayNight.TimeOfDay:00}:{(int)(_dayNight.TimeOfDay % 1.0 * 60):00}" : "--:--";
        return $"seed {_worldSeedText}    pos ({gx:0}, {gz:0})    chunk ({cx}, {cz})    {d}    {time}";
    }

    private string BuildPerfInfo()
    {
        var b = new System.Text.StringBuilder();
        double fps = Engine.GetFramesPerSecond();
        b.AppendLine("RENDERING");
        b.AppendLine($"  fps {fps:0}    avg {_perf.AvgFps:0.0}    1% low {_perf.Low1:0.0}");
        b.AppendLine($"  frame {_perf.LastFrameMs:0.00} ms   avg {_perf.AvgFrameMs:0.00} ms");

        ulong drawCalls = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame);
        ulong prims = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame);
        ulong objects = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalObjectsInFrame);
        b.AppendLine($"  draw calls {drawCalls}   primitives {prims:N0}   objects {objects}");

        b.AppendLine("WORLD STREAMING");
        if (_streamer != null)
        {
            var sched = _streamer.Scheduler;
            b.AppendLine($"  loaded {_streamer.LoadedChunks}   near-collision {_streamer.CollisionChunks}");
            b.AppendLine($"  queued {sched.QueuedCount}   active {sched.JobCount}   done {sched.CompletedCount}   canceled {sched.CanceledCount}");
            b.AppendLine($"  gen avg {sched.GenMsAvg:0.0} ms   integrate avg {_streamer.AvgIntegrationMs:0.00} ms (last {_streamer.LastIntegrationMs:0.00})");
        }
        else
        {
            b.AppendLine("  no world");
        }

        b.AppendLine("MEMORY");
        double staticMem = Performance.GetMonitor(Performance.Monitor.MemoryStatic) / (1024.0 * 1024.0);
        double msgMem = Performance.GetMonitor(Performance.Monitor.MemoryMessageBufferMax) / (1024.0 * 1024.0);
        b.AppendLine($"  static {staticMem:0} MB   message buf {msgMem:0.0} MB");
        double vmem = Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed) / (1024.0 * 1024.0);
        if (vmem > 0) b.AppendLine($"  video mem {vmem:0} MB");
        else b.AppendLine("  video mem n/a");

        b.AppendLine("WORLD");
        if (_player != null && _maps != null)
        {
            double gx = _player.GlobalX, gz = _player.GlobalZ;
            long cx = (long)Math.Floor(gx / WorldStructure.ChunkSize);
            long cz = (long)Math.Floor(gz / WorldStructure.ChunkSize);
            string d = _maps.DistrictAt(gx, gz).ToString();
            b.AppendLine($"  seed {_worldSeedText}   chunk ({cx}, {cz})   district {d}");
            b.AppendLine($"  global pos {gx:0.0}, {gz:0.0}");
            b.AppendLine($"  mode {_player.Mode}   speed {_player.CurrentSpeed:0.0} m/s");
            b.AppendLine($"  sim TPS {_traffic?.MeasuredTps ?? 0} (target 60)");
            if (_dayNight != null)
                b.AppendLine($"  time {(int)_dayNight.TimeOfDay:00}:{(int)(_dayNight.TimeOfDay % 1.0 * 60):00}   night {_dayNight.NightFactor:0.00}");
            if (_weather != null)
                b.AppendLine($"  weather {(_weather.IsRaining ? "rain" : "clear")}   wet {_weather.Wetness:0.00}   traffic {_traffic?.VehicleCount ?? 0}");
        }
        else
        {
            b.AppendLine("  no world loaded");
        }
        return b.ToString();
    }
}
