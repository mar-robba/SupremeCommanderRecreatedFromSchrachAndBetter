using System.Linq.Expressions;
using System.Numerics;
using System.Reflection;
using Rts.Platform;

namespace Rts.Client.Tests;

/// <summary>
/// (VK1) A call through a door allocates nothing: the interface makes thousands a frame. What raylib's own binding allocates is a text:
/// <c>ClipboardText</c> gives a new string at each paste.
/// </summary>
[Collection("HotkeyTable")]
public class DoorCostTests
{
    private static long Allocated(Action call)
    {
        for (int i = 0; i < 100; i++) call(); // compiled, caches filled
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) call();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    /// <summary>The call with zeros for its arguments.</summary>
    private static Action Call(MethodInfo m) =>
        Expression.Lambda<Action>(Expression.Call(m, m.GetParameters().Select(p => Expression.Default(p.ParameterType)))).Compile();

    [Theory]
    [InlineData(typeof(Draw2D), 20)]
    [InlineData(typeof(Draw3D), 27)]
    [InlineData(typeof(GameWindow), 26)]
    [InlineData(typeof(UserInput), 18)]
    public void NoDoorAllocates(Type door, int calls)
    {
        var fields = door.GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.FieldType.IsInterface).ToList();
        var before = fields.Select(f => f.GetValue(null)).ToList();
        try
        {
            foreach (var f in fields) f.SetValue(null, Nothing.For(f.FieldType));
            var all = door.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);
            Assert.True(all.Length >= calls, $"{all.Length} calls found");
            Assert.Equal([], all.Where(m => Allocated(Call(m)) != 0).Select(m => m.Name));
        }
        finally { for (int i = 0; i < fields.Count; i++) fields[i].SetValue(null, before[i]); }
    }

    /// <summary>raylib's side as far as it runs without a window (drawing needs one: there the allocation per frame of --perf-log tells).</summary>
    [Fact]
    public void ReadingTheInputAndTheGeometryOfRaylibAllocateNothing()
    {
        var cam = new Camera3(new(0, 50, 50), default, Vector3.UnitY, 45, Projection.Perspective);
        foreach (string name in new[] { "KeyDown", "KeyPressed", "KeyRepeated", "NextKey", "NextChar", "MouseDown", "MousePressed", "MouseReleased", "MousePosition", "MouseDelta", "Wheel", "IsCursorHidden", "IsCursorOnScreen" })
            Assert.True(Allocated(Call(typeof(UserInput).GetMethod(name)!)) == 0, name);
        Assert.Equal(0, Allocated(() => Draw3D.WorldToScreenEx(default, cam, 1280, 720)));
        Assert.Equal(0, Allocated(() => Draw3D.ScreenToWorldRay(default, cam)));
        var fan = new Vector2[2];
        Assert.Equal(0, Allocated(() => Draw2D.TriangleFan(fan, 2, Colour.Red))); // two points are no triangle: raylib draws nothing
        Assert.Equal(0, Allocated(() => { new RectF(1, 2, 3, 4).Rl(); Colour.Gold.Rl().Ours(); cam.Rl(); }));
    }
}
