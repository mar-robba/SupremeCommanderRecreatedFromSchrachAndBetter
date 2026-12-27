using System.Numerics;
using Rts.Platform;
using Rts.Client.Rendering;
using Rts.Client.UI;
using Rts.Sim.Map;

namespace Rts.Client.Menus;

/// <summary>
/// Animated 3D background of the menus: a generated Highlands map (built on a worker thread) seen from a slowly
/// orbiting camera, with a dark gradient on the left where the menu sits.
/// </summary>
public sealed class MenuBackdrop : IDisposable
{
    private readonly Task<Terrain> _gen;
    private TerrainRenderer? _renderer;
    private SceneMap? _scene; // (VK5) instead of _renderer with --gfx vk
    private Terrain? _terrain;
    private float _angle = 0.6f;

    public MenuBackdrop()
    {
        _gen = Task.Run(() => MapGenerator.Generate(new MapGenSettings { Size = 256, Players = 4, Seed = 20261011, Preset = MapPreset.Highlands }));
    }

    public void Draw(float dt, float leftShade = 0.62f)
    {
        FrameClock.Await(_gen);
        if (_terrain == null && _gen.IsCompletedSuccessfully)
        {
            _terrain = _gen.Result;
            if (Gfx.Vulkan) _scene = Gfx.Frame.Scene.Load(_terrain, Biome.Temperate, deposits: false);
            else _renderer = new TerrainRenderer(_terrain);
        }
        Draw2D.Clear(new Colour(14, 19, 26, 255));
        if (_terrain != null)
        {
            _angle += dt * 0.022f;
            var c = new Vector3(_terrain.Width * 0.5f, 10f, _terrain.Height * 0.5f);
            var target = c + new Vector3(MathF.Cos(_angle * 0.7f) * 30f, 0, MathF.Sin(_angle * 0.7f) * 30f);
            var cam = new Camera3
            {
                Position = target + new Vector3(MathF.Cos(_angle) * 150f, 95f, MathF.Sin(_angle) * 150f),
                Target = target,
                Up = Vector3.UnitY,
                FovY = 45f,
                Projection = Projection.Perspective,
            };
            if (_scene != null)
            {
                FrameView.Of(cam, CameraZoomMath.DefaultNear, CameraZoomMath.Far, GameWindow.Width(), GameWindow.Height());
                Atmosphere.Update(Vector3.Distance(cam.Position, cam.Target));
                Gfx.Frame.Scene.Record(Gfx.Frame, _scene, cam, CameraZoomMath.DefaultNear, part: 0);
            }
            else if (_renderer != null)
            {
                Draw3D.ClipPlanes(CameraZoomMath.DefaultNear, CameraZoomMath.Far); // a game close-up may have left a nearer one
                Draw3D.Begin(cam);
                _renderer.Draw(cam);
                _renderer.DrawWater();
                Draw3D.End();
            }
        }
        Ui.BeginFrame();
        int sw = Ui.Sw, sh = Ui.Sh;
        int w = (int)(sw * leftShade);
        Draw2D.RectangleGradientH(0, 0, w / 2, sh, new Colour(6, 10, 15, 235), new Colour(6, 10, 15, 170));
        Draw2D.RectangleGradientH(w / 2, 0, w - w / 2, sh, new Colour(6, 10, 15, 170), new Colour(6, 10, 15, 0));
        Draw2D.RectangleGradientV(0, sh - (int)Ui.P(160), sw, (int)Ui.P(160), new Colour(6, 10, 15, 0), new Colour(6, 10, 15, 200));
    }

    public void Dispose()
    {
        _renderer?.Dispose();
        _scene?.Dispose();
    }
}
