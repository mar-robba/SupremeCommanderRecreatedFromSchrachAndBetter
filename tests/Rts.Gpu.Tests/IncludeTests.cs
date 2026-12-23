using System.Numerics;
using System.Runtime.InteropServices;
using Rts.Client.Rendering;
using Rts.Client.ShaderData;
using Rts.GpuLab.Samples;

namespace Rts.Gpu.Tests;

/// <summary>
/// The common includes of src/Rts.Client/Shaders against their C# rule, or against values worked out by hand from the
/// OpenGL shaders they come from: a compute shader calls them on the processor-only driver and its buffer is read back.
/// </summary>
public class IncludeTests
{
    [StructLayout(LayoutKind.Sequential)]
    record struct CheckRowsParameters(Vector4 Corner, ulong View, ulong Before, ulong Now, ulong Poses, ulong Points);

    /// <summary>Runs a compute shader once per element. The first inputs are read, the outputs written; <paramref name="first"/> makes a target it reads.</summary>
    static byte[][] Compute<T>(GpuDevice device, string shader, int count, byte[][] inputs, int[] outputs, Func<ulong[], GpuCommands, T> parameters, TextureHandle? reads = null, Action<GpuCommands>? first = null) where T : unmanaged
    {
        PipelineHandle pipeline = device.CreatePipeline(new GpuPipeline(shader) { Compute = Sample.Shader(shader) });
        BufferHandle[] buffers = [.. inputs.Select(b => b.Length).Concat(outputs).Select((bytes, i) => device.CreateBuffer("test", "buffer " + i, bytes))];
        for (int i = 0; i < inputs.Length; i++) device.Upload<byte>(buffers[i], 0, inputs[i]);
        GpuCommands commands = device.BeginFrame();
        first?.Invoke(commands);
        GpuPass pass = commands.Pass(shader);
        if (reads is { } target) pass = pass.Reads(target);
        for (int i = 0; i < buffers.Length; i++) pass = i < inputs.Length ? pass.Reads(buffers[i]) : pass.Writes(buffers[i]);
        pass.Begin();
        commands.SetPipeline(pipeline);
        commands.Push(parameters([.. buffers.Select(commands.AddressOf)], commands));
        commands.Dispatch(count);
        commands.EndPass();
        device.EndFrame();
        byte[][] made = [.. buffers.Skip(inputs.Length).Select(device.Read)];
        foreach (BufferHandle buffer in buffers) device.Destroy(buffer);
        device.Destroy(pipeline);
        return made;
    }

    static byte[] Bytes<T>(params T[] values) where T : unmanaged => MemoryMarshal.AsBytes(values.AsSpan()).ToArray();

    static (UnitRow[] Poses, Vector4[] OnScreen) Between(GpuDevice device, View view, UnitRow[] before, UnitRow[] now, Vector3 corner)
    {
        byte[][] made = Compute(device, "check-rows.comp", now.Length, [Bytes(view), Bytes(before), Bytes(now)], [now.Length * 64, now.Length * 16],
            (a, _) => new CheckRowsParameters(new(corner, 0), a[0], a[1], a[2], a[3], a[4]));
        return (MemoryMarshal.Cast<byte, UnitRow>(made[0]).ToArray(), MemoryMarshal.Cast<byte, Vector4>(made[1]).ToArray());
    }

    static float[] Numbers(in UnitRow r) => [r.Position.X, r.Position.Y, r.Position.Z, r.Scale, r.Rotation.X, r.Rotation.Y, r.Rotation.Z, r.Rotation.W, r.TurretYaw, r.TurretPitch, r.Damage, r.Built];

    [Fact]
    public void ARowBetweenTwoTicksIsTheSameInCSharpAndInTheShader() => CpuDevice.Run(device =>
    {
        Assert.Equal(64, Marshal.SizeOf<UnitRow>());
        var random = new Random(7); // a test of the client, not the sim
        float Next(float size) => (random.NextSingle() * 2 - 1) * size;
        var before = new UnitRow[64];
        var now = new UnitRow[64];
        for (int i = 0; i < now.Length; i++)
        {
            UnitRow row = new()
            {
                Position = new(1000 + Next(50), Next(20), 2000 + Next(50)), Scale = 1 + Next(0.5f), Rotation = Quaternion.CreateFromYawPitchRoll(Next(9), Next(1), Next(1)),
                TurretYaw = 3.1f + Next(20), TurretPitch = Next(1), Damage = random.NextSingle(), Built = random.NextSingle(), ModelAndArmy = (uint)i | 3 << 16, Bones = 5, Tint = 0xff8040,
            };
            before[i] = row;
            row.Position += new Vector3(Next(2.5f), Next(1), Next(2.5f));
            row.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, Next(0.5f)) * row.Rotation;
            if (i % 2 == 0) row.Rotation = -row.Rotation; // the same turn written with the other sign
            row.TurretYaw += Next(0.6f); // over a whole turn for some
            row.Flags = i % 8 == 7 ? UnitRow.NoPreviousPose : 0;
            now[i] = row;
        }
        foreach (float part in (float[])[0, 0.5f, 0.83f, 1])
        {
            View view = View.Of(new(1000, 0, 2000), new(0, 60, 40), Vector3.UnitY, 0.8f, 16 / 9f, 0.1f, part);
            var (poses, _) = Between(device, view, before, now, Vector3.Zero);
            for (int i = 0; i < now.Length; i++)
            {
                UnitRow rule = UnitRow.Between(view, before[i], now[i]);
                float[] expected = Numbers(rule), made = Numbers(poses[i]);
                // Roundings may fall otherwise (a multiply-add in one step): 4 steps of float32 at the size of what enters.
                for (int k = 0; k < expected.Length; k++)
                    Assert.True(MathF.Abs(expected[k] - made[k]) <= 4 * 1.2e-7f * (k < 3 ? 80 : MathF.Max(1, MathF.Abs(expected[k]))), $"part {part}, row {i}, number {k}: {expected[k]} in C#, {made[k]} in the shader");
                Assert.Equal((rule.ModelAndArmy, rule.Flags, rule.Bones, rule.Tint), (poses[i].ModelAndArmy, poses[i].Flags, poses[i].Bones, poses[i].Tint));
                UnitRow end = part == 0 && i % 8 != 7 ? before[i] : now[i];
                if (part is 0 or 1 || i % 8 == 7)
                {
                    Assert.Equal(view.FromCamera(end.Position), poses[i].Position);
                    Assert.Equal(end.TurretYaw, poses[i].TurretYaw);
                    Assert.True(MathF.Abs(Quaternion.Dot(end.Rotation, poses[i].Rotation)) > 0.999999f);
                }
                else if (part == 0.5f) // half of the turn, on the short way
                    Assert.True(MathF.Abs(Quaternion.Dot(before[i].Rotation, poses[i].Rotation)) >= MathF.Abs(Quaternion.Dot(before[i].Rotation, now[i].Rotation)) - 1e-6f);
            }
        }
    });

    /// <summary>The far corner of an 81 km map at the closest zoom, where absolute positions make the vertices tremble by pixels.</summary>
    [Fact]
    public void TheFarCornerOfALargeMapDoesNotTremble() => CpuDevice.Run(device =>
    {
        const int width = 1920, height = 1080;
        var before = new UnitRow[256];
        var now = new UnitRow[256];
        for (int i = 0; i < now.Length; i++)
        {
            before[i] = new UnitRow { Position = new(4090.1f + i * 0.0007f, 20.3f, 4091.7f), Scale = 0.02f, Rotation = Quaternion.CreateFromYawPitchRoll(i, 0.1f, 0) };
            now[i] = before[i] with { Position = before[i].Position + new Vector3(0.013f, 0.001f, 0.02f) };
        }
        View view = View.Of(new(4090.2f, 20.3f, 4091.7f), new(0.07f, 0.15f, 0.11f), Vector3.UnitY, 0.8f, width / (float)height, 0.01f, 0.37f);
        var corner = new Vector3(1.3f, 0.4f, -0.7f);
        var (_, onScreen) = Between(device, view, before, now, corner);
        double worst = 0, worstAbsolute = 0;
        for (int i = 0; i < now.Length; i++)
        {
            UnitRow a = before[i], b = now[i];
            Vector3 turned = Vector3.Transform(corner * a.Scale, a.Rotation);
            double At(int axis) => (a.Position[axis] * (1 - (double)view.Part) + b.Position[axis] * (double)view.Part) - view.Focus[axis] - view.Offset[axis] + turned[axis];
            var (x, y) = Pixels(view.ToScreen, At(0), At(1), At(2));
            var (sx, sy) = (onScreen[i].X / (double)onScreen[i].W * width / 2, onScreen[i].Y / (double)onScreen[i].W * height / 2);
            worst = Math.Max(worst, Math.Max(Math.Abs(sx - x), Math.Abs(sy - y)));
            Vector3 absolute = Vector3.Lerp(a.Position, b.Position, view.Part) + turned - (view.Focus + view.Offset);
            var (ax, ay) = Pixels(view.ToScreen, absolute.X, absolute.Y, absolute.Z);
            worstAbsolute = Math.Max(worstAbsolute, Math.Max(Math.Abs(ax - x), Math.Abs(ay - y)));
        }
        Assert.True(worst < 0.01, $"{worst} pixels");
        Assert.True(worstAbsolute > 0.5, $"the way of today's shaders is only {worstAbsolute} pixels off: this test proves nothing");

        static (double, double) Pixels(Matrix4x4 m, double x, double y, double z)
        {
            double w = x * m.M14 + y * m.M24 + z * m.M34 + m.M44;
            return ((x * m.M11 + y * m.M21 + z * m.M31 + m.M41) / w * width / 2, (x * m.M12 + y * m.M22 + z * m.M32 + m.M42) / w * height / 2);
        }
    });

    record struct LitPoint(Vector4 Place, Vector4 Normal, Vector4 Color);
    record struct LitResult(Vector4 ShadowAndVisibility, Vector4 Dull, Vector4 Gloss, Vector4 Haze, Vector4 FogOfWar, Vector4 LightsOn, Vector4 LightsIn);
    record struct ShadowNumbers(uint Map, uint Sampler);
    record struct CheckLightParameters(ulong Sun, ulong Fog, ulong Lights, ulong Points, ulong Results, ShadowNumbers ShadowMap);

    static LitResult[] Light(GpuDevice device, Sun sun, Fog fog, Lights lights, LitPoint[] points, TextureHandle? shadow = null, SamplerHandle sampler = default, Action<GpuCommands>? first = null) =>
        MemoryMarshal.Cast<byte, LitResult>(Compute(device, "check-light.comp", points.Length, [Bytes(sun), Bytes(fog), Bytes(lights), Bytes(points)], [points.Length * Marshal.SizeOf<LitResult>()],
            (a, commands) => new CheckLightParameters(a[0], a[1], a[2], a[3], a[4], shadow is { } map ? new(commands.NumberOf(map), device.NumberOf(sampler)) : default), shadow, first)[0]).ToArray();

    static LitPoint Point(float x, float y, float z, Vector3 normal, Vector3 color, float rough = 0.5f) => new(new(x, y, z, 1), new(normal, rough), new(color, 1));

    static void Near(Vector3 expected, Vector4 made, string what) => Assert.True(Vector3.Distance(expected, made.AsVector3()) <= 2e-5f * MathF.Max(1, expected.Length()), $"{what}: {expected} by the rule, {made} in the shader");

    static float Smooth(float from, float to, float x) => Math.Clamp((x - from) / (to - from), 0, 1) is var t ? t * t * (3 - 2 * t) : 0;

    /// <summary>The expected values follow the text of Shaders.Common.cs, Shaders.Lit.cs and Shaders.Units.cs, line by line.</summary>
    [Fact]
    public void SunHazeAndFogOfWarAreThoseOfTheOpenGlShaders() => CpuDevice.Run(device =>
    {
        const int side = 4;
        byte[] Grid(Func<int, int> value) => [.. Enumerable.Range(0, side * side).SelectMany(i => (byte[])[(byte)value(i), 0, 0, 255])];
        byte[] older = Grid(i => i * 16), newer = Grid(i => 255 - i * 9);
        TextureHandle Texture(string name, byte[] pixels)
        {
            TextureHandle made = device.CreateTexture("test", name, side, side, GpuFormat.Rgba8, GpuTextureUse.Sampled);
            device.UploadTexture(made, pixels);
            return made;
        }
        TextureHandle before = Texture("before", older), now = Texture("now", newer);
        SamplerHandle nearest = device.CreateSampler("nearest", linear: false, repeat: false);
        var sun = new Sun { Direction = new(Vector3.Normalize(new(0.5f, 0.7f, 0.3f)), 0), Color = new(1.05f, 0.98f, 0.88f, 0) };
        for (int i = 0; i < 9; i++) sun.Sky[i] = new(0.5f - i * 0.04f, 0.4f + i * 0.03f, 0.1f * (i % 3), 0);
        var fog = new Fog { HazeColor = new(0.63f, 0.71f, 0.79f), HazeFrom = 20, HazeTo = 90, Part = 0.3f, GridsPerUnit = new(1 / 80f, 1 / 40f), Before = device.NumberOf(before), Now = device.NumberOf(now), Smoothing = device.NumberOf(nearest) };
        LitPoint[] points = [.. Enumerable.Range(0, 48).Select(i => Point(10 + i % 4 * 20, -5 - i, 5 + i / 4 % 4 * 10, Vector3.Normalize(new(MathF.Sin(i), 1, MathF.Cos(i * 2))), new(0.2f + i * 0.01f, 0.5f, 0.7f - i * 0.01f), 0.1f + i * 0.015f))];
        LitResult[] made = Light(device, sun, fog, default, points), clear = Light(device, sun, fog with { Before = 0 }, default, points);
        var bands = new HashSet<int>();
        for (int i = 0; i < points.Length; i++)
        {
            Vector3 place = points[i].Place.AsVector3(), n = points[i].Normal.AsVector3(), c = points[i].Color.AsVector3(), l = sun.Direction.AsVector3(), light = sun.Color.AsVector3();
            Vector3 B(int k) => sun.Sky[k].AsVector3();
            Vector3 sky = B(0) * 0.282095f + 0.488603f * (B(1) * n.Y + B(2) * n.Z + B(3) * n.X) + 1.092548f * (B(4) * (n.X * n.Y) + B(5) * (n.Y * n.Z) + B(7) * (n.X * n.Z))
                + B(6) * (0.315392f * (3 * n.Z * n.Z - 1)) + B(8) * (0.546274f * (n.X * n.X - n.Y * n.Y));
            float ndl = MathF.Max(Vector3.Dot(n, l), 0);
            Near(Vector3.Max(sky, Vector3.Zero) * 0.95f + light * ndl * 0.95f, made[i].Dull, $"point {i}, sun and sky");

            Vector3 eye = Vector3.Normalize(-place), h = Vector3.Normalize(l + eye);
            float rough = points[i].Normal.W, ndv = MathF.Max(Vector3.Dot(n, eye), 1e-3f), ndh = MathF.Max(Vector3.Dot(n, h), 0), vdh = MathF.Max(Vector3.Dot(eye, h), 0);
            float a = MathF.Max(rough * rough, 0.002f), a2 = a * a, d = ndh * ndh * (a2 - 1) + 1, k = (rough + 1) * (rough + 1) * 0.125f;
            float lobe = a2 / (3.14159265f * d * d) * (1 / ((ndl * (1 - k) + k) * (ndv * (1 - k) + k))) * 0.25f * ndl;
            Near(lobe * (c + (Vector3.One - c) * MathF.Pow(1 - vdh, 5)) * light, made[i].Gloss, $"point {i}, gloss");

            Near(Vector3.Lerp(c, fog.HazeColor, Smooth(20, 90, place.Length()) * 0.92f), made[i].Haze, $"point {i}, haze");

            int x = i % 4, z = i / 4 % 4;
            float Seen(int dx, int dz) => (Math.Clamp(z + dz, 0, 3) * 4 + Math.Clamp(x + dx, 0, 3)) * 4 is var at ? (older[at] * 0.7f + newer[at] * 0.3f) / 255 : 0;
            float v = Seen(0, 0) * 0.4f + (Seen(1, 1) + Seen(-1, -1) + Seen(1, -1) + Seen(-1, 1)) * 0.15f;
            Assert.Equal(v, made[i].ShadowAndVisibility.Y, 5);
            float gray = Vector3.Dot(c, new(0.299f, 0.587f, 0.114f));
            Vector3 dim = Vector3.Lerp(new(gray), c, 0.4f) * 0.5f + new Vector3(0, 0.006f, 0.018f), dark = new Vector3(gray) * 0.2f + new Vector3(0.014f, 0.018f, 0.03f);
            Near(Vector3.Lerp(Vector3.Lerp(dark, dim, Smooth(0.04f, 0.5f, v)), c, Smooth(0.52f, 0.98f, v)), made[i].FogOfWar, $"point {i}, fog of war");
            bands.Add(v < 0.5f ? 0 : 1);
            Assert.Equal((1, c), (clear[i].ShadowAndVisibility.Y, clear[i].FogOfWar.AsVector3()));
        }
        Assert.Equal(2, bands.Count); // unexplored to explored, explored to seen: both formulas were used

        // The plain sky of two colors is today's mix(ground, sky, n.y * 0.5 + 0.5).
        var plain = new Sun { Direction = Vector4.UnitX, Sky = SkyBands.Hemisphere(new(0.40f, 0.46f, 0.56f), new(0.26f, 0.24f, 0.21f)) };
        LitResult[] hemisphere = Light(device, plain, fog, default, [Point(0, -1, 0, Vector3.UnitY, Vector3.One), Point(0, -1, 0, -Vector3.UnitY, Vector3.One), Point(0, -1, 0, Vector3.UnitZ, Vector3.One)]);
        Near(new Vector3(0.40f, 0.46f, 0.56f) * 0.95f, hemisphere[0].Dull, "from above");
        Near(new Vector3(0.26f, 0.24f, 0.21f) * 0.95f, hemisphere[1].Dull, "from below");
        Near(new Vector3(0.33f, 0.35f, 0.385f) * 0.95f, hemisphere[2].Dull, "from the side");
        device.Destroy(before);
        device.Destroy(now);
        device.Destroy(nearest);
    });

    /// <summary>A shadow map whose left half is covered at depth 0.5; the matrix leaves places as they are.</summary>
    [Fact]
    public void TheShadowMapIsReadFiveTimesWithItsTolerance() => CpuDevice.Run(device =>
    {
        TextureHandle map = device.CreateTexture("test", "shadow map", 64, 64, GpuFormat.Depth32, GpuTextureUse.DepthTarget | GpuTextureUse.Sampled);
        SamplerHandle comparing = device.CreateSampler("shadow", linear: false, repeat: false, compare: true);
        PipelineHandle cast = device.CreatePipeline(new GpuPipeline("cast") { Vertex = Sample.Shader("check-depth.vert"), Depth = true });
        const float texel = 2 / 64f;
        (float X, float Z, float Lit)[] cases =
        [
            (-0.5f, 0.7f, 1), (-0.5f, 0.3f, 0), (0.5f, 0.3f, 1), // over what casts, under it, beside it
            (-0.5f, 0.4986f, 1), (-0.5f, 0.4984f, 0),            // the tolerance: 0.03 map units and half a texel of 0.01, of a depth of 23.333
            (-0.925f, 0.3f, 0.15625f), (-0.95f, 0.3f, 0.5f),     // the shade fades over the last tenth of the map
            (-1.5f * texel, 0.3f, 0), (-0.5f * texel, 0.3f, 0.2f), (0.5f * texel, 0.3f, 0.8f), (1.5f * texel, 0.3f, 1), // over the edge
            (-1.2f, 0.3f, 1), (-0.5f, 0, 1), (-0.5f, -0.1f, 1),  // outside the map, behind it
        ];
        var points = cases.Select(c => Point(c.X, 0, c.Z, Vector3.UnitY, Vector3.One)).ToArray();
        var sun = new Sun { ToShadow = Matrix4x4.Identity, Direction = new(0, 1, 0, 0.01f), Color = new(1, 1, 1, 0.0015f / 0.035f) };
        LitResult[] made = Light(device, sun, default, default, points, map, comparing, commands =>
        {
            commands.Pass("cast").Depth(map).Begin();
            commands.SetPipeline(cast);
            commands.Draw(6);
            commands.EndPass();
        });
        for (int i = 0; i < cases.Length; i++)
        {
            Assert.True(MathF.Abs(cases[i].Lit - made[i].ShadowAndVisibility.X) < 1e-5f, $"{cases[i]}: {made[i].ShadowAndVisibility.X}");
            Near(new Vector3(0.3f + 0.65f * cases[i].Lit), made[i].Dull, $"{cases[i]}");
        }
        Assert.Equal(1, Light(device, sun, default, default, [points[1]])[0].ShadowAndVisibility.X); // no shadow map
        // The normal moves the place by 0.02 and 1.5 texels, here 0.065: from under the middle, along x, out of the shade.
        Assert.Equal(1, Light(device, sun with { Direction = new(0, 1, 0, 0.03f) }, default, default, [Point(-0.01f, 0, 0.3f, Vector3.UnitX, Vector3.One)], map, comparing, commands =>
        {
            commands.Pass("kept").Depth(map, clear: false).Begin();
            commands.EndPass();
        })[0].ShadowAndVisibility.X);
        device.Destroy(cast);
        device.Destroy(comparing);
        device.Destroy(map);
    });

    [Fact]
    public void PointLightsAreThoseOfTheLightGrid() => CpuDevice.Run(device =>
    {
        Assert.Equal((LightGrid.MaxLights, LightGrid.Cells, LightGrid.PerCell), (Lights.MaxLights, Lights.CellsPerSide, Lights.PerCell));
        var random = new Random(3);
        float Next(float from, float to) => from + random.NextSingle() * (to - from);
        Vector2 min = new(100, 300), max = new(260, 380);
        var sources = Enumerable.Range(0, 200).Select(_ => new PointLight(new(Next(90, 270), Next(0, 6), Next(290, 390)), Next(4, 20), new(Next(0, 2), Next(0, 2), Next(0, 1)))).ToArray();
        var lights = new Lights { Corner = min, CellsPerUnit = new(LightGrid.Cells / (max.X - min.X), LightGrid.Cells / (max.Y - min.Y)) };
        for (int i = 0; i < sources.Length; i++) lights.Rows[i] = new(new(sources[i].Pos, sources[i].Radius), new(sources[i].Color, 0));
        int cells = LightGrid.Cells * LightGrid.Cells;
        int left = LightGrid.Bin(sources, min, max, LightGrid.Cells, LightGrid.PerCell, lights.Cells, new byte[cells], new float[cells * LightGrid.PerCell]);
        Assert.True(left > 0); // some cells are full
        LitPoint[] points = [.. Enumerable.Range(0, 256).Select(_ => Point(Next(95, 265), Next(0, 3), Next(295, 385), Vector3.Normalize(new(Next(-1, 1), Next(0, 1), Next(-1, 1))), Vector3.One))];
        LitResult[] made = Light(device, default, default, lights, points);
        int lit = 0, outside = 0;
        for (int i = 0; i < points.Length; i++)
        {
            Vector3 place = points[i].Place.AsVector3();
            Vector2 at = (new Vector2(place.X, place.Z) - min) * lights.CellsPerUnit;
            bool inside = at.X >= 0 && at.Y >= 0 && at.X < LightGrid.Cells && at.Y < LightGrid.Cells;
            int cell = inside ? (int)at.Y * LightGrid.Cells + (int)at.X : 0;
            float sum = inside ? LightGrid.LightAt(place, cell, sources, lights.Cells, LightGrid.PerCell) : 0;
            Assert.Equal(sum, Vector3.Dot(made[i].LightsIn.AsVector3(), new(0.3f, 0.59f, 0.11f)), 3);
            Vector3 facing = Vector3.Zero;
            for (int k = 0; inside && k < LightGrid.PerCell && lights.Cells[cell * LightGrid.PerCell + k] is >= 0 and var index; k++)
            {
                PointLight light = sources[(int)index];
                Vector3 d = light.Pos - place;
                facing += light.Color * (LightGrid.Falloff(d.LengthSquared(), light.Radius) * Math.Clamp(Vector3.Dot(points[i].Normal.AsVector3(), Vector3.Normalize(d)) * 0.7f + 0.3f, 0, 1));
            }
            Assert.True(Vector3.Distance(facing, made[i].LightsOn.AsVector3()) < 1e-3f, $"point {i}: {facing} by the rule, {made[i].LightsOn} in the shader");
            if (sum > 0.1f) lit++;
            if (!inside) outside++;
        }
        Assert.True(lit > 50 && outside > 5, $"{lit} points lit, {outside} outside the grid");
        Assert.All(Light(device, default, default, default, points), r => Assert.Equal(Vector4.Zero, r.LightsIn));
    }, ringBytes: 1 << 22);
}
