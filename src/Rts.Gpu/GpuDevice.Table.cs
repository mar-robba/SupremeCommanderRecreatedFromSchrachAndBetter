using Vortice.Vulkan;

namespace Rts.Gpu;

/// <summary>
/// The table of textures and samplers: one descriptor set for the whole device, bound once a frame; a shader finds a texture
/// by its number (Shaders/table.glsl). A number is given back when no frame uses its texture any more, so the entry of a
/// frame in flight never changes.
/// </summary>
public sealed unsafe partial class GpuDevice
{
    internal const int MaxTextures = 4096, MaxSamplers = 64;

    VkDescriptorSetLayout _setLayout;
    VkDescriptorPool _tablePool;
    internal VkDescriptorSet Table;
    readonly Numbers _textureNumbers = new("textures", MaxTextures), _samplerNumbers = new("samplers", MaxSamplers);

    /// <summary>0 is never given: a parameter nobody filled names nothing.</summary>
    sealed class Numbers(string what, int count)
    {
        readonly Stack<uint> _free = new();
        uint _next = 1;
        public uint Take() => _free.TryPop(out uint number) ? number : _next < count ? _next++ : throw new GpuException($"more than {count - 1} {what} at a time");
        public void Back(uint number) { if (number != 0) _free.Push(number); }
    }

    void StartTable()
    {
        const VkDescriptorBindingFlags free = VkDescriptorBindingFlags.UpdateAfterBind | VkDescriptorBindingFlags.PartiallyBound | VkDescriptorBindingFlags.UpdateUnusedWhilePending;
        var bindings = stackalloc VkDescriptorSetLayoutBinding[2];
        bindings[0] = new VkDescriptorSetLayoutBinding { binding = 0, descriptorType = VkDescriptorType.SampledImage, descriptorCount = MaxTextures, stageFlags = AllStages };
        bindings[1] = new VkDescriptorSetLayoutBinding { binding = 1, descriptorType = VkDescriptorType.Sampler, descriptorCount = MaxSamplers, stageFlags = AllStages };
        var flags = stackalloc VkDescriptorBindingFlags[2] { free, free };
        var flagInfo = new VkDescriptorSetLayoutBindingFlagsCreateInfo { bindingCount = 2, pBindingFlags = flags };
        var info = new VkDescriptorSetLayoutCreateInfo { pNext = &flagInfo, flags = VkDescriptorSetLayoutCreateFlags.UpdateAfterBindPool, bindingCount = 2, pBindings = bindings };
        Check(Api.vkCreateDescriptorSetLayout(&info, out _setLayout), "vkCreateDescriptorSetLayout");
        var sizes = stackalloc VkDescriptorPoolSize[2];
        sizes[0] = new VkDescriptorPoolSize { type = VkDescriptorType.SampledImage, descriptorCount = MaxTextures };
        sizes[1] = new VkDescriptorPoolSize { type = VkDescriptorType.Sampler, descriptorCount = MaxSamplers };
        var pool = new VkDescriptorPoolCreateInfo { flags = VkDescriptorPoolCreateFlags.UpdateAfterBind, maxSets = 1, poolSizeCount = 2, pPoolSizes = sizes };
        Check(Api.vkCreateDescriptorPool(&pool, out _tablePool), "vkCreateDescriptorPool");
        VkDescriptorSetLayout layout = _setLayout;
        var allocate = new VkDescriptorSetAllocateInfo { descriptorPool = _tablePool, descriptorSetCount = 1, pSetLayouts = &layout };
        VkDescriptorSet table;
        Check(Api.vkAllocateDescriptorSets(&allocate, &table), "vkAllocateDescriptorSets");
        Table = table;
    }

    void Enlist(TextureRecord texture)
    {
        texture.Number = _textureNumbers.Take();
        Write(0, texture.Number, VkDescriptorType.SampledImage, new VkDescriptorImageInfo { imageView = texture.View, imageLayout = VkImageLayout.ShaderReadOnlyOptimal });
    }

    void Enlist(SamplerRecord sampler)
    {
        sampler.Number = _samplerNumbers.Take();
        Write(1, sampler.Number, VkDescriptorType.Sampler, new VkDescriptorImageInfo { sampler = sampler.Sampler });
    }

    void Write(uint binding, uint number, VkDescriptorType type, VkDescriptorImageInfo entry)
    {
        var write = new VkWriteDescriptorSet { dstSet = Table, dstBinding = binding, dstArrayElement = number, descriptorCount = 1, descriptorType = type, pImageInfo = &entry };
        Api.vkUpdateDescriptorSets(1, &write, 0, null);
    }

    /// <summary>The number shaders read this texture by, for its whole life. Only of a texture filled by upload: a target's comes from the pass that declares it.</summary>
    public uint NumberOf(TextureHandle texture)
    {
        TextureRecord record = Get(texture);
        if (record.Use != GpuTextureUse.Sampled) throw new GpuException($"'{record.Name}' is a target: GpuCommands.NumberOf gives its number to a pass that declares it");
        if (record.Last == GpuUse.Undefined) throw new GpuException($"the number of texture '{record.Name}', and nothing was written into it");
        return record.Number;
    }

    public uint NumberOf(SamplerHandle sampler) => Get(sampler).Number;

    void EndTable()
    {
        Api.vkDestroyDescriptorPool(_tablePool);
        Api.vkDestroyDescriptorSetLayout(_setLayout);
    }
}
