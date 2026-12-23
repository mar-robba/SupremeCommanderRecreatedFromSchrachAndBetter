using System.Numerics;
using System.Runtime.InteropServices;
using Raylib_cs;
using Rts.Platform;

namespace Rts.Client.Tests;

/// <summary>
/// (VK1) The types of Rts.Platform have raylib's memory and raylib's numbers: the raylib side of the doors reinterprets them, and
/// settings files written before keep their keys. Goes when raylib goes (VK8); <see cref="KeyNamesAreAFileFormat"/> stays.
/// </summary>
public class PlatformTypesTests
{
    private static void SameLayout<TOurs, TTheirs>(params (string Ours, string Theirs)[] renamed) where TOurs : unmanaged where TTheirs : unmanaged
    {
        Assert.Equal(Marshal.SizeOf<TTheirs>(), Marshal.SizeOf<TOurs>());
        var ours = typeof(TOurs).GetFields().Where(f => !f.IsStatic).ToArray();
        Assert.Equal(typeof(TTheirs).GetFields().Count(f => !f.IsStatic), ours.Length);
        foreach (var f in ours)
        {
            string name = renamed.FirstOrDefault(r => r.Ours == f.Name).Theirs ?? f.Name;
            Assert.Equal((f.Name, Marshal.OffsetOf<TTheirs>(name)), (f.Name, Marshal.OffsetOf<TOurs>(f.Name)));
        }
    }

    [Fact]
    public void SameMemoryAsRaylib()
    {
        SameLayout<Colour, Color>();
        SameLayout<RectF, Rectangle>();
        SameLayout<Camera3, Camera3D>();
        SameLayout<Ray3, Ray>();
    }

    private static string Table<T>() where T : struct, Enum => string.Join(" ", Enum.GetNames<T>().Select(n => $"{n}={Convert.ToInt32(Enum.Parse<T>(n))}"));

    [Fact]
    public void SameKeysAsRaylib()
    {
        Assert.Equal(Table<KeyboardKey>(), Table<Key>());
        Assert.Equal(Table<MouseButton>(), Table<MouseKey>());
        Assert.Equal((int)CameraProjection.Perspective, (int)Projection.Perspective);
    }

    [Fact]
    public void KeyNamesAreAFileFormat()
    {
        Assert.Equal(Key.Seven, Key.Zero + 7);
        Assert.Equal(Key.Z, Key.A + 25);
        Assert.Equal(Key.F12, Key.F1 + 11);
        Assert.Equal(Key.Kp9, Key.Kp0 + 9);
        Assert.Equal((57, 90, 301, 329), ((int)Key.Nine, (int)Key.Z, (int)Key.F12, (int)Key.Kp9));
    }

    [Fact]
    public void SameNamedColoursAsRaylib()
    {
        var named = typeof(Colour).GetProperties().Where(p => p.GetMethod!.IsStatic).ToArray();
        Assert.NotEmpty(named);
        foreach (var p in named)
        {
            var theirs = (Color)(typeof(Color).GetProperty(p.Name)?.GetValue(null) ?? typeof(Color).GetField(p.Name)!.GetValue(null)!);
            Assert.Equal((p.Name, MemoryMarshal.Cast<Color, Colour>([theirs])[0]), (p.Name, (Colour)p.GetValue(null)!));
        }
    }

    [Fact]
    public void AColourOutOfRangeIsAnError()
    {
        Assert.Equal(new Colour((byte)1, (byte)2, (byte)3, (byte)255), new Colour(1, 2, 3));
        foreach (int bad in new[] { -1, 256, 300 })
        {
            Assert.Throws<OverflowException>(() => new Color(bad, 0, 0, 255));
            Assert.Throws<OverflowException>(() => new Colour(bad, 0, 0, 255));
        }
    }

    [Fact]
    public void APointOnTheEdgeIsWhereRaylibPutsIt()
    {
        int inside = 0;
        foreach (float x in new[] { 9.99f, 10, 10.01f, 29.99f, 30, 30.01f })
            foreach (float y in new[] { 19.99f, 20, 20.01f, 59.99f, 60, 60.01f })
            {
                var p = new Vector2(x, y);
                bool ours = RectF.Contains(p, new RectF(10, 20, 20, 40));
                Assert.Equal((p, (bool)Raylib.CheckCollisionPointRec(p, new Rectangle(10, 20, 20, 40))), (p, ours));
                if (ours) inside++;
            }
        Assert.Equal(9, inside);
    }
}
