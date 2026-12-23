using System.Numerics;
using System.Runtime.InteropServices;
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

    /// <summary>Runs a compute shader once per element. The first inputs are read, the outputs written.</summary>
    static byte[][] Compute<T>(GpuDevice device, string shader, int count, byte[][] inputs, int[] outputs, Func<ulong[], T> parameters) where T : unmanaged
    {
        PipelineHandle pipeline = device.CreatePipeline(new GpuPipeline(shader) { Compute = Sample.Shader(shader) });
        BufferHandle[] buffers = [.. inputs.Select(b => b.Length).Concat(outputs).Select((bytes, i) => device.CreateBuffer("test", "buffer " + i, bytes))];
        for (int i = 0; i < inputs.Length; i++) device.Upload<byte>(buffers[i], 0, inputs[i]);
        GpuCommands commands = device.BeginFrame();
        GpuPass pass = commands.Pass(shader);
        for (int i = 0; i < buffers.Length; i++) pass = i < inputs.Length ? pass.Reads(buffers[i]) : pass.Writes(buffers[i]);
        pass.Begin();
        commands.SetPipeline(pipeline);
        commands.Push(parameters([.. buffers.Select(commands.AddressOf)]));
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
            a => new CheckRowsParameters(new(corner, 0), a[0], a[1], a[2], a[3], a[4]));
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
}
