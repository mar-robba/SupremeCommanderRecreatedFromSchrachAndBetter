using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace Rts.Gpu.Tests;

/// <summary>A member of a structure as the compiler placed it. <paramref name="Size"/> 0: an array without an end.</summary>
internal sealed record SpirvMember(string Name, int Offset, int Size);

/// <summary>A structure that a shader reads from memory. <paramref name="Stride"/>: its step in an array, 0 when it is in none.</summary>
internal sealed record SpirvStruct(string Name, IReadOnlyList<SpirvMember> Members, int Stride);

/// <summary>Reads out of compiled SPIR-V where each member of the shared structures is. Only the instructions that say it.</summary>
internal static class SpirvStructs
{
    const int Name = 5, MemberName = 6, TypeInt = 21, TypeFloat = 22, TypeVector = 23, TypeMatrix = 24, TypeArray = 28, TypeRuntimeArray = 29,
        TypeStruct = 30, TypePointer = 32, Constant = 43, Decorate = 71, MemberDecorate = 72, ArrayStride = 6, MatrixStride = 7, Offset = 35;

    /// <summary>What the compiled shaders inside a program share with its code.</summary>
    public static IEnumerable<(string Shader, SpirvStruct Struct)> Shared(Assembly assembly) =>
        assembly.GetManifestResourceNames().Where(n => n.EndsWith(".spv", StringComparison.Ordinal)).SelectMany(name =>
        {
            using Stream stream = assembly.GetManifestResourceStream(name)!;
            byte[] bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            // A block that is only "Thing things[]" is the door to an array: its element is compared, not the door.
            return Read(bytes).Where(s => s.Members is not [{ Size: 0 }]).Select(s => (name, s));
        });

    /// <summary>Where a C# struct is not its twin in a shader.</summary>
    public static List<string> Differences(SpirvStruct shader, Type twin)
    {
        var wrong = new List<string>();
        FieldInfo[] fields = twin.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (fields.Length != shader.Members.Count) wrong.Add($"{twin.Name} has {fields.Length} fields, the shader {shader.Members.Count}");
        foreach (SpirvMember member in shader.Members)
        {
            FieldInfo? field = fields.FirstOrDefault(f => f.Name.TrimStart('<').Split('>')[0].Equals(member.Name, StringComparison.OrdinalIgnoreCase));
            if (field == null) wrong.Add($"{twin.Name} lacks '{member.Name}'");
            else if ((int)Marshal.OffsetOf(twin, field.Name) is var offset && Marshal.SizeOf(field.FieldType.IsEnum ? Enum.GetUnderlyingType(field.FieldType) : field.FieldType) is var size && (offset, size) != (member.Offset, member.Size))
                wrong.Add($"{twin.Name}.{member.Name}: {size} bytes at {offset}, in the shader {member.Size} at {member.Offset}");
        }
        if (shader.Stride != 0 && shader.Stride != Marshal.SizeOf(twin)) wrong.Add($"{twin.Name} takes {Marshal.SizeOf(twin)} bytes, a row in the shader {shader.Stride}");
        return wrong;
    }

    public static List<SpirvStruct> Read(ReadOnlySpan<byte> spirv)
    {
        int[] words = MemoryMarshal.Cast<byte, int>(spirv).ToArray();
        if (words[0] != 0x07230203) throw new InvalidDataException("not SPIR-V");
        var names = new Dictionary<int, string>();
        var memberNames = new Dictionary<(int, int), string>();
        var offsets = new Dictionary<(int, int), int>();
        var matrixStrides = new Dictionary<(int, int), int>();
        var strides = new Dictionary<int, int>();
        var constants = new Dictionary<int, int>();
        var types = new Dictionary<int, (int Op, int[] Args)>();
        for (int at = 5, length; at < words.Length; at += length)
        {
            int op = words[at] & 0xffff;
            length = words[at] >>> 16;
            ReadOnlySpan<int> w = words.AsSpan(at + 1, length - 1);
            switch (op)
            {
                case Name: names[w[0]] = Text(w[1..]); break;
                case MemberName: memberNames[(w[0], w[1])] = Text(w[2..]); break;
                case Decorate when w[1] == ArrayStride: strides[w[0]] = w[2]; break;
                case MemberDecorate when w[2] == Offset: offsets[(w[0], w[1])] = w[3]; break;
                case MemberDecorate when w[2] == MatrixStride: matrixStrides[(w[0], w[1])] = w[3]; break;
                case Constant: constants[w[1]] = w[2]; break;
                case TypeInt or TypeFloat or TypeVector or TypeMatrix or TypeArray or TypeRuntimeArray or TypeStruct or TypePointer:
                    types[w[0]] = (op, w[1..].ToArray());
                    break;
            }
        }

        int Size(int type, int matrixStride = 0) => types.TryGetValue(type, out var t) ? t.Op switch
        {
            TypeInt or TypeFloat => t.Args[0] / 8,
            TypeVector => Size(t.Args[0]) * t.Args[1],
            TypeMatrix => matrixStride * t.Args[1],
            TypeArray => strides[type] * constants[t.Args[1]],
            TypeStruct => Enumerable.Range(0, t.Args.Length).Max(i => offsets[(type, i)] + Size(t.Args[i], matrixStrides.GetValueOrDefault((type, i)))),
            TypePointer => 8,
            _ => 0,
        } : 8; // only a pointer may be named before it is described

        var found = new List<SpirvStruct>();
        foreach (var (id, (op, members)) in types)
        {
            if (op != TypeStruct || !offsets.ContainsKey((id, 0))) continue;
            int stride = types.Where(t => t.Value.Op is TypeArray or TypeRuntimeArray && t.Value.Args[0] == id).Select(t => strides.GetValueOrDefault(t.Key)).FirstOrDefault();
            found.Add(new SpirvStruct(names.GetValueOrDefault(id, "?"), members.Select((m, i) =>
                new SpirvMember(memberNames.GetValueOrDefault((id, i), "?"), offsets[(id, i)], Size(m, matrixStrides.GetValueOrDefault((id, i))))).ToList(), stride));
        }
        return found;
    }

    static string Text(ReadOnlySpan<int> words)
    {
        ReadOnlySpan<byte> bytes = MemoryMarshal.AsBytes(words);
        return Encoding.UTF8.GetString(bytes[..bytes.IndexOf((byte)0)]);
    }
}
