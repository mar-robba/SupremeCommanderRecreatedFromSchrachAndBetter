namespace Rts.Gpu;

/// <summary>A buffer by number. Using it after <see cref="GpuDevice.Destroy(BufferHandle)"/> throws; default names nothing.</summary>
public readonly record struct BufferHandle(uint Index, uint Generation)
{
    public bool IsValid => Generation != 0;
}

/// <summary>A texture by number, a swapchain image included.</summary>
public readonly record struct TextureHandle(uint Index, uint Generation)
{
    public bool IsValid => Generation != 0;
}

public readonly record struct SamplerHandle(uint Index, uint Generation)
{
    public bool IsValid => Generation != 0;
}

public readonly record struct PipelineHandle(uint Index, uint Generation)
{
    public bool IsValid => Generation != 0;
}
