using System.Numerics;
using Raylib_cs;
using Rts.Platform;
using Rts.Platform.Media;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>
/// Map props (8b): trees and rocks (<see cref="PropView.Kind"/> Tree / Rock). Instanced: 4 tree species (variants 0,1
/// conifers, 2,3 broadleaf) and 4 rock shapes, each with a near mesh and a low-poly far mesh (beyond
/// <see cref="NatureFarDistance"/> from the camera). The props of the client's <see cref="SnapshotMirror"/> are kept
/// bucketed in a <see cref="NatureCell"/> grid (E4: only the cells of changed props are touched per snapshot); a frame
/// only visits the cells in the frustum (thousands of props, no per-frame allocations).
/// Trees fall over in <see cref="TreeFallSeconds"/> from FallTick towards FallHeading, burn (glowing crown, flames,
/// smoke, charring foliage) and stay as charred trunks; reclaimed trees shrink and rocks sink (Mass / MassMax).
/// </summary>
public sealed partial class PropRenderer
{
    public const float NatureCell = 32f;
    public const float NatureFarDistance = 150f;
    public const float TreeFallSeconds = 1.3f;
    /// <summary>Tree model radius at scale 1 (the sim's tree radius = 0.45 × size).</summary>
    internal const float TreeUnitRadius = 0.45f;

    public int DrawnNature { get; private set; }

    private InstancedMesh[]? _natNear, _natFar; // [0..3] trees, [4..7] rocks
    private float[] _natHeight = new float[8];
    private ShaderProgram? _natShader;
    private SnapshotMirror? _natMirror;
    private int _natVersion = int.MinValue, _natGw, _natGh, _natCount, _natSeenTick = int.MinValue, _natStamp;
    private PropView[][] _cellProps = [];
    private int[] _cellN = [], _cellStamp = [];
    private float[] _cellMaxY = [];
    private readonly List<int> _natTouched = new();
    private readonly HashSet<int> _natAdded = new();
    private float _natSinceTick, _fireAcc;
    private int _fireRound;

    /// <summary>Keeps the nature props of the mirror bucketed in the cell grid, each cell its own copy of its props
    /// (drawn without indirection). (E4) After a delta only the cells of the changed props are touched
    /// (<see cref="SnapshotMirror.ChangedId"/>); a replaced set, a missed apply or a new map rebuilds all (O(props)).</summary>
    private void BucketNature(SnapshotMirror m)
    {
        if (ReferenceEquals(m, _natMirror) && m.PropVersion == _natVersion) return;
        int gw = Math.Max(1, (int)MathF.Ceiling(_ctx.Terrain.Width / NatureCell));
        int gh = Math.Max(1, (int)MathF.Ceiling(_ctx.Terrain.Height / NatureCell));
        int cells = gw * gh;
        bool step = ReferenceEquals(m, _natMirror) && m.PropVersion == _natVersion + 1 && !m.PropsReplaced && _cellN.Length == cells;
        _natMirror = m;
        _natVersion = m.PropVersion;
        _natGw = gw; _natGh = gh;
        var props = m.Props;
        if (!step)
        {
            if (_cellN.Length != cells)
            {
                _cellProps = new PropView[cells][];
                _cellN = new int[cells];
                _cellStamp = new int[cells];
                _cellMaxY = new float[cells];
            }
            Array.Clear(_cellN);
            Array.Fill(_cellMaxY, float.MinValue);
            _natCount = 0;
            for (int k = 0; k < props.Length; k++)
                if (props[k].Kind != PropKind.Wreck) AddNature(props[k]);
            return;
        }
        // A changed prop shows twice in the change list (old and new state): drop every copy, then add the current one.
        _natStamp++;
        _natTouched.Clear();
        _natAdded.Clear();
        for (int k = 0; k < m.ChangedId.Count; k++)
        {
            if (m.ChangedKind[k] == PropKind.Wreck) continue;
            int c = CellOf(m.ChangedAt[k]);
            if (_cellStamp[c] != _natStamp) { _cellStamp[c] = _natStamp; _natTouched.Add(c); }
            RemoveNature(c, m.ChangedId[k]);
        }
        for (int k = 0; k < m.ChangedId.Count; k++)
        {
            if (m.ChangedKind[k] == PropKind.Wreck || !_natAdded.Add(m.ChangedId[k])) continue;
            int i = m.IndexOf(m.ChangedId[k]);
            if (i >= 0) AddNature(props[i]);
        }
        foreach (int c in _natTouched)
        {
            float y = float.MinValue;
            var items = _cellProps[c];
            for (int j = 0; j < _cellN[c]; j++) y = MathF.Max(y, items[j].Pos.Y);
            _cellMaxY[c] = y;
        }
    }

    private void AddNature(in PropView p)
    {
        int c = CellOf(p.Pos);
        ref var items = ref _cellProps[c];
        items ??= new PropView[8];
        if (_cellN[c] == items.Length) Array.Resize(ref items, items.Length * 2);
        items[_cellN[c]++] = p;
        if (p.Pos.Y > _cellMaxY[c]) _cellMaxY[c] = p.Pos.Y;
        _natCount++;
    }

    private void RemoveNature(int c, int id)
    {
        var items = _cellProps[c];
        int n = _cellN[c];
        for (int j = 0; j < n; j++)
        {
            if (items[j].Id != id) continue;
            items[j] = items[n - 1];
            _cellN[c] = n - 1;
            _natCount--;
            return;
        }
    }

    private int CellOf(Vector3 pos)
    {
        int cx = Math.Clamp((int)(pos.X / NatureCell), 0, _natGw - 1);
        int cz = Math.Clamp((int)(pos.Z / NatureCell), 0, _natGh - 1);
        return cz * _natGw + cx;
    }

    /// <summary>Draws trees and rocks (inside Draw3D.Begin / End). <paramref name="fade"/> = unit mesh fade (strategic zoom).</summary>
    private void DrawNature(SimSnapshot cur, SnapshotMirror mirror, float gameDt, float fade, FrameView fv)
    {
        DrawnNature = 0;
        BucketNature(mirror);
        if (_natCount == 0) return;
        EnsureNatureMeshes();
        if (cur.Tick != _natSeenTick) { _natSeenTick = cur.Tick; _natSinceTick = 0; }
        else _natSinceTick = MathF.Min(_natSinceTick + gameDt, 0.1f);
        for (int i = 0; i < 8; i++) { _natNear![i].Clear(); _natFar![i].Clear(); }

        _fireAcc += gameDt;
        bool fire = _ps != null && _fireAcc >= 0.08f && Atmosphere.CameraDistance < 230f;
        if (fire) { _fireAcc = 0; _fireRound++; }
        int fireBudget = 64;
        var cam = fv.CamPos;
        float far2 = NatureFarDistance * NatureFarDistance;
        float half = NatureCell * 0.5f, cellR = NatureCell * 0.7072f + 4f;

        for (int cz = 0; cz < _natGh; cz++)
        for (int cx = 0; cx < _natGw; cx++)
        {
            int c = cz * _natGw + cx;
            int n = _cellN[c];
            if (n == 0) continue;
            var items = _cellProps[c];
            var center = new Vector3(cx * NatureCell + half, _cellMaxY[c], cz * NatureCell + half);
            if (!fv.SphereVisible(center, cellR + 6f)) continue;
            for (int j = 0; j < n; j++)
            {
                ref var p = ref items[j];
                bool tree = p.Kind == PropKind.Tree;
                int mi = (tree ? 0 : 4) + (p.Variant & 3);
                float s = tree ? p.Radius / TreeUnitRadius : p.Radius;
                float h = _natHeight[mi] * s;
                if (!fv.SphereVisible(p.Pos + new Vector3(0, h * 0.5f, 0), h * 0.6f + 0.5f)) continue;
                DrawnNature++;
                float left = p.MassMax > 0 ? Math.Clamp(p.Mass / p.MassMax, 0f, 1f) : 1f;
                float rnd = Hash(p.Id, 7);
                var data = new Vector4(rnd, 0, 0, tree ? 1f : 0f);
                Matrix4x4 m;
                if (!tree)
                {
                    float sink = 0.12f * s + (1f - left) * 0.5f * s;
                    m = YawScale(p.Heading, s, s * (0.8f + 0.4f * Hash(p.Id, 8)), new Vector3(p.Pos.X, p.Pos.Y - sink, p.Pos.Z));
                }
                else
                {
                    s *= 0.6f + 0.4f * left;
                    var f = p.Flags;
                    float age = (cur.Tick - p.StateTick) * 0.1f + _natSinceTick;
                    if ((f & PropFlags.Burning) != 0)
                    {
                        float prog = Math.Clamp(1f - (p.BurnEnd - cur.Tick - _natSinceTick * 10f) / Rts.Sim.World.PropSystem.BurnTicks, 0f, 1f);
                        data.Y = MathF.Min(1f, prog * 6f) * (1f - SmoothStep(0.7f, 1f, prog));
                        data.Z = prog;
                    }
                    else if ((f & PropFlags.Burnt) != 0)
                    {
                        data.Z = 1f;
                        data.Y = age < 15f ? 0.22f * (1f - age / 15f) : 0f;
                    }
                    if ((f & PropFlags.Fallen) != 0)
                    {
                        // (E4) The fall runs from FallTick (StateTick moves with every flag change): a fallen tree
                        // that later catches fire or burns out keeps its pose.
                        float fallAge = (cur.Tick - p.FallTick) * 0.1f + _natSinceTick;
                        bool fresh = p.FallTick > 0 && fallAge < TreeFallSeconds;
                        float t = fresh ? fallAge / TreeFallSeconds : 1f;
                        float ang = (MathF.PI * 0.5f - 0.06f) * t * t;
                        var dir = new Vector3(MathF.Cos(p.FallHeading), 0, MathF.Sin(p.FallHeading));
                        var axis = new Vector3(dir.Z, 0, -dir.X);
                        m = Matrix4x4.CreateScale(s) * Matrix4x4.CreateRotationY(p.Heading)
                            * Matrix4x4.CreateFromAxisAngle(axis, ang)
                            * Matrix4x4.CreateTranslation(p.Pos.X, p.Pos.Y - 0.1f * t * s, p.Pos.Z);
                        data.W = 1f - t;
                    }
                    else m = YawScale(p.Heading, s, s, p.Pos);
                    if (fire && data.Y > 0.15f) // (V7) a burning tree lights its surroundings (flicker per tree)
                        Lights.AddFrame(Vector3.Transform(new Vector3(0, _natHeight[mi] * 0.5f, 0), m), 5f + 3f * s,
                            new Vector3(1.4f, 0.6f, 0.18f) * (data.Y * (0.8f + 0.2f * MathF.Sin(Atmosphere.Time * 13f + p.Id))));
                    if (fire && data.Y > 0.15f && fireBudget > 0 && ((p.Id + _fireRound) & 1) == 0)
                    {
                        fireBudget--;
                        var crown = Vector3.Transform(new Vector3(0, _natHeight[mi] * 0.6f, 0), m);
                        _ps!.Fireball(crown + new Vector3((rnd - 0.5f) * 0.5f * s, 0, (Hash(p.Id, 9) - 0.5f) * 0.5f * s), 0.42f * s * data.Y + 0.15f, 0.55f);
                        if (((p.Id + _fireRound) & 3) == 0)
                            _ps.Smoke(crown + new Vector3(0, 0.6f * s, 0), 0.5f * s, 3.2f, new Vector4(0.12f, 0.11f, 0.1f, 0.4f), new Vector3(0.3f, 1.4f, 0.1f), 3f);
                    }
                }
                bool near = Vector3.DistanceSquared(cam, p.Pos) < far2;
                (near ? _natNear! : _natFar!)[mi].Add(m, data);
            }
        }
        if (DrawnNature == 0) return;

        var sp = _natShader ??= new ShaderProgram(NatureVs, NatureFs);
        sp.Use();
        sp.SetMatrix("viewProj", fv.ViewProjGl);
        Atmosphere.Apply(sp, fv);
        sp.Set("fade", fade);
        var look = NatureLook.For(_natBiome); // (8b-3)
        sp.Set("mossCol", look.Moss); sp.Set("mossAmt", look.MossAmount); sp.Set("rockGlow", look.RockGlow);
        ShadowMap.Bind(sp);
        FogRenderer.Bind(sp);
        sp.Use();
        for (int i = 0; i < 8; i++) { _natNear![i].Draw(); _natFar![i].Draw(); }
        Rlgl.DisableShader();
    }

    private static float SmoothStep(float e0, float e1, float x)
    {
        float t = Math.Clamp((x - e0) / (e1 - e0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    /// <summary>Scale (xz = s, y = sy) × RotationY(yaw) × Translation, written out (most props each frame).</summary>
    private static Matrix4x4 YawScale(float yaw, float s, float sy, Vector3 t)
    {
        float c = MathF.Cos(yaw), n = MathF.Sin(yaw);
        return new Matrix4x4(s * c, 0, -s * n, 0, 0, sy, 0, 0, s * n, 0, s * c, 0, t.X, t.Y, t.Z, 1);
    }

    // ------------------------------------------------------------------ meshes

    // Vertex alpha = material: 255 foliage, 128 bark, 0 rock.
    private static Colour Leaf(byte r, byte g, byte b) => new(r, g, b, (byte)255);
    private static Colour Bark(byte r, byte g, byte b) => new(r, g, b, (byte)128);
    private static Colour Stone(byte r, byte g, byte b) => new(r, g, b, (byte)0);

    private void EnsureNatureMeshes()
    {
        if (_natNear != null && _natBiome == NatureBiome) return;
        DisposeNature();
        _natBiome = NatureBiome; // (8b-3) PropRenderer.Biome.cs
        var look = NatureLook.For(_natBiome);
        _natNear = new InstancedMesh[8];
        _natFar = new InstancedMesh[8];
        for (int v = 0; v < 4; v++)
        {
            Take(v, BuildBiomeTree(_natBiome, v, false), BuildBiomeTree(_natBiome, v, true));
            Take(4 + v, BuildRock(v, false, look), BuildRock(v, true, look));
        }

        void Take(int mesh, (MeshData Data, float Height) near, (MeshData Data, float) far)
        {
            (_natNear[mesh], _natHeight[mesh]) = (new InstancedMesh(near.Data), near.Height);
            _natFar[mesh] = new InstancedMesh(far.Data);
        }
    }

    private static (MeshData, float) BuildTree(int v, bool far)
    {
        var b = new MeshBuilder();
        var bark = Bark(92, 70, 50);
        if (v < 2)
        {
            // Conifer: trunk + stacked cones (variant 1 narrower, bluer).
            var leaf = v == 0 ? Leaf(52, 92, 50) : Leaf(48, 86, 70);
            float w = v == 0 ? 1f : 0.82f;
            b.Cylinder(Vector3.Zero, Axis.Y, 0.9f, 0.11f, 0.07f, far ? 4 : 6, bark);
            if (far) b.Cylinder(new Vector3(0, 0.45f, 0), Axis.Y, 2.35f, 0.68f * w, 0.02f, 5, leaf, leaf);
            else
                for (int i = 0; i < 3; i++)
                    b.Cylinder(new Vector3(0, 0.5f + i * 0.62f, 0), Axis.Y, 1.0f, (0.74f - i * 0.17f) * w, 0.03f, 8, leaf, Leaf(40, 70, 40), phase: i * 0.4f);
        }
        else
        {
            // Broadleaf: trunk + clustered crowns (variant 3 olive / autumn).
            var leaf = v == 2 ? Leaf(70, 108, 48) : Leaf(98, 104, 50);
            b.Cylinder(Vector3.Zero, Axis.Y, 1.1f, 0.13f, 0.08f, far ? 4 : 6, bark);
            if (far) b.Sphere(new Vector3(0, 1.45f, 0), new Vector3(0.78f, 0.66f, 0.78f), 3, 5, leaf);
            else
            {
                b.Sphere(new Vector3(0, 1.55f, 0), new Vector3(0.68f, 0.58f, 0.68f), 4, 7, leaf);
                b.Sphere(new Vector3(0.34f, 1.25f, 0.12f), new Vector3(0.46f, 0.42f, 0.46f), 3, 6, leaf);
                b.Sphere(new Vector3(-0.28f, 1.3f, -0.22f), new Vector3(0.48f, 0.42f, 0.48f), 3, 6, leaf);
            }
        }
        var (_, maxY, _) = b.Bounds();
        return (b.Build(), maxY);
    }

    internal static (MeshData, float) BuildRock(int v, bool far, NatureLook look)
    {
        var b = new MeshBuilder();
        var col = look.Rocks[v & 3]; // (8b-3) Temperate = Stone(118,112,104), (104,100,96), (128,118,100), (96,92,88)
        int sd = look.RockSidesDelta;
        uint seed = 977u + (uint)v * 131u;
        float R() { seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5; return (seed & 0xFFFF) / 65536f; }
        int chunks = far ? 1 : 2 + v % 2;
        for (int i = 0; i < chunks; i++)
        {
            float sz = i == 0 ? 1f : 0.45f + R() * 0.25f;
            float ang = R() * MathF.Tau, d = i == 0 ? 0 : 0.6f + R() * 0.3f;
            var xf = Matrix4x4.CreateRotationX((R() - 0.5f) * 0.6f) * Matrix4x4.CreateRotationY(R() * MathF.Tau)
                     * Matrix4x4.CreateTranslation(MathF.Cos(ang) * d, 0, MathF.Sin(ang) * d);
            var radii = new Vector3(0.95f * sz, (0.5f + 0.25f * (v & 1)) * sz * look.RockHeight, (0.7f + 0.2f * R()) * sz);
            if (far) b.Sphere(new Vector3(0, 0.1f, 0), radii, 2, 5, col, xf);
            else b.Sphere(new Vector3(0, 0.1f * sz, 0), radii, 3 + Math.Min(sd, 0), 6 + (i & 1) + sd, col, xf);
        }
        var (_, maxY, _) = b.Bounds();
        return (b.Build(), maxY);
    }

    private void DisposeNature()
    {
        if (_natNear == null) return;
        for (int i = 0; i < 8; i++) { _natNear[i].Dispose(); _natFar![i].Dispose(); }
        _natNear = _natFar = null;
    }

    // ------------------------------------------------------------------ shader

    // instData: x = per-prop random, y = fire glow 0..1, z = charring 0..1, w = sway (standing trees).
    private const string NatureVs = """
        #version 330
        in vec3 vertexPosition;
        in vec3 vertexNormal;
        in vec4 vertexColor;
        layout(location = 10) in mat4 instTransform;
        layout(location = 14) in vec4 instData;
        uniform mat4 viewProj;
        uniform float time;
        out vec3 vWorld;
        out vec3 vNormal;
        out vec4 vColor;
        out vec4 vInst;
        out float vLocalY;
        void main() {
            vec4 wp = instTransform * vec4(vertexPosition, 1.0);
            if (vertexColor.a > 0.75 && instData.w > 0.0) {
                float ph = time * 1.4 + wp.x * 0.31 + wp.z * 0.23 + instData.x * 6.0;
                wp.xz += vec2(sin(ph), cos(ph * 0.8)) * 0.035 * vertexPosition.y * instData.w;
            }
            vWorld = wp.xyz;
            vNormal = mat3(instTransform) * vertexNormal;
            vColor = vertexColor;
            vInst = instData;
            vLocalY = vertexPosition.y;
            gl_Position = viewProj * wp;
        }
        """;

    private static readonly string NatureFs = "#version 330\n" + Shaders.CommonFs + Shaders.ShadowFs + Shaders.FogOfWarFs + Shaders.LightsFs + """
        in vec3 vWorld;
        in vec3 vNormal;
        in vec4 vColor;
        in vec4 vInst;
        in float vLocalY;
        uniform float fade;
        uniform vec3 mossCol;  // (8b-3) biome top tint of rocks (moss, sand dust, snow, ash)
        uniform float mossAmt;
        uniform vec3 rockGlow; // (8b-3) emissive rock cracks (lava)
        out vec4 finalColor;
        void main() {
            if (fade < 0.999 && bayer4(gl_FragCoord.xy) >= fade) discard;
            float m = vColor.a;
            bool leaf = m > 0.75, rock = m < 0.25;
            float charred = vInst.z;
            vec2 q = vWorld.xz * 2.1 + vec2(vWorld.y * 1.7) + vec2(vInst.x * 37.0);
            float nz = fbm(q);
            // Burnt crowns lose most of their foliage.
            if (leaf && charred > 0.35 && nz < (charred - 0.35) * 1.2) discard;
            vec3 n = normalize(vNormal);
            vec3 base = vColor.rgb;
            if (leaf) base *= 0.82 + 0.36 * vInst.x + (nz - 0.5) * 0.35;
            else if (rock) {
                base *= 0.85 + 0.3 * nz;
                base = mix(base, mossCol, smoothstep(0.55, 0.9, n.y) * smoothstep(0.45, 0.7, fbm(q * 1.7 + 3.0)) * mossAmt);
            }
            base = mix(base, vec3(0.045, 0.04, 0.035), charred * (leaf ? 0.92 : 0.8));
            vec3 V = normalize(camPos - vWorld);
            float ndl = dot(n, sunDir);
            float diff = leaf ? max(ndl * 0.6 + 0.4, 0.0) : max(ndl, 0.0);
            float sh = shadowFactor(vWorld, n);
            vec3 amb = mix(groundAmb, skyAmb, n.y * 0.5 + 0.5);
            float ao = leaf ? 0.7 + 0.3 * clamp(vLocalY / 2.4, 0.0, 1.0) : 1.0;
            vec3 c = base * (amb * 0.9 * ao + sunColor * diff * mix(0.35, 1.0, sh));
            c += base * dynLights(vWorld, n); // (V7) dynamic lights
            if (rock) {
                vec3 H = normalize(sunDir + V);
                c += sunColor * pow(max(dot(n, H), 0.0), 18.0) * 0.06 * sh;
                c += rockGlow * smoothstep(0.86, 0.97, 1.0 - abs(fbm(q * 0.9 + 11.0) * 2.0 - 1.0)) * (1.0 - charred) * 1.4; // (8b-3)
            }
            float glow = vInst.y;
            if (glow > 0.001) {
                float flick = 0.65 + 0.35 * sin(time * 9.0 + vWorld.x * 2.7 + vWorld.z * 3.1 + nz * 6.0);
                float hot = leaf ? smoothstep(0.35, 0.75, nz) : smoothstep(0.6, 0.9, nz);
                c += vec3(1.0, 0.38, 0.08) * hot * glow * flick * 1.8;
            }
            c = applyFogOfWar(c, vWorld.xz);
            c = applyFog(c, vWorld);
            finalColor = vec4(c, 1.0);
        }
        """;
}
