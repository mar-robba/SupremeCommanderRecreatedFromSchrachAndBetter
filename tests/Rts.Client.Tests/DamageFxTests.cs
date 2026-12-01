using System.Numerics;
using Rts.Client.Rendering;
using Xunit;

namespace Rts.Client.Tests;

/// <summary>(V7) The generic damage-state rules (<see cref="DamageRules"/>): stages by health, the shader w that never
/// collides with the death sequence's, emitter counts by size and stable emitter spots.</summary>
public class DamageFxTests
{
    [Theory]
    [InlineData(1f, 0)]
    [InlineData(0.5f, 0)]
    [InlineData(0.49f, 1)]
    [InlineData(0.25f, 1)]
    [InlineData(0.24f, 2)]
    [InlineData(0.01f, 2)]
    [InlineData(0f, 0)]
    public void StagesFollowTheHealth(float health, int stage) => Assert.Equal(stage, DamageRules.Stage(health));

    [Fact]
    public void ShaderWIsNegativeDamageAndZeroWhenIntact()
    {
        Assert.Equal(0f, DamageRules.ShaderW(1f));
        Assert.Equal(0f, DamageRules.ShaderW(0.5f));
        Assert.Equal(-0.5f, DamageRules.ShaderW(0.25f), 4);
        Assert.Equal(-1f, DamageRules.ShaderW(0f));
        // the death sequence packs a value >= 0: the two never overlap
        Assert.True(DeathAnim.PackShaderW(1f, 0.5f) >= 0f);
    }

    [Fact]
    public void BiggerUnitsGetMoreEmittersAndThickerSmoke()
    {
        Assert.Equal(1, DamageRules.Emitters(2f));
        Assert.Equal(2, DamageRules.Emitters(8f));
        Assert.Equal(3, DamageRules.Emitters(20f));
        Assert.True(DamageRules.SmokeRate(1f, 4f) > DamageRules.SmokeRate(0.2f, 4f));
        Assert.True(DamageRules.SmokeRate(0.5f, 12f) > DamageRules.SmokeRate(0.5f, 2f));
    }

    [Fact]
    public void EmitterSpotsAreStableAndInsideTheTopOfTheBox()
    {
        var box = new Vector3(4f, 2f, 6f);
        for (int u = 0; u < 50; u++)
            for (int k = 0; k < 3; k++)
            {
                var o = DamageRules.EmitterOffset(u, k, box);
                Assert.Equal(o, DamageRules.EmitterOffset(u, k, box));
                Assert.InRange(o.X, -1.2f, 1.2f);
                Assert.InRange(o.Z, -1.8f, 1.8f);
                Assert.InRange(o.Y, 1.3f, 1.9f);
            }
        Assert.NotEqual(DamageRules.EmitterOffset(1, 0, box), DamageRules.EmitterOffset(2, 0, box));
    }

    [Fact]
    public void ToWorldTurnsTheLocalFrameWithTheHeading()
    {
        var p = new Vector3(10, 0, 20);
        // heading 0: forward = +x, side = +z
        Assert.Equal(new Vector3(12, 1, 21), DamageRules.ToWorld(p, 0f, new Vector3(1, 1, 2)));
        // heading 90°: forward = +z, side = -x
        var q = DamageRules.ToWorld(p, MathF.PI / 2, new Vector3(1, 1, 2));
        Assert.Equal(9f, q.X, 4);
        Assert.Equal(22f, q.Z, 4);
    }
}
