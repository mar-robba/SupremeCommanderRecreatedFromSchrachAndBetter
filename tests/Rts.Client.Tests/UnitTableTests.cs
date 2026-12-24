using System.Numerics;
using System.Runtime.InteropServices;
using Rts.Client.Rendering;
using Rts.Client.ShaderData;
using Rts.Gpu;
using Rts.Gpu.Tests;

namespace Rts.Client.Tests;

/// <summary>(R4) The tables units are drawn from: C# and shader agree on their form, and the shader places a corner where the
/// processor's rules (<see cref="PoseRules"/>: picking, effects, today's renderer) say.</summary>
public class UnitTableTests
{
    [StructLayout(LayoutKind.Sequential)]
    record struct CheckedCorner(Vector4 Place, Vector4 Normal, Vector4 OnBone, Vector4 Skin);

    [StructLayout(LayoutKind.Sequential)]
    internal record struct CheckUnitsParameters(ulong View, ulong Before, ulong Now, ulong OfFrame, ulong Models, ulong Vertices, ulong Skins, ulong Bones, ulong Entries, ulong Made, float Time);

    [Fact]
    public void TheTablesAreTheirTwins()
    {
        var twins = typeof(ModelRow).Assembly.GetTypes().Where(t => t.Namespace == typeof(ModelRow).Namespace || t.DeclaringType == typeof(UnitPass) || t == typeof(PropRow) || t == typeof(WreckRow)).Concat(typeof(UnitTableTests).Assembly.GetTypes()).Where(t => t.IsValueType).ToLookup(t => t.Name);
        var wrong = new List<string>();
        var seen = new HashSet<string>();
        foreach (var (shader, structure) in SpirvStructs.Shared(typeof(UnitTableTests).Assembly).Concat(SpirvStructs.Shared(typeof(ModelRow).Assembly).Where(s => s.Shader.StartsWith("unit"))))
        {
            seen.Add(structure.Name);
            if (twins[structure.Name].ToList() is not [var twin]) wrong.Add($"{shader}: '{structure.Name}' has {twins[structure.Name].Count()} C# structs of its name");
            else wrong.AddRange(SpirvStructs.Differences(structure, twin).Select(d => $"{shader}: {d}"));
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        Assert.Superset(new HashSet<string> { "UnitRow", "BoneRow", "ModelRow", "LevelRow", "UnitVertex", "SkinVertex", "View", "CheckUnitsParameters", "UnitsParameters" }, seen);
        // The sizes of the contract: a list of structures cannot say them.
        Assert.Equal((64, 32, 256, 16, 24, 16), (Marshal.SizeOf<UnitRow>(), Marshal.SizeOf<BoneRow>(), Marshal.SizeOf<ModelRow>(), Marshal.SizeOf<LevelRow>(), Marshal.SizeOf<UnitVertex>(), Marshal.SizeOf<SkinVertex>()));
    }

    [Fact]
    public void ACornerStandsWhereTheProcessorSays() => UnitGpu.Run(device =>
    {
        const int n = 240;
        var random = new Random(5); // a test of the client, not the sim
        float Next(float size) => (random.NextSingle() * 2 - 1) * size;
        Vector3 Direction() => Vector3.Normalize(new Vector3(Next(1), Next(1), Next(1)) + new Vector3(0, 0, 0.001f));
        View view = View.Of(new(1500, 3, 2100), new(4, 30, 25), Vector3.UnitY, 0.9f, 1.6f, 0.2f, 0.37f);
        const float time = 312.7f;

        // Every kind with every use of a turret.
        var models = new ModelRow[15];
        for (int m = 0; m < models.Length; m++)
        {
            models[m] = new ModelRow { Kind = (uint)(m % 5), Turret = (uint)(m / 5), Spin = 1.3f + m * 0.1f };
            for (int p = 0; p < ModelRow.MaxPivots; p++) models[m].Pivots[p] = new Vector4(Next(2), Next(2), Next(2), 0);
        }
        static bool OfFrame(int i) => i % 8 is 7 or 2;
        static uint Part(int i) => OfFrame(i) || i % 8 == 3 ? UnitVertex.FirstMoving : 0;
        var (before, now, ofFrame) = (new UnitRow[n], new UnitRow[n], new UnitRow[n]);
        var (vertices, skins, bones, entries, normals) = (new UnitVertex[n], new SkinVertex[n], new BoneRow[n], new uint[n], new Vector3[n]);
        for (int i = 0; i < n; i++)
        {
            int model = i % models.Length;
            float heading = Next(3);
            var up = (PoseKind)(model % 5) is PoseKind.Naval or PoseKind.Structure ? Vector3.UnitY : Vector3.Normalize(new Vector3(Next(0.5f), 1, Next(0.5f)));
            before[i] = new UnitRow { Position = new(1500 + Next(60), Next(5), 2100 + Next(60)), Scale = 1, Built = i % 7 == 3 ? 0.6f : 1, Rotation = PoseRules.Rotation(heading, up), TurretYaw = Next(9), ModelAndArmy = (uint)(model | i % 7 << 16) };
            now[i] = before[i];
            now[i].Position += new Vector3(Next(2), 0, Next(2));
            now[i].Rotation = PoseRules.Rotation(heading + Next(0.5f), up);
            now[i].TurretYaw += Next(0.5f);
            now[i].Flags = i % 6 == 5 ? UnitRow.NoPreviousPose : 0;
            ofFrame[i] = now[i];
            ofFrame[i].Position += new Vector3(100, 0, 0);
            ofFrame[i].Flags |= UnitRow.Pressed(0.6f);
            if (i % 16 is 7 or 2) ofFrame[i].Bones = (uint)i | 1u << 22; // the other rows of the frame have parts and no bones: they stand as they were built
            entries[i] = (uint)i | (OfFrame(i) ? UnitEntry.FrameRow : 0);
            normals[i] = i switch { < 6 => new Vector3 { [i / 2] = i % 2 * 2 - 1 }, _ => Direction() };
            vertices[i] = new UnitVertex { Position = new(Next(3), Next(3), Next(3)), Normal = UnitVertex.PackedNormal(normals[i]), BoneAndPivot = i % 2 == 0 ? Part(i) : UnitVertex.OnTurret(i % 6, Math.Max(Part(i), UnitVertex.TurretBone)) };
            bones[i] = new BoneRow { Rotation = Quaternion.CreateFromAxisAngle(Direction(), Next(3)), Position = Direction(), Scale = 1 + Next(0.5f) };
            skins[i] = new SkinVertex { Place = SkinVertex.Halves(1.5f, -2.25f), Edges01 = SkinVertex.Halves(0.125f, 1000), Edges23 = SkinVertex.Halves(3, 1000) };
        }

        PipelineHandle pipeline = device.CreatePipeline(new GpuPipeline("check units") { Compute = UnitGpu.Shader("check-units.comp") });
        BufferHandle[] read = [UnitGpu.Filled<View>(device, "view", [view]), UnitGpu.Filled<UnitRow>(device, "before", before), UnitGpu.Filled<UnitRow>(device, "now", now), UnitGpu.Filled<UnitRow>(device, "of the frame", ofFrame),
            UnitGpu.Filled<ModelRow>(device, "models", models), UnitGpu.Filled<UnitVertex>(device, "vertices", vertices), UnitGpu.Filled<SkinVertex>(device, "skins", skins), UnitGpu.Filled<BoneRow>(device, "bones", bones), UnitGpu.Filled<uint>(device, "entries", entries)];
        BufferHandle made = device.CreateBuffer("test", "made", n * Marshal.SizeOf<CheckedCorner>());
        GpuCommands commands = device.BeginFrame();
        GpuPass pass = commands.Pass("check units").Writes(made);
        foreach (BufferHandle buffer in read) pass = pass.Reads(buffer);
        pass.Begin();
        commands.SetPipeline(pipeline);
        ulong[] at = [.. read.Select(commands.AddressOf)];
        commands.Push(new CheckUnitsParameters(at[0], at[1], at[2], at[3], at[4], at[5], at[6], at[7], at[8], commands.AddressOf(made), time));
        commands.Dispatch(n);
        commands.EndPass();
        device.EndFrame();
        CheckedCorner[] corners = MemoryMarshal.Cast<byte, CheckedCorner>(device.Read(made)).ToArray();
        foreach (BufferHandle buffer in read.Append(made)) device.Destroy(buffer);
        device.Destroy(pipeline);

        for (int i = 0; i < n; i++)
        {
            UnitRow pose = OfFrame(i) ? UnitRow.Between(view, ofFrame[i], ofFrame[i]) : UnitRow.Between(view, before[i], now[i]);
            ref ModelRow model = ref models[i % models.Length];
            var kind = (PoseKind)model.Kind;
            Vector3 ahead = Vector3.Transform(Vector3.UnitZ, pose.Rotation);
            float heading = MathF.Atan2(ahead.Z, ahead.X);
            bool still = OfFrame(i) || pose.Built < 1; // a frame row stands as it was written, and what is being built keeps still
            var pressed = new Vector3(1, OfFrame(i) ? 0.6f : 1, 1);
            Vector3 place = pose.Position + new Vector3(0, still ? 0 : PoseRules.Bob(kind, time, i), 0);
            Matrix4x4 body = kind == PoseKind.Naval && !still ? PoseRules.Body(place, heading, PoseRules.Rock(heading, time, i)) : PoseRules.Body(place, pose.Rotation);
            if (i % 2 == 1)
            {
                float yaw = model.Turret == (uint)TurretMode.Spin && !still ? time * model.Spin + i * 0.7f : pose.TurretYaw;
                Vector3 pivot = Vector3.Transform(model.Pivots[i % 6].AsVector3() * pressed, body);
                body = PoseRules.Turret(body, yaw) * Matrix4x4.CreateTranslation(pivot);
            }
            bool parts = i % 16 is 7 or 2;
            Vector3 own = parts ? bones[i].Position + Vector3.Transform(vertices[i].Position * bones[i].Scale, bones[i].Rotation) : vertices[i].Position;
            Vector3 expected = Vector3.Transform(own * pressed, body), at0 = corners[i].Place.AsVector3();
            Assert.True(Vector3.Distance(expected, at0) < 0.002f, $"corner {i}, {kind}, {(TurretMode)model.Turret}: {at0}, not {expected}");
            Assert.True(Vector3.Distance(Vector3.TransformNormal(parts ? Vector3.Transform(normals[i], bones[i].Rotation) : normals[i], body), corners[i].Normal.AsVector3()) < 0.001f, $"normal {i}, {normals[i]}");
            Assert.Equal((i % models.Length, i % 7), ((int)corners[i].Place.W, (int)corners[i].Normal.W));
            Assert.True(Vector3.Distance(bones[i].Position + Vector3.Transform(at0 * bones[i].Scale, bones[i].Rotation), corners[i].OnBone.AsVector3()) < 0.001f, $"bone {i}");
            Assert.Equal(new Vector4(1.5f, -2.25f, 0.125f, 1000), corners[i].Skin);
        }
    });

    [Fact]
    public void ASkinInFourBytesKeepsWhatTheMaterialsAsk()
    {
        uint skin = SkinVertex.PackedSkin(19, 0.5f, automatic: true, repeats: -0.5f);
        Assert.Equal(19u, skin & 0xFF);
        Assert.Equal(0.5f, (skin >> 8 & 0x7F) / 127f, 0.005f);
        Assert.Equal(1u, skin >> 15 & 1);
        Assert.Equal((Half)(-0.5f), BitConverter.UInt16BitsToHalf((ushort)(skin >> 16)));
    }
}
