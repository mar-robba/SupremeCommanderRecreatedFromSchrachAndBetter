using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>(A4) The unit tests of the test-tier script <c>tools/test/check.py</c> (its summary, deltas, line
/// selection, parsers and shards: <c>tools/test/test_check.py</c>), run with the sim suite.</summary>
public class CheckPyTests
{
    [Fact]
    public void CheckPyPurePartsPassTheirUnitTests()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Rts.slnx"))) dir = dir.Parent;
        Assert.True(dir != null, "repository root (Rts.slnx) not found above " + AppContext.BaseDirectory);
        var psi = new ProcessStartInfo("python3")
        {
            WorkingDirectory = dir!.FullName, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
        };
        foreach (var a in new[] { "-I", "-m", "unittest", "discover", "-s", Path.Combine("tools", "test"), "-p", "test_*.py" })
            psi.ArgumentList.Add(a);
        Process p;
        try { p = Process.Start(psi)!; }
        catch (Win32Exception e) { Assert.Fail("python3 is needed for tools/test/check.py: " + e.Message); return; }
        using (p)
        {
            var err = p.StandardError.ReadToEndAsync();
            string output = p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            Assert.True(p.ExitCode == 0, "\n" + output + err.Result);
        }
    }
}
