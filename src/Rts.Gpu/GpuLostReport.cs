using System.Text;

namespace Rts.Gpu;

/// <summary>How far the card got with a pass. Unknown: the card has no pass markers.</summary>
public enum GpuPassState { Unknown, NotStarted, Running, Finished }

/// <summary>A pass of a frame the card had not finished.</summary>
public readonly record struct GpuLostPass(long Frame, string Pass, GpuPassState State);

/// <summary>What is known when the device is lost: for the log, and for the game's problem report (E15).</summary>
public sealed record GpuLostReport(string Reason, GpuAdapterInfo Card, string? Fault, long Frame, IReadOnlyList<GpuLostPass> Passes,
    IReadOnlyList<GpuOwnerMemory> Memory, IReadOnlyList<string> Breadcrumbs)
{
    /// <summary>The passes that were running; without markers, all those not known to be finished.</summary>
    public IEnumerable<string> Suspects => Passes.Where(p => p.State is GpuPassState.Running or GpuPassState.Unknown).Select(p => p.Pass);

    public string ToText()
    {
        var text = new StringBuilder();
        text.AppendLine($"GRAPHICS DEVICE LOST: {Reason}");
        text.AppendLine($"card: {Card.Name} ({Card.Kind}), Vulkan {Card.ApiVersion}, driver {Card.Driver}");
        if (Fault != null) text.AppendLine($"the driver says: {Fault}");
        text.AppendLine($"frame {Frame}; passes of the frames not finished:");
        foreach (GpuLostPass pass in Passes) text.AppendLine($"  frame {pass.Frame}: {pass.Pass}: {Say(pass.State)}");
        text.AppendLine("memory by owner:");
        foreach (GpuOwnerMemory owner in Memory) text.AppendLine(FormattableString.Invariant($"  {owner.Owner}: {owner.Bytes / 1048576.0:0.00} MB in {owner.Allocations}"));
        text.AppendLine("last events:");
        foreach (string crumb in Breadcrumbs) text.AppendLine("  " + crumb);
        return text.ToString();
    }

    static string Say(GpuPassState state) => state switch
    {
        GpuPassState.Running => "RUNNING", GpuPassState.Finished => "finished", GpuPassState.NotStarted => "not started", _ => "sent",
    };

    /// <summary>A marker holds the number of the last frame that wrote it: at the pass's start, at its end.</summary>
    internal static GpuPassState StateOf(uint frame, uint begun, uint ended) =>
        ended == frame ? GpuPassState.Finished : begun == frame ? GpuPassState.Running : GpuPassState.NotStarted;
}
