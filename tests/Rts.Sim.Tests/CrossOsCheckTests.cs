using Rts.Sim.World;
using Rts.Sim.Persistence;
using Rts.Sim.Testing;

namespace Rts.Sim.Tests;

/// <summary>(E12) <see cref="CrossOsCheck.VerifyReplay"/>, the replay half of the packaged build's
/// <c>--verify-replay</c> (the golden half is <c>CrossOsDeterminismTests.GoldenGameHashIsTheSameOnEveryMachine</c>).</summary>
public class CrossOsCheckTests
{
    [Fact]
    public void ARecordedReplayVerifiesInSyncAndAMissingFileCannotRun()
    {
        var s = new SkirmishSettings { Seed = 7, MapSize = 256, Players = 2, AiPlayers = [true, true],
                                       AiDifficulties = [AiDifficulty.Normal, AiDifficulty.Normal] };
        var sim = GameSetup.CreateSkirmish(TestUtil.Db, s);
        var info = GameInfo.ForSkirmish(s, sim, localArmy: 0, sandbox: false);
        var rec = new ReplayRecorder();
        for (int t = 0; t < 120; t++) { sim.Step(rec.BeforeStep(sim, [])); rec.AfterStep(sim); }
        string file = Path.Combine(Path.GetTempPath(), $"rts_crossos_{Guid.NewGuid():N}{SaveStore.ReplayExt}");
        try
        {
            File.WriteAllBytes(file, SaveGame.EncodeReplay(info.Clone(), rec.Snapshot()));
            var o = new StringWriter();
            Assert.Equal(0, CrossOsCheck.VerifyReplay(file, TestUtil.Db, o));
            Assert.Contains("REPLAY: in sync", o.ToString());
            Assert.Contains("12/12 hashes verified", o.ToString());

            var missing = new StringWriter();
            Assert.Equal(2, CrossOsCheck.VerifyReplay(file + ".nope", TestUtil.Db, missing));
            Assert.Contains("cannot open", missing.ToString());
        }
        finally { File.Delete(file); }
    }
}
