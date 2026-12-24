using System.Numerics;
using Raylib_cs;
using Rts.Platform;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>
/// Draws units from interpolated snapshots with GPU instancing: one procedural model per blueprint
/// (<see cref="UnitModels"/>), one instanced draw per body/turret mesh, team color per instance.
/// Land units tilt with the terrain, air units bank into turns, ships bob. Turrets follow TurretHeading.
/// Units under construction are drawn as a rising hologram. Also renders the unit shadow map.
/// Meshes dither-fade out when zooming to the strategic view (icons fade in, see <see cref="IconRenderer"/>).
/// </summary>
public sealed unsafe partial class UnitRenderer : IDisposable
{
    private readonly BlueprintDb _db;
    private readonly Terrain? _terrain;
    private readonly Dictionary<int, UnitModel> _models = new();
    private readonly UnitModel?[] _modelOf; // the same by blueprint number: every unit asks at every frame
    private readonly List<UnitModel> _active = new();
    private readonly List<(UnitModel model, bool turret, Matrix4x4 m, Vector4 data)> _holo = new();
    private readonly ShadowMap _shadow;

    /// <summary>Debug: draw one model of every shape near the first start position (CLI --gallery).</summary>
    public static bool Gallery;
    private UnitGallery? _gallery;

    // Stats (for the perf overlay).
    public int DrawnUnits { get; private set; }
    public int DrawCalls { get; private set; }

    public UnitRenderer(BlueprintDb db) : this(db, null) { }

    public UnitRenderer(BlueprintDb db, Terrain? terrain)
    {
        _db = db;
        _modelOf = new UnitModel?[db.Count];
        _terrain = terrain;
        _shadow = new ShadowMap();
    }

    public static Matrix4x4 ModelMatrix(Vector3 pos, float heading, Vector3 size)
    {
        // Model forward is +Z; heading h points along (cos h, sin h) in the (x, z) plane.
        var m = Matrix4x4.CreateScale(size) * Matrix4x4.CreateRotationY(MathF.PI * 0.5f - heading) * Matrix4x4.CreateTranslation(pos);
        return Matrix4x4.Transpose(m); // raylib expects column-major
    }

    /// <summary>Mesh visibility vs camera distance: 1 when close, 0 in the strategic view.</summary>
    public static float MeshFade(float camDistance) =>
        1f - Math.Clamp((camDistance - (IconRenderer.HideMeshDistance - 70f)) / 70f, 0f, 1f);

    /// <summary>Unit meshes: <see cref="MeshFade"/>, or 1 at any distance when the strategic icons are off (F2).
    /// Props keep <see cref="MeshFade"/>.</summary>
    public static float UnitMeshFade(float camDistance) => IconRenderer.Enabled ? MeshFade(camDistance) : 1f;

    public UnitModel ModelFor(UnitBlueprint bp)
    {
        if (!_models.TryGetValue(bp.Index, out var m))
        {
            m = UnitModels.Build(bp);
            _models[bp.Index] = m;
        }
        return m;
    }

    private UnitModel Model(int bpIndex) => _modelOf[bpIndex] ??= ModelFor(_db[bpIndex]);

    private void Use(UnitModel m)
    {
        if (m.Listed) return;
        m.Listed = true;
        _active.Add(m);
    }

    /// <summary>Empties every mesh of the models in <see cref="_active"/> and the list: each pass that gathers units starts here. Never
    /// clear the list or single meshes by hand: what is left in a mesh is drawn again by the next pass that uses the model.</summary>
    private void ClearActive()
    {
        foreach (var m in _active) { m.ClearInstances(); m.Listed = false; }
        _active.Clear();
    }

    /// <param name="poses">Built for <paramref name="cur"/> and <paramref name="prev"/>.</param>
    public void Draw(PoseTable poses, SimSnapshot cur, SimSnapshot? prev, float alpha, Colour[] armyColors)
    {
        SyncMaterialModels(); // (V3) UnitRenderer.Materials.cs
        _poseFrame++; // barrel tips: this frame's turret poses (UnitRenderer.Muzzle.cs)
        var fv = FrameView.Capture();
        float fade = UnitMeshFade(Atmosphere.CameraDistance);
        DrawnUnits = 0;
        DrawCalls = 0;
        _submerged.Clear();
        if (fade <= 0.001f) return;
        float time = Atmosphere.Time;

        ClearActive();
        _fullOnly = false;
        BeginLod(fv); // (9b-2) far units use the low-poly meshes: UnitRenderer.Lod.cs
        BeginParts(fv, cur, prev, alpha); // (V5) part rigs of near units: UnitRenderer.Parts.cs
        BeginCad(); // (track C, C2) jointed CAD models: UnitRenderer.Cad.cs
        _holo.Clear();

        Span<Vector4> teamCols = stackalloc Vector4[Math.Max(1, armyColors.Length)];
        for (int a = 0; a < armyColors.Length; a++)
            teamCols[a] = new Vector4(armyColors[a].R / 255f, armyColors[a].G / 255f, armyColors[a].B / 255f, 0);

        using (LoopTimer.Time(UnitLoop.Gather)) // (R1)
        for (int k = 0; k < cur.UnitCount; k++)
        {
            ref var v = ref cur.Units[k];
            var model = Model(v.Bp);
            float midY = (model.MinY + model.MaxY) * 0.5f;
            if (!fv.SphereVisible(poses.PlaceAt(v.Index, alpha) + new Vector3(0, midY, 0), model.Radius)) continue;
            var stance = StanceOf(poses, v.Index, alpha);
            DrawnUnits++;
            var col = (uint)v.Army < (uint)teamCols.Length ? teamCols[v.Army] : new Vector4(0.7f, 0.7f, 0.7f, 0);
            bool building = (v.Flags & UnitFlags.UnderConstruction) != 0;
            float buildFrac = building ? v.BuildFrac : 1f;
            if (!building && _fx != null && _fx.WarpFrac(v.Index, v.Gen, out float warp)) { building = true; buildFrac = warp; } // (9b) ACU warp-in hologram
            if (!building && IsSubmerged(model, stance.Pos)) { _submerged.Add((model, v.Index, stance, col)); continue; } // UnitRenderer.Submerged.cs
            if (!building && (v.Status & UnitStatus.Cloaked) != 0) continue; // translucent shimmer in DrawStatus (UnitRenderer.Status.cs)
            if (!building) stance.Pos = WalkingShip(model, in v, prev, stance.Pos, stance.Heading, col, time); // Salem ashore: UnitRenderer.WalkingShip.cs
            _rigK = k; // (V5) the view the part rigs read
            if (!building && DamageFx.On) col.W = DamageRules.ShaderW(v.HealthFrac); // (V7) panel char: DamageFx.cs
            AddUnit(model, v.Index, stance, col, building, buildFrac, time);
            _rigK = -1;
            // In-place upgrade: the target model grows around the structure as a construction hologram.
            if (v.UpgradeBp >= 0) AddUnit(Model(v.UpgradeBp), v.Index, stance, col, true, MathF.Max(0.02f, v.UpgradeFrac), time);
        }

        AddCargo(cur, prev, alpha, teamCols, fv, time); // units inside transports / docked aircraft: UnitRenderer.Cargo.cs
        AddDrones(poses, cur, alpha, teamCols, fv); // (12b-2) Kennel drones: UnitRenderer.Drones.cs
        AddDying(teamCols, fv); // (9b) death sequences: UnitRenderer.Death.cs

        // Fog of war: last-seen enemy structures ("ghosts"), greyed team color; the fog dims them further.
        for (int k = 0; k < cur.GhostCount; k++)
        {
            ref var g = ref cur.Ghosts[k];
            var model = Model(g.Bp);
            if (!fv.SphereVisible(g.Pos + new Vector3(0, (model.MinY + model.MaxY) * 0.5f, 0), model.Radius)) continue;
            var tc = (uint)g.Army < (uint)teamCols.Length ? teamCols[g.Army] : new Vector4(0.7f, 0.7f, 0.7f, 0);
            AddUnit(model, -1 - k, StanceAt(model, g.Pos, g.Heading, g.Heading), Vector4.Lerp(tc, new Vector4(0.45f, 0.45f, 0.45f, 0), 0.5f), false, 1f, time);
        }

        if (Gallery) AddGallery(time, teamCols);

        FrameProfiler.Sub("units:gather");
        // 1) Shadow pass (units only).
        bool shadowPass = _shadow.Supported && ShadowMap.Enabled;
        if (shadowPass)
        {
            var target = fv.CamPos + fv.CamForward * Atmosphere.CameraDistance;
            _shadow.Fit(fv, target, Atmosphere.CameraDistance);
            _shadow.Begin();
            var dp = Shaders.UnitDepth;
            dp.Use();
            dp.SetMatrix("viewProj", _shadow.LightVPGl);
            foreach (var m in _active)
            {
                m.Body.Draw();
                m.Turret?.Draw();
                m.LodBody?.Draw();
                m.LodTurret?.Draw();
                DrawNear(m, false);
            }
            DrawCad(null, false); // (track C, C2)
            _shadow.End();
        }
        FrameProfiler.Sub("units:shadow");

        // 2) Opaque lit pass.
        var sp = Shaders.UnitLit;
        sp.Use();
        sp.SetMatrix("viewProj", fv.ViewProjGl);
        Atmosphere.Apply(sp, fv);
        sp.Set("fade", fade);
        ShadowMap.Bind(sp);
        FogRenderer.Bind(sp);
        TerrainRenderer.BindSelfShadow(sp); // (9b-2) units in the shadow of hills
        DetailTextures.Bind(sp); // (owner session) detail atlas of skinned models
        BindMaterials(sp); // (V3) UnitRenderer.Materials.cs
        sp.Use();
        foreach (var m in _active)
        {
            BindModelMaterial(sp, m);
            if (shadowPass) { m.Body.DrawAgain(); m.Turret?.DrawAgain(); m.LodBody?.DrawAgain(); m.LodTurret?.DrawAgain(); }
            else { m.Body.Draw(); m.Turret?.Draw(); m.LodBody?.Draw(); m.LodTurret?.Draw(); }
            DrawCalls += (m.Body.Count > 0 ? 1 : 0) + (m.Turret?.Count > 0 ? 1 : 0) + (m.LodBody?.Count > 0 ? 1 : 0) + (m.LodTurret?.Count > 0 ? 1 : 0);
            DrawCalls += DrawNear(m, shadowPass); // (V5) near meshes and parts
        }
        DrawCalls += DrawCad(sp, shadowPass); // (track C, C2) UnitRenderer.Cad.cs
        EndLod();

        // 3) Construction holograms (translucent, no depth writes).
        if (_holo.Count > 0)
        {
            var used = new HashSet<InstancedMesh>();
            foreach (var (model, isTurret, mtx, data) in _holo)
            {
                var im = isTurret ? model.Turret! : model.Body;
                if (!used.Contains(im)) { im.Clear(); used.Add(im); }
                im.Add(mtx, data);
            }
            var hp = Shaders.UnitHolo;
            hp.Use();
            hp.SetMatrix("viewProj", fv.ViewProjGl);
            Atmosphere.Apply(hp, fv);
            hp.Set("fade", fade);
            hp.Use();
            Rlgl.DisableDepthMask();
            foreach (var im in used) { im.Draw(); DrawCalls++; }
            Rlgl.EnableDepthMask();
            foreach (var im in used) im.Clear();
        }
        Rlgl.DisableShader();
    }

    /// <summary>One unit as it stands at this frame, without what follows the clock (bob, waves).</summary>
    private struct Stance
    {
        public Vector3 Pos;
        public Quaternion Rotation;
        public float Heading, TurretYaw;
    }

    private static Stance StanceOf(PoseTable poses, int slot, float alpha)
    {
        var row = poses.At(slot, alpha);
        return new Stance { Pos = row.Position, Rotation = row.Rotation, Heading = poses.HeadingAt(slot, alpha), TurretYaw = row.TurretYaw };
    }

    /// <summary>What has no slot and does not move: ghosts, the gallery.</summary>
    private Stance StanceAt(UnitModel model, Vector3 pos, float heading, float turretYaw) => new()
    {
        Pos = pos, Heading = heading, TurretYaw = turretYaw,
        Rotation = PoseRules.Rotation(heading, PoseRules.Up(model.Kind, pos, heading, 0, 0, _terrain)),
    };

    private void AddUnit(UnitModel model, int index, in Stance stance, Vector4 teamCol, bool building, float buildFrac, float time)
    {
        var (pos, heading) = (stance.Pos, stance.Heading);
        bool cad = CadFor(model, building); // (track C, C2) the jointed CAD model: UnitRenderer.Cad.cs
        bool lod = !building && !cad && !_fullOnly && LodFor(model, index, pos); // (9b-2) UnitRenderer.Lod.cs
        bool near = !building && !lod && !cad && !_fullOnly && NearFor(model, pos); // (V5) parts: UnitRenderer.Parts.cs
        bool walker = near && model.LegCycle > 0 && model.Kind is PoseKind.Ground or PoseKind.Hover;
        Matrix4x4 m;
        if (walker && FitWalker(model, ref pos, out var up)) m = PoseRules.Body(pos, heading, up); // (V5) UnitRenderer.Parts.cs
        else
        {
            pos.Y += PoseRules.Bob(model.Kind, time, index);
            m = model.Kind == PoseKind.Naval ? PoseRules.Body(pos, heading, PoseRules.Rock(heading, time, index)) : PoseRules.Body(pos, stance.Rotation);
            up = new Vector3(m.M21, m.M22, m.M23);
        }

        float height = model.MaxY - model.MinY;
        float cut = model.MinY + Math.Clamp(buildFrac, 0, 1) * height;
        if (building) _holo.Add((model, false, m, new Vector4(teamCol.X, teamCol.Y, teamCol.Z, cut)));
        else if (cad) AddCad(model, m, teamCol);
        else
        {
            Use(model);
            (lod ? model.LodBody! : near ? model.BodyNear ?? model.Body : model.Body).Add(m, teamCol);
            if (near) AddBodyParts(model, index, m, teamCol, time);
        }

        if (model.Turret == null) return;
        float yaw = model.TurretMode == TurretMode.Spin ? (building ? heading : time * model.SpinSpeed + index * 0.7f) : (building ? heading : stance.TurretYaw);
        var tm = PoseRules.Turret(m, yaw);
        if (!building) RecordMuzzlePose(model, index, m, up, new Vector3(tm.M31, tm.M32, tm.M33), near); // shots leave the barrel tip: UnitRenderer.Muzzle.cs
        if (cad) return; // (track C, C2) the jointed model drew the turret
        for (int pi = 0; pi < model.TurretPivots.Length; pi++)
        {
            var pivot = model.TurretPivots[pi];
            var wp = Vector3.Transform(pivot, m);
            tm.M41 = wp.X; tm.M42 = wp.Y; tm.M43 = wp.Z;
            if (building) _holo.Add((model, true, tm, new Vector4(teamCol.X, teamCol.Y, teamCol.Z, cut - pivot.Y)));
            else if (near) { (model.TurretNear ?? model.Turret).Add(tm, teamCol); AddTurretParts(model, index, pi, tm, teamCol, time); }
            else (lod ? model.LodTurret! : model.Turret).Add(tm, teamCol);
        }
    }

    private void AddGallery(float time, ReadOnlySpan<Vector4> teamCols)
    {
        if (_terrain == null) return;
        if (_gallery == null)
        {
            if (PerfLog.Enabled) UnitGallery.PrintBuildTimes(_db.All.Where(bp => !_models.ContainsKey(bp.Index)), bp => ModelFor(bp));
            _gallery = new UnitGallery(_terrain);
        }
        int n = 0;
        foreach (var (bp, pos) in _gallery.Things)
        {
            var model = ModelFor(bp);
            float built = UnitGallery.Built(n, time);
            AddUnit(model, n, StanceAt(model, pos, UnitGallery.Heading, UnitGallery.Heading + UnitGallery.Turn(time)), teamCols[n % teamCols.Length], built < 1, built, time);
            n++;
        }
    }

    public void Dispose()
    {
        foreach (var m in _models.Values) m.DisposeMeshes();
        _models.Clear();
        Array.Clear(_modelOf);
        _shadow.Dispose();
    }
}
