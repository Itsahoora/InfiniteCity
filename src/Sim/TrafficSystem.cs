using System;
using System.Collections.Generic;
using Godot;
using InfiniteCity.Core;
using InfiniteCity.Gen;
using InfiniteCity.MathX;
using InfiniteCity.Render;

namespace InfiniteCity.Sim;

/// <summary>
/// Lightweight near-player traffic simulation.
/// - Vehicles travel along avenue lanes (right-hand traffic, two lanes per direction)
/// - They obey deterministic traffic lights, keep following distances, and turn at
///   intersections along smooth bezier arcs
/// - All vehicle state is stored in global world coordinates; only vehicles near the
///   player exist. Rendering goes through a single MultiMesh.
/// </summary>
public sealed class TrafficSystem
{
    private sealed class Vehicle
    {
        public int Axis;      // 0 = vertical (moves along Z), 1 = horizontal (moves along X)
        public int Line;      // avenue index
        public int Dir;       // +1 / -1 along the axis
        public int Lane;      // 0 inner, 1 outer
        public double S;      // global position along the movement axis
        public double Speed;
        public double Cruise;
        public ulong Seed;
        public Color Paint;
        public TurnArc Turn;  // active turn or null
    }

    private sealed class TurnArc
    {
        public Vector2 Entry, Control, Exit;
        public double Len;
        public double Phase;
        public int NewAxis, NewLine, NewDir, NewLane;
    }

    private sealed class LaneKey
    {
        public int Axis, Line, Dir, Lane;
        public override int GetHashCode() => (int)Hash64.Combine(9701, (ulong)Axis, (ulong)(Line + 8), (ulong)((Dir + 2) * 16 + Lane));
        public override bool Equals(object obj) => obj is LaneKey k && k.Axis == Axis && k.Line == Line && k.Dir == Dir && k.Lane == Lane;
    }

    public const float SimRadius = 420f;
    public const float DespawnRadius = 540f;
    private const double GreenTime = 10.0, YellowTime = 2.0;
    private const double Cycle = 24.0;
    private const double CarLen = 4.8;

    private readonly WorldStructure _structure;
    private readonly List<Vehicle> _vehicles = new(128);
    private readonly Dictionary<LaneKey, List<Vehicle>> _lanes = new(64);
    private readonly Random _spawnRng = new(); // runtime state (spawning), not world determinism

    private double _simTime;
    public int TargetDensity { get; set; }

    // rendering
    private MultiMeshInstance3D _vehicleNode;
    private MultiMesh _vehicleMM;
    private MultiMeshInstance3D _dotNode;
    private MultiMesh _dotMM;
    private int _mmCapacity = -1;
    private int _dotCapacity = -1;
    private ulong _lastDotRebuildMs = ulong.MaxValue;
    private readonly List<(Vector3 pos, Color color)> _dots = new(64);
    private readonly List<(long ci, long cj)> _nearCrossings = new(16);

    public int VehicleCount => _vehicles.Count;
    public double SimTime => _simTime;
    public int MeasuredTps { get; private set; }
    private int _tickCounter;
    private double _tpsTimer;

    private static readonly Color[] Paints =
    {
        new(0.72f, 0.73f, 0.75f), new(0.10f, 0.10f, 0.12f), new(0.52f, 0.08f, 0.07f),
        new(0.13f, 0.22f, 0.45f), new(0.78f, 0.77f, 0.70f), new(0.86f, 0.72f, 0.10f)
    };

    public TrafficSystem(WorldStructure structure)
    {
        _structure = structure;
    }

    // ------------------------------------------------------------------
    // Deterministic traffic light state
    // ------------------------------------------------------------------

    private static int Phase(ulong crossKey)
    {
        return (int)(Hash64.Mix(crossKey) % (ulong)Cycle);
    }

    /// <summary>0 = green, 1 = yellow, 2 = red for the given axis at the given simulation time.</summary>
    public int LightState(ulong crossKey, int axis, double time)
    {
        int t = (int)(time % Cycle);
        int p = Phase(crossKey);
        int rel = ((t - p) % (int)Cycle + (int)Cycle) % (int)Cycle;
        if (axis == 0) // vertical
        {
            if (rel < GreenTime) return 0;
            if (rel < GreenTime + YellowTime) return 1;
            return 2;
        }
        else
        {
            if (rel >= GreenTime + YellowTime && rel < GreenTime * 2 + YellowTime) return 0;
            if (rel >= GreenTime * 2 + YellowTime) return 1;
            return 2;
        }
    }

    // ------------------------------------------------------------------
    // Geometry helpers
    // ------------------------------------------------------------------

    private double LineCenter(int axis, int line) => axis == 0 ? _structure.AvenueX(line) : _structure.AvenueZ(line);
    private double LineHalf(int axis, int line) => axis == 0 ? _structure.AvenueHalfWidth(line) : _structure.AvenueHalfDepth(line);

    /// <summary>Perpendicular lane offset coordinate (right-hand traffic).</summary>
    private double LaneCoord(int axis, int line, int dir, int lane)
    {
        double c = LineCenter(axis, line);
        double off = LineHalf(axis, line) * (0.32 + 0.40 * lane);
        // Right side of heading +Z is -X; right of +X is +Z.
        if (axis == 0) return c - dir * off;
        return c + dir * off;
    }

    // ------------------------------------------------------------------
    // Simulation
    // ------------------------------------------------------------------

    public void FixedTick(double dt, double playerX, double playerZ)
    {
        _simTime += dt;
        _tickCounter++;
        _tpsTimer += dt;
        if (_tpsTimer >= 1.0)
        {
            MeasuredTps = (int)(_tickCounter / _tpsTimer);
            _tickCounter = 0;
            _tpsTimer = 0;
        }

        ManagePopulation(dt, playerX, playerZ);

        // Lane grouping for following-distance logic
        _lanes.Clear();
        foreach (var v in _vehicles)
        {
            if (v.Turn != null) continue;
            var key = new LaneKey { Axis = v.Axis, Line = v.Line, Dir = v.Dir, Lane = v.Lane };
            if (!_lanes.TryGetValue(key, out var list)) _lanes[key] = list = new List<Vehicle>(8);
            list.Add(v);
        }
        foreach (var kv in _lanes)
        {
            var list = kv.Value;
            list.Sort((a, b) => a.Dir > 0 ? a.S.CompareTo(b.S) : b.S.CompareTo(a.S));
        }

        foreach (var v in _vehicles)
        {
            if (v.Turn != null)
            {
                TickTurning(v, dt);
                continue;
            }

            // ---- next crossing on this line ----
            double crossS;
            int crossLine;
            ulong crossKey;
            if (!FindNextCrossing(v, out crossS, out crossLine, out crossKey))
            {
                // no crossing nearby: cruise
                v.Speed = Mathf.MoveToward((float)v.Speed, (float)v.Cruise, 6f * (float)dt);
                Advance(v, dt);
                continue;
            }

            double halfCross = v.Axis == 0 ? LineHalf(1, crossLine) : LineHalf(0, crossLine);
            double stopS = crossS - v.Dir * (halfCross + 2.2);
            double distToStop = (stopS - v.S) * v.Dir;

            int state = LightState(crossKey, v.Axis, _simTime);
            double vAllowed = v.Cruise;

            if (distToStop > 0 && distToStop < 90)
            {
                bool mustStop = state == 2 || (state == 1 && distToStop > 14);
                if (mustStop)
                {
                    vAllowed = Math.Min(vAllowed, Math.Sqrt(2.0 * 4.5 * Math.Max(0, distToStop - 1.5)));
                    if (distToStop < 1.2) vAllowed = 0;
                }
            }

            // ---- following distance ----
            var key = new LaneKey { Axis = v.Axis, Line = v.Line, Dir = v.Dir, Lane = v.Lane };
            if (_lanes.TryGetValue(key, out var lane) && lane.Count > 1)
            {
                int idx = lane.IndexOf(v);
                if (idx >= 0 && idx < lane.Count - 1)
                {
                    var front = lane[idx + 1];
                    double gap = (front.S - v.S) * v.Dir - CarLen;
                    if (gap < 30)
                        vAllowed = Math.Min(vAllowed, Math.Max(0, front.Speed + (gap - 5.0) * 0.9));
                }
            }

            v.Speed = Mathf.MoveToward((float)v.Speed, (float)vAllowed, 9f * (float)dt);
            Advance(v, dt);

            // ---- crossing the intersection: turn decision ----
            if (distToStop <= 0.3 && v.Speed > 0.5)
            {
                bool green = LightState(crossKey, v.Axis, _simTime) == 0;
                if (green)
                {
                    double roll = Hash64.ToDouble01(Hash64.Combine(v.Seed, 9801, crossKey));
                    if (roll < 0.42) StartTurn(v, crossS, crossLine);
                }
            }
        }

        // Despawn far vehicles
        _vehicles.RemoveAll(v =>
        {
            double px = v.Axis == 0 ? LaneCoord(0, v.Line, v.Dir, v.Lane) : v.S;
            double pz = v.Axis == 0 ? v.S : LaneCoord(1, v.Line, v.Dir, v.Lane);
            double dx = px - playerX, dz = pz - playerZ;
            return dx * dx + dz * dz > DespawnRadius * DespawnRadius;
        });
    }

    private void Advance(Vehicle v, double dt)
    {
        v.S += v.Dir * v.Speed * dt;
    }

    private bool FindNextCrossing(Vehicle v, out double crossS, out int crossLine, out ulong crossKey)
    {
        crossS = 0; crossLine = 0; crossKey = 0;
        double c = v.S;
        int lineGuess = v.Axis == 0 ? _structure.RowIndexAt(c) : _structure.StripIndexAt(c);
        double bestDist = double.MaxValue;
        bool found = false;
        for (int k = -1; k <= 2; k++)
        {
            int other = lineGuess + k;
            double pos = v.Axis == 0 ? _structure.AvenueZ(other) : _structure.AvenueX(other);
            double dist = (pos - c) * v.Dir;
            if (dist > -2 && dist < bestDist)
            {
                bestDist = dist;
                crossS = pos;
                crossLine = other;
                found = true;
            }
        }
        if (!found) return false;
        crossKey = Hash64.Combine(9901,
            (ulong)(long)Math.Round((v.Axis == 0 ? LineCenter(0, v.Line) : crossS) * 4.0),
            (ulong)(long)Math.Round((v.Axis == 0 ? crossS : LineCenter(1, v.Line)) * 4.0));
        return true;
    }

    private void StartTurn(Vehicle v, double crossS, int crossLine)
    {
        // Right or left turn based on the vehicle seed + crossing key.
        ulong h = Hash64.Combine(v.Seed, 9811, (ulong)(long)crossLine);
        bool left = Hash64.ToDouble01(h) < 0.38;

        int newAxis = 1 - v.Axis;
        int newDir;
        // heading +Z right turn -> -X ; heading -Z right -> +X ; heading +X right -> +Z ; heading -X right -> -Z
        if (v.Axis == 0) newDir = v.Dir > 0 ? (left ? 1 : -1) : (left ? -1 : 1);
        else newDir = v.Dir > 0 ? (left ? -1 : 1) : (left ? 1 : -1);

        int newLine = crossLine;
        int newLane = 1; // turns exit on the outer lane (realistic and avoids clipping)

        double myCenter = LineCenter(v.Axis, v.Line);
        double myHalf = LineHalf(v.Axis, v.Line);
        double crossHalf = v.Axis == 0 ? LineHalf(1, crossLine) : LineHalf(0, crossLine);

        // Entry: on my lane just before the crossing edge; exit: on the new lane just past the far edge.
        Vector2 entry, exit;
        if (v.Axis == 0)
        {
            double laneX = LaneCoord(0, v.Line, v.Dir, v.Lane);
            entry = new Vector2((float)laneX, (float)(crossS - v.Dir * (crossHalf + 1.0)));
            double exitX = myCenter + newDir * (myHalf + 1.5);
            double exitZ = LaneCoord(1, newLine, newDir, newLane);
            exit = new Vector2((float)exitX, (float)exitZ);
        }
        else
        {
            double laneZ = LaneCoord(1, v.Line, v.Dir, v.Lane);
            entry = new Vector2((float)(crossS - v.Dir * (crossHalf + 1.0)), (float)laneZ);
            double exitZ = myCenter + newDir * (myHalf + 1.5);
            double exitX = LaneCoord(0, newLine, newDir, newLane);
            exit = new Vector2((float)exitX, (float)exitZ);
        }
        Vector2 control = new(exit.X, entry.Y);

        double len = (control - entry).Length() + (exit - control).Length();
        v.Turn = new TurnArc
        {
            Entry = entry, Control = control, Exit = exit,
            Len = Math.Max(6.0, len),
            NewAxis = newAxis, NewLine = newLine, NewDir = newDir, NewLane = newLane
        };
    }

    private void TickTurning(Vehicle v, double dt)
    {
        var t = v.Turn;
        t.Phase += (v.Speed * dt) / t.Len;
        if (t.Phase >= 1.0)
        {
            v.Axis = t.NewAxis; v.Line = t.NewLine; v.Dir = t.NewDir; v.Lane = t.NewLane;
            v.S = v.Axis == 0 ? t.Exit.Y : t.Exit.X;
            v.S += v.Dir * 1.0;
            v.Turn = null;
            return;
        }
        // Keep a reasonable turning speed
        v.Speed = Math.Min(v.Speed, 7.5);
    }

    // ------------------------------------------------------------------
    // Population management
    // ------------------------------------------------------------------

    private void ManagePopulation(double dt, double playerX, double playerZ)
    {
        if (_vehicles.Count >= TargetDensity) return;

        // Spawn up to 3 per tick while under target.
        for (int attempt = 0; attempt < 3 && _vehicles.Count < TargetDensity; attempt++)
        {
            int axis = _spawnRng.Next(2);
            int line, dir, lane;
            double center, s;
            if (axis == 0)
            {
                line = _structure.StripIndexAt(playerX + (_spawnRng.NextDouble() - 0.5) * 2 * SimRadius);
                center = _structure.AvenueX(line);
                double distX = center - playerX;
                if (Math.Abs(distX) > SimRadius) continue;
                s = playerZ + (_spawnRng.NextDouble() - 0.5) * 2 * SimRadius;
            }
            else
            {
                line = _structure.RowIndexAt(playerZ + (_spawnRng.NextDouble() - 0.5) * 2 * SimRadius);
                center = _structure.AvenueZ(line);
                double distZ = center - playerZ;
                if (Math.Abs(distZ) > SimRadius) continue;
                s = playerX + (_spawnRng.NextDouble() - 0.5) * 2 * SimRadius;
            }
            dir = _spawnRng.Next(2) == 0 ? 1 : -1;
            lane = _spawnRng.Next(2);

            // lane spacing check
            bool occupied = false;
            foreach (var v in _vehicles)
            {
                if (v.Axis != axis || v.Line != line || v.Dir != dir || v.Lane != lane || v.Turn != null) continue;
                if (Math.Abs(v.S - s) < 16.0) { occupied = true; break; }
            }
            if (occupied) continue;

            ulong seed = (ulong)(_spawnRng.NextInt64());
            var rng = new Rng(seed);
            _vehicles.Add(new Vehicle
            {
                Axis = axis, Line = line, Dir = dir, Lane = lane, S = s,
                Speed = 10 + rng.NextDouble() * 4,
                Cruise = 11.5 + rng.NextDouble() * 5.5,
                Seed = seed,
                Paint = Paints[rng.Range(0, Paints.Length - 1)]
            });
        }
    }

    public void SetDensity(int density)
    {
        TargetDensity = Math.Clamp(density, 0, 120);
        while (_vehicles.Count > TargetDensity)
            _vehicles.RemoveAt(_vehicles.Count - 1);
    }

    // ------------------------------------------------------------------
    // Rendering
    // ------------------------------------------------------------------

    public void Attach(Node3D parent, Material vehicleMat, Material dotMat)
    {
        _vehicleNode = new MultiMeshInstance3D { Name = "Vehicles", MaterialOverride = vehicleMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.On };
        _vehicleMM = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true, Mesh = MeshFactory.Car() };
        _vehicleNode.Multimesh = _vehicleMM;
        parent.AddChild(_vehicleNode);

        _dotNode = new MultiMeshInstance3D { Name = "TrafficLightDots", MaterialOverride = dotMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _dotMM = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = MeshFactory.Dot() };
        _dotNode.Multimesh = _dotMM;
        parent.AddChild(_dotNode);
    }

    private static readonly Color LightGreen = new(0.1f, 0.95f, 0.2f);
    private static readonly Color LightYellow = new(0.95f, 0.8f, 0.1f);
    private static readonly Color LightRed = new(0.95f, 0.12f, 0.1f);

    /// <summary>Push current vehicle + traffic-light state to the renderers. Main thread, per frame.</summary>
    public void Render(double originX, double originZ, double playerX, double playerZ)
    {
        int n = _vehicles.Count;
        if (_mmCapacity != Math.Max(n, 8))
        {
            _mmCapacity = Math.Max(n, 8);
            _vehicleMM.InstanceCount = _mmCapacity;
        }
        for (int i = 0; i < _mmCapacity; i++)
        {
            if (i < n)
            {
                var v = _vehicles[i];
                Vector3 pos;
                float yaw;
                if (v.Turn != null)
                {
                    var t = v.Turn;
                    Vector2 p = Bezier(t.Entry, t.Control, t.Exit, (float)t.Phase);
                    Vector2 d = BezierDerivative(t.Entry, t.Control, t.Exit, (float)t.Phase);
                    pos = new Vector3(p.X - (float)originX, 0.36f, p.Y - (float)originZ);
                    yaw = MathF.Atan2(d.X, d.Y);
                }
                else
                {
                    double px = v.Axis == 0 ? LaneCoord(0, v.Line, v.Dir, v.Lane) : v.S;
                    double pz = v.Axis == 0 ? v.S : LaneCoord(1, v.Line, v.Dir, v.Lane);
                    pos = new Vector3((float)(px - originX), 0.36f, (float)(pz - originZ));
                    yaw = v.Axis == 0 ? (v.Dir > 0 ? 0f : MathF.PI) : (v.Dir > 0 ? MathF.PI * 0.5f : -MathF.PI * 0.5f);
                }
                var xf = new Transform3D(new Basis(Vector3.Up, yaw), pos);
                _vehicleMM.SetInstanceTransform(i, xf);
                _vehicleMM.SetInstanceColor(i, v.Paint);
                _vehicleMM.SetInstanceCustomData(i, new Color(1, 0, 0)); // custom.x = 1 -> lights on
            }
            else
            {
                _vehicleMM.SetInstanceTransform(i, Transform3D.Identity.Scaled(Vector3.Zero));
            }
        }

        // Traffic light dots near the player (state-colored), refreshed on a
        // wall-clock interval so the rate does not depend on frame rate.
        ulong nowMs = Time.GetTicksMsec();
        if (_lastDotRebuildMs == ulong.MaxValue || nowMs - _lastDotRebuildMs >= 250)
        {
            _lastDotRebuildMs = nowMs;
            RebuildDots(playerX, playerZ, originX, originZ);
        }
        if (_dotCapacity != _dots.Count && _dots.Count > 0)
        {
            _dotCapacity = _dots.Count;
            _dotMM.InstanceCount = _dotCapacity;
        }
        else if (_dots.Count == 0 && _dotCapacity != 0)
        {
            _dotCapacity = 0;
            _dotMM.InstanceCount = 0;
        }
        for (int i = 0; i < _dots.Count && i < _dotCapacity; i++)
        {
            var d = _dots[i];
            _dotMM.SetInstanceTransform(i, new Transform3D(Basis.Identity, d.pos));
            _dotMM.SetInstanceColor(i, d.color);
        }
    }

    private void RebuildDots(double playerX, double playerZ, double originX, double originZ)
    {
        _dots.Clear();
        int iMin = _structure.StripIndexAt(playerX - 260), iMax = _structure.StripIndexAt(playerX + 260);
        int jMin = _structure.RowIndexAt(playerZ - 260), jMax = _structure.RowIndexAt(playerZ + 260);
        for (int i = iMin; i <= iMax; i++)
        {
            for (int j = jMin; j <= jMax; j++)
            {
                double cx = _structure.AvenueX(i), cz = _structure.AvenueZ(j);
                double hw = _structure.AvenueHalfWidth(i), hd = _structure.AvenueHalfDepth(j);
                ulong key = Hash64.Combine(9901, (ulong)(long)Math.Round(cx * 4.0), (ulong)(long)Math.Round(cz * 4.0));
                int stateV = LightState(key, 0, _simTime);
                int stateH = LightState(key, 1, _simTime);
                Color colV = StateColor(stateV);
                Color colH = StateColor(stateH);
                // Four corner heads; (-,-) & (+,+) serve the vertical axis, others horizontal.
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        double px = cx + sx * (hw + 0.9) - sx * 1.5;
                        double pz = cz + sz * (hd + 0.9) - sz * 1.5;
                        _dots.Add((new Vector3((float)(px - originX), 5.28f, (float)(pz - originZ)),
                            (sx * sz > 0) ? colV : colH));
                        if (_dots.Count > 240) return;
                    }
                }
            }
        }
    }

    private static Color StateColor(int s) => s == 0 ? LightGreen : s == 1 ? LightYellow : LightRed;

    private static Vector2 Bezier(Vector2 a, Vector2 c, Vector2 b, float t)
    {
        float u = 1 - t;
        return u * u * a + 2 * u * t * c + t * t * b;
    }

    private static Vector2 BezierDerivative(Vector2 a, Vector2 c, Vector2 b, float t)
    {
        return 2 * (1 - t) * (c - a) + 2 * t * (b - c);
    }
}
