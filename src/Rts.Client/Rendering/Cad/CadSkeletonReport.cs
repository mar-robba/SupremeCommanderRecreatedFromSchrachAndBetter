using System.Globalization;
using System.Text;

namespace Rts.Client.Rendering.Cad;

/// <summary>(Track C, S2) <c>--cad-skeleton NAME|all [--cad-dir DIR]</c>: a model's joints, bones and channels as text, with no window.</summary>
public static class CadSkeletonReport
{
    public static string Of(CadAsset a)
    {
        CadSkeleton s = a.Skeleton;
        CadChannel[] channels = CadChannels.Of(a);
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture,
            $"# {a.Name}: {a.Nodes.Length - 1} joints, {a.Nodes.Length} nodes -> {s.Bones} bones, {s.Fate.Count(f => f == CadJointFate.Welded)} welded, {channels.Length} channels");
        for (int n = 0; n < a.Nodes.Length; n++)
            text.AppendLine(CultureInfo.InvariantCulture,
                $"{(n == 0 ? "(hull)" : a.Nodes[n].Name)}\t{s.Fate[n].ToString().ToLowerInvariant()}\tbone {(s.BoneOfNode[n] < 0 ? "-" : s.BoneOfNode[n].ToString(CultureInfo.InvariantCulture))}\t{s.Reason[n]}");
        foreach (CadChannel c in channels)
            text.AppendLine(CultureInfo.InvariantCulture, $"channel {c.Name} ({c.Unit}, rest {c.Rest}, {c.Min} to {c.Max}): {c.Members.Length} joints");
        return text.ToString();
    }

    /// <summary>Called from <c>Program.cs</c>; true when the flag was there.</summary>
    public static bool TryRun(string[] args, out int exitCode)
    {
        exitCode = 0;
        int at = Array.IndexOf(args, "--cad-skeleton");
        if (at < 0) return false;
        int dir = Array.IndexOf(args, "--cad-dir");
        string? extra = dir >= 0 && dir + 1 < args.Length ? args[dir + 1] : Directory.Exists("cadlab") ? Path.GetFullPath("cadlab") : null;
        string? old = CadAsset.ExtraRoot;
        try
        {
            CadAsset.ExtraRoot = extra;
            string[] names = at + 1 >= args.Length ? [] : args[at + 1] == "all" ? CadAsset.Names() : [args[at + 1]];
            if (names.Length == 0) throw new IOException("--cad-skeleton NAME|all [--cad-dir DIR]: no model");
            foreach (string name in names) Console.WriteLine(Of(CadAsset.Load(name)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CadFormatException)
        {
            Console.Error.WriteLine(e.Message);
            exitCode = 1;
        }
        finally { CadAsset.ExtraRoot = old; }
        return true;
    }
}
