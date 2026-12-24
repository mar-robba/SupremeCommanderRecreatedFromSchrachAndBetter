using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.ShaderData;
using Rts.Platform;

namespace Rts.Client.Tests;

/// <summary>(VK5) What the sun's shadow map covers, and that it lies still on the ground.</summary>
[Collection("HotkeyTable")] // FrameView.Current is shared by the whole process
public class SunShadowTests
{
    private const int Side = ScenePasses.ShadowSide;
    private static readonly Vector3 ToSun = Vector3.Normalize(new Vector3(-0.5f, 0.75f, 0.3f));

    private static (Matrix4x4 Map, View View, float Half) Fit(Vector3 focus, float distance, out FrameView frame)
    {
        var camera = new Camera3(focus + new Vector3(0, 0.8f, 0.6f) * distance, focus, Vector3.UnitY, 45, Projection.Perspective);
        frame = FrameView.Of(camera, 0.5f, 5000, 1280, 720);
        Vector3 offset = camera.Position - camera.Target;
        var (middle, half) = SunShadowFit.LitSquare(frame, focus, distance);
        return (SunShadowFit.ToShadow(focus, offset, middle, half, ToSun, Side), View.Of(focus, offset, Vector3.UnitY, 0.785f, 16 / 9f, 0.5f, 0), half);
    }

    /// <summary>A place in texels of the map, by the steps of the shader.</summary>
    private static Vector2 Texel(in (Matrix4x4 Map, View View, float Half) f, Vector3 onMap) =>
        Vector4.Transform(new Vector4(f.View.FromCamera(onMap), 1), f.Map).AsVector2() * (Side / 2f);

    [Theory]
    [InlineData(128, 128)]
    [InlineData(4000, 4010)] // the far corner of an 81 km map
    public void TheTexelsLieStillWhileTheCameraMoves(float x, float z)
    {
        var place = new Vector3(x + 3.25f, 2.5f, z - 4.75f);
        var first = Fit(new Vector3(x, 0, z), 60, out _);
        Vector2 at = Texel(first, place);
        for (int i = 1; i <= 40; i++)
        {
            var next = Fit(new Vector3(x + i * 0.13f, 0, z + i * 0.07f), 60, out _);
            Assert.Equal(first.Half, next.Half);
            Vector2 moved = Texel(next, place) - at, whole = new(MathF.Round(moved.X), MathF.Round(moved.Y));
            Assert.True(Vector2.Distance(moved, whole) < 0.05f, $"step {i}: {moved} texels");
        }
        Assert.True(Vector2.Distance(Texel(Fit(new Vector3(x + 5.2f, 0, z + 2.8f), 60, out _), place), at) > 50, "the map follows the camera");
    }

    [Theory]
    [InlineData(20)]
    [InlineData(70)]
    public void WhatTheCameraSeesLiesInside(float distance)
    {
        var focus = new Vector3(300, 4, 200);
        var fit = Fit(focus, distance, out var frame);
        Vector3[] corners = new Vector3[4];
        frame.CornerRays(corners);
        foreach (Vector3 ray in corners)
        {
            Vector3 ground = frame.CamPos + ray * ((focus.Y - frame.CamPos.Y) / ray.Y);
            Assert.True(Vector3.Distance(ground, focus) < distance * 2.2f + 20, "the case is one within reach");
            Vector4 at = Vector4.Transform(new Vector4(fit.View.FromCamera(ground), 1), fit.Map);
            Assert.True(MathF.Abs(at.X) < 1 && MathF.Abs(at.Y) < 1 && at.Z is > 0 and < 1, $"{at}");
        }
    }

    /// <summary>A triangle turns the same way round in the map as in the picture: both draw only fronts.</summary>
    [Fact]
    public void AFrontStaysAFront()
    {
        var fit = Fit(new Vector3(300, 4, 200), 50, out _);
        Vector3[] flat = [new(300, 4, 200), new(300, 4, 210), new(310, 4, 200)]; // seen from above by both
        float Turn(Matrix4x4 to)
        {
            Vector2[] at = [.. flat.Select(p => { Vector4 c = Vector4.Transform(new Vector4(fit.View.FromCamera(p), 1), to); return new Vector2(c.X, c.Y) / c.W; })];
            var (a, b) = (at[1] - at[0], at[2] - at[0]);
            return a.X * b.Y - a.Y * b.X;
        }
        Assert.True(Turn(fit.Map) * Turn(fit.View.ToScreen) > 0);
    }

    [Fact]
    public void NearerToTheSunIsDeeper()
    {
        var fit = Fit(new Vector3(300, 4, 200), 50, out _);
        float Depth(Vector3 p) => Vector4.Transform(new Vector4(fit.View.FromCamera(p), 1), fit.Map).Z;
        var place = new Vector3(310, 3, 190);
        Assert.Equal(10 / SunShadowFit.Range, Depth(place + ToSun * 10) - Depth(place), 5);
        Assert.True(Vector2.Distance(Texel(fit, place + ToSun * 10), Texel(fit, place)) < 0.05f, "what stands towards the sun shades this place");
    }
}
