using System.Numerics;
using Raylib_cs;
using Rts.Platform;
using Rts.Platform.Media;

namespace Rts.Client.Rendering.Cad;

/// <summary>What one picture of the stage shows: its size, the camera, the model's place on the ground and the grid's step in metres.</summary>
internal readonly record struct StageView(int Width, int Height, StageCamera Camera, Vector3 At, float Grid);

/// <summary>(VK7) Who draws the stage's pictures. After each <see cref="Draw"/> comes <see cref="Read"/> or <see cref="Show"/>, once.</summary>
internal interface IStagePicture : IDisposable
{
    /// <summary>How many times wider and higher than its picture it draws.</summary>
    int Super { get; }

    /// <summary>The ground, the model's shadow, the model as its player has it now, the flashes; <paramref name="text"/> draws over them with <see cref="UI.Ui"/>.</summary>
    void Draw(StageModel m, StageView view, List<Matrix4x4> flashes, Action text);

    /// <summary>The picture, top row first, opaque.</summary>
    Picture Read();

    /// <summary>The picture into the window.</summary>
    void Show();
}

/// <summary>(Track C, G1) The stage on OpenGL: drawn at twice the size, then made smaller. Goes away with OpenGL (VK8).</summary>
internal sealed class StageGl : IStagePicture
{
    private readonly ShaderProgram _shader = new(StageShader.Vertex, StageShader.Fragment);
    private readonly InstancedMesh _ground = new(Raylib.GenMeshPlane(2, 2, 1, 1)), _flash = new(Raylib.GenMeshSphere(1, 10, 14));
    private RenderTexture2D _big, _small;

    public int Super => 2;

    public void Draw(StageModel m, StageView view, List<Matrix4x4> flashes, Action text)
    {
        int w = view.Width, h = view.Height;
        if (_small.Texture.Width != w || _small.Texture.Height != h)
        {
            Unload();
            _big = Raylib.LoadRenderTexture(w * Super, h * Super);
            _small = Raylib.LoadRenderTexture(w, h);
            Raylib.SetTextureFilter(_big.Texture, TextureFilter.Bilinear); // read between four pixels = their mean
        }
        var p = m.Player;
        var back = CadStage.Back;
        Raylib.BeginTextureMode(_big);
        Draw2D.Clear(back);
        Rlgl.DrawRenderBatchActive();
        Rlgl.EnableDepthTest();
        _shader.SetMatrix("uViewProj", Matrix4x4.Transpose(view.Camera.ViewProjection));
        _shader.Set("uSun", CadStage.Sun);
        _shader.Set("uEye", view.Camera.Eye);
        _shader.Set("uFocus", view.At);
        _shader.Set("uBack", new Vector3(back.R, back.G, back.B) / 255);
        _shader.Set("uLength", m.Length);
        _shader.Set("uGrid", view.Grid);
        _shader.Set("uHealth", p.Signals.Health);
        Pass(1, () =>
        {
            _ground.Clear();
            _ground.Add(Matrix4x4.CreateScale(m.Length * 12) * Matrix4x4.CreateTranslation(view.At), default);
            _ground.Draw();
        });
        foreach (var c in m.Mesh.Chunks)
        {
            c.Mesh.Clear();
            c.Mesh.Add(p.Node(c.Node), default);
        }
        Rlgl.DisableBackfaceCulling();
        Pass(2, () => { foreach (var c in m.Mesh.Chunks) c.Mesh.Draw(); });
        Rlgl.EnableBackfaceCulling();
        Pass(0, () =>
        {
            foreach (var c in m.Mesh.Chunks) c.Mesh.Draw();
            _flash.Clear();
            foreach (var flash in flashes) _flash.Add(flash, new Vector4(1, 0.86f, 0.42f, 1));
            _flash.Draw();
        });
        Rlgl.DisableShader();
        Rlgl.DisableDepthTest();
        Raylib.EndTextureMode();

        Raylib.BeginTextureMode(_small);
        RaylibTypes.DrawTexturePro(_big.Texture, new RectF(0, 0, w * Super, -h * Super), new RectF(0, 0, w, h), Vector2.Zero, 0, Colour.White);
        text();
        Raylib.EndShaderMode(); // Ui.Text leaves its own bound
        Raylib.EndTextureMode();
    }

    private void Pass(int pass, Action draw)
    {
        _shader.Set("uPass", pass);
        _shader.Use();
        draw();
    }

    public Picture Read()
    {
        var picture = MediaPicture.FromTexture(_small.Texture);
        picture.FlipVertical();
        picture.MakeOpaque(); // text leaves alpha under 1 behind
        return picture;
    }

    public void Show()
    {
        int w = _small.Texture.Width, h = _small.Texture.Height;
        GameWindow.BeginFrame();
        RaylibTypes.DrawTexturePro(_small.Texture, new RectF(0, 0, w, -h), new RectF(0, 0, w, h), Vector2.Zero, 0, Colour.White);
        GameWindow.EndFrame();
    }

    private void Unload()
    {
        if (_small.Id == 0) return;
        Raylib.UnloadRenderTexture(_big);
        Raylib.UnloadRenderTexture(_small);
    }

    public void Dispose()
    {
        Unload();
        _ground.Dispose();
        _flash.Dispose();
        Raylib.UnloadShader(_shader.Shader);
    }
}
