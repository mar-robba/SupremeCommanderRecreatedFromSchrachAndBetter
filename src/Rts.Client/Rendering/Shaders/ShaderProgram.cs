using System.Numerics;
using Raylib_cs;

namespace Rts.Client.Rendering;

/// <summary>A loaded shader with cached uniform locations.</summary>
public sealed class ShaderProgram
{
    public Shader Shader;
    private readonly Dictionary<string, int> _locs = new();

    public ShaderProgram(string vs, string fs)
    {
        Shader = Raylib.LoadShaderFromMemory(vs, fs);
        if (Shader.Id == Rlgl.GetShaderIdDefault()) Console.Error.WriteLine("WARNING: shader failed to compile, using default");
    }

    public int Loc(string name)
    {
        if (!_locs.TryGetValue(name, out int l)) _locs[name] = l = Raylib.GetShaderLocation(Shader, name);
        return l;
    }

    public void Use() => Rlgl.EnableShader(Shader.Id);
    public void Set(string n, float v) { int l = Loc(n); if (l >= 0) Raylib.SetShaderValue(Shader, l, v, ShaderUniformDataType.Float); }
    public void Set(string n, int v) { int l = Loc(n); if (l >= 0) Raylib.SetShaderValue(Shader, l, v, ShaderUniformDataType.Int); }
    public void Set(string n, Vector2 v) { int l = Loc(n); if (l >= 0) Raylib.SetShaderValue(Shader, l, v, ShaderUniformDataType.Vec2); }
    public void Set(string n, Vector3 v) { int l = Loc(n); if (l >= 0) Raylib.SetShaderValue(Shader, l, v, ShaderUniformDataType.Vec3); }
    public void Set(string n, Vector4 v) { int l = Loc(n); if (l >= 0) Raylib.SetShaderValue(Shader, l, v, ShaderUniformDataType.Vec4); }
    /// <summary>Sets a column-vector (GL/raylib convention) matrix.</summary>
    public void SetMatrix(string n, Matrix4x4 glMatrix) { int l = Loc(n); if (l >= 0) Raylib.SetShaderValueMatrix(Shader, l, glMatrix); }
}
