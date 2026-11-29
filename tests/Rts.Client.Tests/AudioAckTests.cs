using Rts.Client.Audio;
using Rts.Client.Menus;
using Rts.Sim.Data;

namespace Rts.Client.Tests;

/// <summary>(I9) Unit responses: the class of a blueprint, the chirp of (style, class), the rate limiter, the setting.</summary>
public class AudioAckTests
{
    private static readonly BlueprintDb Db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);

    [Fact]
    public void LimiterKeepsAGapAndDropsRepeatsOfTheSameKey()
    {
        var l = new AckLimiter();
        Assert.True(l.TryPlay(1, 0.0));
        Assert.False(l.TryPlay(2, 0.1));  // inside MinGap
        Assert.True(l.TryPlay(2, 0.35));  // another key after MinGap
        Assert.False(l.TryPlay(2, 0.8));  // the same key inside SameGap
        Assert.True(l.TryPlay(3, 0.8));
        Assert.True(l.TryPlay(3, 2.1));   // the same key after SameGap
        // Spam: one chirp per second at most for the same order, whatever the click rate.
        var s = new AckLimiter();
        int played = 0;
        for (int i = 0; i < 100; i++) if (s.TryPlay(7, i * 0.05)) played++;
        Assert.InRange(played, 4, 5);
    }

    [Fact]
    public void EveryStyleAndClassHasItsOwnChirpInsideTheAckWindow()
    {
        var seen = new HashSet<SoundId>();
        foreach (var style in new[] { SoundStyle.Industrial, SoundStyle.Electronic })
            foreach (var c in Enum.GetValues<AckClass>())
            {
                var id = UnitAcks.Sound(style, c);
                Assert.True(seen.Add(id));
                Assert.Equal(SoundClass.Ack, SoundChecks.ClassOf(id));
                Assert.True(SoundBank.Info(id).Ui);
            }
        Assert.Equal(UnitAcks.Sound(SoundStyle.Industrial, AckClass.Air), UnitAcks.Sound(SoundStyle.Classic, AckClass.Air));
        Assert.Equal(SoundId.AckElectronicExperimental, UnitAcks.Sound(SoundStyle.Electronic, AckClass.Experimental));
    }

    [Fact]
    public void UnitClassesComeFromCategories()
    {
        var classes = Db.All.Where(b => !b.IsStructure).Select(UnitAcks.ClassOf).ToHashSet();
        Assert.Equal(Enum.GetValues<AckClass>().Length, classes.Count); // every class has units
        foreach (var bp in Db.All.Where(b => b.Has(UnitCategory.Commander) && !b.Has(UnitCategory.Experimental)))
            Assert.Equal(AckClass.Commander, UnitAcks.ClassOf(bp));
    }

    [Fact]
    public void UnitResponsesSettingDefaultsOnAndIsApplied()
    {
        var app = new AppSettings();
        Assert.True(app.UnitResponses);
        var audio = new AudioSettings();
        app.UnitResponses = false;
        app.ApplyVoice(audio);
        Assert.False(audio.UnitResponses);
    }

    [Fact]
    public void NetworkSoundsAreDedicatedAndDrainOncePerFrame()
    {
        UiSounds.DrainExtra();
        UiSounds.Chat(); UiSounds.Chat(); UiSounds.Joined(); UiSounds.Left();
        Assert.Equal(new[] { SoundId.UiChat, SoundId.UiPlayerJoined, SoundId.UiPlayerLeft }, UiSounds.DrainExtra());
        Assert.Empty(UiSounds.DrainExtra());
    }
}
