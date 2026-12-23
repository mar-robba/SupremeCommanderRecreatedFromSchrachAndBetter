using Vortice.Vulkan;

namespace Rts.Gpu;

internal sealed class PipelineRecord
{
    public required string Name;
    public VkPipeline Pipeline;
    public bool Compute;
}

/// <summary>
/// Pipelines, as plain as the samples need. All share one layout: 128 bytes of parameters and the table of textures.
/// </summary>
public sealed unsafe partial class GpuDevice
{
    /// <summary>What every Vulkan driver guarantees.</summary>
    public const int MaxPushBytes = 128;
    internal const VkShaderStageFlags AllStages = VkShaderStageFlags.Vertex | VkShaderStageFlags.Fragment | VkShaderStageFlags.Compute;

    readonly HandlePool<PipelineRecord> _pipelines = new("pipeline");
    internal VkPipelineLayout PipelineLayout;

    void StartPipelines()
    {
        var push = new VkPushConstantRange { stageFlags = AllStages, offset = 0, size = MaxPushBytes };
        VkDescriptorSetLayout layout = _setLayout;
        var info = new VkPipelineLayoutCreateInfo { setLayoutCount = 1, pSetLayouts = &layout, pushConstantRangeCount = 1, pPushConstantRanges = &push };
        Check(Api.vkCreatePipelineLayout(&info, out PipelineLayout), "vkCreatePipelineLayout");
    }

    /// <summary>A pipeline that draws triangles without culling or blending; with depth, the nearer (greater) wins.</summary>
    public PipelineHandle CreatePipeline(string name, ReadOnlySpan<byte> vertex, ReadOnlySpan<byte> fragment, GpuFormat color, bool depth = false)
    {
        Enter();
        VkFormat format = Native(color);
        VkShaderModule vertexModule = Module(vertex, name), fragmentModule;
        try { fragmentModule = Module(fragment, name); }
        catch
        {
            Api.vkDestroyShaderModule(vertexModule);
            throw;
        }
        fixed (byte* main = "main\0"u8)
        {
            var stages = stackalloc VkPipelineShaderStageCreateInfo[2];
            stages[0] = new VkPipelineShaderStageCreateInfo { stage = VkShaderStageFlags.Vertex, module = vertexModule, pName = main };
            stages[1] = new VkPipelineShaderStageCreateInfo { stage = VkShaderStageFlags.Fragment, module = fragmentModule, pName = main };
            var vertexInput = new VkPipelineVertexInputStateCreateInfo();
            var assembly = new VkPipelineInputAssemblyStateCreateInfo { topology = VkPrimitiveTopology.TriangleList };
            var viewport = new VkPipelineViewportStateCreateInfo { viewportCount = 1, scissorCount = 1 };
            var raster = new VkPipelineRasterizationStateCreateInfo { polygonMode = VkPolygonMode.Fill, cullMode = VkCullModeFlags.None, lineWidth = 1 };
            var samples = new VkPipelineMultisampleStateCreateInfo { rasterizationSamples = VkSampleCountFlags.Count1 };
            var depthState = new VkPipelineDepthStencilStateCreateInfo { depthTestEnable = depth, depthWriteEnable = depth, depthCompareOp = VkCompareOp.Greater };
            var target = new VkPipelineColorBlendAttachmentState { colorWriteMask = VkColorComponentFlags.All };
            var blend = new VkPipelineColorBlendStateCreateInfo { attachmentCount = 1, pAttachments = &target };
            var changing = stackalloc VkDynamicState[2] { VkDynamicState.Viewport, VkDynamicState.Scissor };
            var dynamic = new VkPipelineDynamicStateCreateInfo { dynamicStateCount = 2, pDynamicStates = changing };
            var rendering = new VkPipelineRenderingCreateInfo
            {
                colorAttachmentCount = 1, pColorAttachmentFormats = &format, depthAttachmentFormat = depth ? VkFormat.D32Sfloat : VkFormat.Undefined,
            };
            var info = new VkGraphicsPipelineCreateInfo
            {
                pNext = &rendering, stageCount = 2, pStages = stages, pVertexInputState = &vertexInput, pInputAssemblyState = &assembly,
                pViewportState = &viewport, pRasterizationState = &raster, pMultisampleState = &samples, pDepthStencilState = &depthState,
                pColorBlendState = &blend, pDynamicState = &dynamic, layout = PipelineLayout,
            };
            VkPipeline pipeline;
            VkResult result = Api.vkCreateGraphicsPipelines(VkPipelineCache.Null, 1, &info, &pipeline);
            Api.vkDestroyShaderModule(vertexModule);
            Api.vkDestroyShaderModule(fragmentModule);
            return AddPipeline(result, pipeline, name, compute: false);
        }
    }

    public PipelineHandle CreateComputePipeline(string name, ReadOnlySpan<byte> compute)
    {
        Enter();
        VkShaderModule module = Module(compute, name);
        fixed (byte* main = "main\0"u8)
        {
            var info = new VkComputePipelineCreateInfo
            {
                stage = new VkPipelineShaderStageCreateInfo { stage = VkShaderStageFlags.Compute, module = module, pName = main }, layout = PipelineLayout,
            };
            VkPipeline pipeline;
            VkResult result = Api.vkCreateComputePipelines(VkPipelineCache.Null, 1, &info, &pipeline);
            Api.vkDestroyShaderModule(module);
            return AddPipeline(result, pipeline, name, compute: true);
        }
    }

    PipelineHandle AddPipeline(VkResult result, VkPipeline pipeline, string name, bool compute)
    {
        Check(result, $"pipeline '{name}'");
        Name(VkObjectType.Pipeline, pipeline.Handle, name);
        var (index, generation) = _pipelines.Add(new PipelineRecord { Name = name, Pipeline = pipeline, Compute = compute });
        return new PipelineHandle(index, generation);
    }

    VkShaderModule Module(ReadOnlySpan<byte> spirv, string name)
    {
        if (spirv.Length == 0 || spirv.Length % 4 != 0) throw new GpuException($"pipeline '{name}': a shader of {spirv.Length} bytes is not SPIR-V");
        // The words must be aligned to four bytes, which an embedded resource does not promise.
        uint[] words = new uint[spirv.Length / 4];
        spirv.CopyTo(System.Runtime.InteropServices.MemoryMarshal.AsBytes(words.AsSpan()));
        fixed (uint* p = words)
        {
            var info = new VkShaderModuleCreateInfo { codeSize = (nuint)spirv.Length, pCode = p };
            Check(Api.vkCreateShaderModule(&info, out VkShaderModule module), $"shader of pipeline '{name}'");
            return module;
        }
    }

    void EndPipelines()
    {
        Api.vkDestroyPipelineLayout(PipelineLayout);
    }
}
