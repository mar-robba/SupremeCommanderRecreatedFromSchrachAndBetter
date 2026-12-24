using System.Numerics;

namespace Rts.Gpu;

/// <summary>What the card uses one pass after the other: a buffer or a texture, with its last use.</summary>
internal abstract class UsedRecord
{
    public required string Name, Owner;

    /// <summary>The use the next barrier starts from. <see cref="GpuUse.Undefined"/>: nothing was written into it yet.</summary>
    public GpuUse Last;
}

/// <summary>
/// A pass while it is declared: what it draws into, reads and writes; then <see cref="Begin"/>, the commands,
/// <see cref="GpuCommands.EndPass"/>. The order of the passes is the order of the code, and the barriers follow from what
/// they declare. With a target it draws, without one it computes. Only what is declared gives its address or number inside
/// the pass (<see cref="GpuCommands.AddressOf"/>, <see cref="GpuCommands.NumberOf"/>).
/// INSIDE a pass there is no barrier: two dispatches, the second reading what the first wrote, are two passes.
/// </summary>
public sealed class GpuPass
{
    readonly GpuDevice _device;
    readonly GpuCommands _commands;
    internal readonly List<(UsedRecord Record, GpuUse Use, bool Discards)> Uses = [];
    internal string Name = "";
    internal TextureRecord? ColorTarget, DepthTarget, ResolveTarget, DepthResolveTarget;
    internal Vector4? ColorClear;
    internal bool DepthClear, DepthOnlyTested;

    internal GpuPass(GpuDevice device, GpuCommands commands) => (_device, _commands) = (device, commands);

    internal GpuPass Restart(string name)
    {
        Uses.Clear();
        (Name, ColorTarget, DepthTarget, ResolveTarget, DepthResolveTarget, DepthOnlyTested) = (name, null, null, null, null, false);
        return this;
    }

    /// <summary>
    /// The picture it draws into. A null clear keeps what the picture holds. A target of 4 samples ends at the pass that
    /// resolves it: <paramref name="resolve"/> gets the mean of the samples of each pixel, and what the target held is gone.
    /// </summary>
    public GpuPass Color(TextureHandle texture, Vector4? clear, TextureHandle? resolve = null)
    {
        StillDeclared();
        if (ColorTarget != null) throw new GpuException($"pass '{Name}' has two color targets");
        (ColorTarget, ColorClear) = (_device.Get(texture), clear);
        Declare(Usable(ColorTarget, GpuTextureUse.ColorTarget), GpuUse.ColorTarget, discards: clear != null);
        if (resolve is not { } single) return this;
        return Declare(ResolveTarget = Resolvable(ColorTarget, Usable(_device.Get(single), GpuTextureUse.ColorTarget)), GpuUse.ColorTarget, discards: true);
    }

    TextureRecord Resolvable(TextureRecord from, TextureRecord to) =>
        from.Samples > 1 && to.Samples == 1 && (from.Format, from.Width, from.Height) == (to.Format, to.Width, to.Height) ? to
            : throw new GpuException($"pass '{Name}' cannot resolve '{from.Name}' into '{to.Name}': it goes from 4 samples to 1, in the same format and size");

    /// <summary>
    /// Its depth. Reversed: cleared to 0 (far), nearer is greater. A depth of 4 samples ends at the pass that resolves it, like a color:
    /// <paramref name="resolve"/> gets the farthest of the samples of each pixel, or the first where the card cannot choose. So at the edge of what
    /// is solid counts what lies behind it, and nothing blended later leaves a rim round it.
    /// </summary>
    public GpuPass Depth(TextureHandle texture, bool clear = true, TextureHandle? resolve = null)
    {
        OneDepth(texture);
        DepthClear = clear;
        Declare(Usable(DepthTarget!, GpuTextureUse.DepthTarget), resolve == null ? GpuUse.DepthTarget : GpuUse.DepthResolve, discards: clear);
        if (resolve is not { } single) return this;
        return Declare(DepthResolveTarget = Resolvable(DepthTarget!, Usable(_device.Get(single), GpuTextureUse.DepthTarget)), GpuUse.DepthResolve, discards: true);
    }

    /// <summary>
    /// The depth of an earlier pass, which hides what this one draws and stays as it was; the shaders may read it too
    /// (<see cref="GpuCommands.NumberOf"/>). Its pipelines are made with <see cref="GpuPipeline.DepthKept"/>.
    /// </summary>
    public GpuPass Behind(TextureHandle texture)
    {
        OneDepth(texture);
        (DepthClear, DepthOnlyTested) = (false, true);
        return Declare(Usable(DepthTarget!, GpuTextureUse.DepthTarget | GpuTextureUse.Sampled), GpuUse.Sampled);
    }

    void OneDepth(TextureHandle texture)
    {
        StillDeclared();
        if (DepthTarget != null) throw new GpuException($"pass '{Name}' has two depth targets");
        DepthTarget = _device.Get(texture);
    }

    /// <summary>A target of an earlier pass, read with a sampler. A texture filled by upload needs no declaration.</summary>
    public GpuPass Reads(TextureHandle texture) => Declare(Usable(_device.Get(texture), GpuTextureUse.Sampled), GpuUse.Sampled);

    public GpuPass Reads(BufferHandle buffer) => Declare(_device.Get(buffer), GpuUse.ShaderRead);

    /// <summary>The corners of this pass's indexed draws, 32 bits each (<see cref="GpuCommands.BindIndices"/>).</summary>
    public GpuPass Indices(BufferHandle buffer) => Declare(_device.Get(buffer), GpuUse.IndexInput);

    /// <summary>The draws of this pass's indirect calls, rows of <see cref="IndexedDraw"/> (<see cref="GpuCommands.DrawIndexedIndirect"/>).</summary>
    public GpuPass Draws(BufferHandle buffer) => Declare(_device.Get(buffer), GpuUse.IndirectRead);

    /// <summary>A buffer that shaders of this pass write, and may read. Only a pass that computes: no card is asked to write from a draw.</summary>
    public GpuPass Writes(BufferHandle buffer) => Declare(_device.Get(buffer), GpuUse.ComputeWrite);

    public void Begin() => _commands.Begin(this);

    /// <summary>A pass declares a resource once, so it has one use of it at most.</summary>
    internal GpuUse? UseOf(UsedRecord record)
    {
        foreach (var one in Uses)
            if (one.Record == record) return one.Use;
        return null;
    }

    /// <summary>Between Pass and Begin only: a use named later would give its address or number, and no barrier. The object is the same for every pass of the device.</summary>
    void StillDeclared()
    {
        if (!_commands.Declaring) throw new GpuException($"pass '{Name}' is not being declared any more: targets and uses are named between Pass and Begin");
    }

    TextureRecord Usable(TextureRecord texture, GpuTextureUse use) =>
        (texture.Use & use) == use ? texture : throw new GpuException($"pass '{Name}': texture '{texture.Name}' was not made as {use}");

    GpuPass Declare(UsedRecord record, GpuUse use, bool discards = false)
    {
        StillDeclared();
        if (use is GpuUse.ShaderRead or GpuUse.IndexInput && UseOf(record) == use) return this; // two parts of the pass read the same buffer: units and wrecks one pool of models
        if (UseOf(record) != null) throw new GpuException($"pass '{Name}' declares '{record.Name}' twice (Writes reads too; a target is not read by its own pass)");
        if (record is TextureRecord { Ended: true } && !discards) throw new GpuException($"pass '{Name}' needs what '{record.Name}' holds, and that ended where it was resolved");
        if (record.Last == GpuUse.Undefined && !discards && use != GpuUse.ComputeWrite) throw new GpuException($"pass '{Name}' needs what '{record.Name}' holds, and nothing was written into it");
        Uses.Add((record, use, discards));
        return this;
    }
}
