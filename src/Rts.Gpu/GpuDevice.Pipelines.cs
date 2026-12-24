using System.Diagnostics;
using Vortice.Vulkan;

namespace Rts.Gpu;

/// <summary>
/// Pipelines, made while the program loads, one after the other: gpu.md "Pipelines" has the measure against several
/// threads. All share one layout: 128 bytes of parameters and the table of textures. What the driver compiled is kept in a
/// file between runs (<see cref="PipelineFile"/>).
/// </summary>
public sealed unsafe partial class GpuDevice
{
    /// <summary>What every Vulkan driver guarantees.</summary>
    public const int MaxPushBytes = 128;
    internal const VkShaderStageFlags AllStages = VkShaderStageFlags.Vertex | VkShaderStageFlags.Fragment | VkShaderStageFlags.Compute;

    readonly HandlePool<PipelineRecord> _pipelines = new("pipeline");
    internal VkPipelineLayout PipelineLayout;
    VkPipelineCache _compiled;
    PipelineFile? _pipelineFile;
    bool _loaded;

    void StartPipelines(string? folder)
    {
        if (folder != null) _pipelineFile = new PipelineFile(folder, _adapter.Vendor, _adapter.Device, _adapter.PipelineDriver, text => _instance.Say(GpuSeverity.Warning, text));
        byte[] kept = _pipelineFile?.Load() ?? [];
        fixed (byte* p = kept)
        {
            var start = new VkPipelineCacheCreateInfo { initialDataSize = (nuint)kept.Length, pInitialData = p };
            Check(Api.vkCreatePipelineCache(&start, out _compiled), "vkCreatePipelineCache");
        }
        var push = new VkPushConstantRange { stageFlags = AllStages, offset = 0, size = MaxPushBytes };
        VkDescriptorSetLayout layout = _setLayout;
        var info = new VkPipelineLayoutCreateInfo { setLayoutCount = 1, pSetLayouts = &layout, pushConstantRangeCount = 1, pPushConstantRanges = &push };
        Check(Api.vkCreatePipelineLayout(&info, out PipelineLayout), "vkCreatePipelineLayout");
    }

    /// <summary>Compiles a pipeline, or finds it in the file of the last run. After <see cref="EndLoading"/> it is a Warning: the picture stops for it.</summary>
    public PipelineHandle CreatePipeline(GpuPipeline pipeline)
    {
        Enter();
        long start = Stopwatch.GetTimestamp();
        var record = new PipelineRecord
        {
            Made = pipeline, Pipeline = Compile(pipeline),
            TakesParameters = new[] { pipeline.Vertex, pipeline.Fragment, pipeline.Compute }.Any(s => s?.TakesParameters() == true),
        };
        if (_loaded) _instance.Say(GpuSeverity.Warning, $"pipeline '{pipeline.Name}' was made after loading: {Stopwatch.GetElapsedTime(start).TotalMilliseconds:0.0} ms");
        var (index, generation) = _pipelines.Add(record);
        return new PipelineHandle(index, generation);
    }

    /// <summary>Loading again, for a tool that brings pipelines of its own after the frame made the game's: no Warning until the next <see cref="EndLoading"/>.</summary>
    public void BeginLoading() => _loaded = false;

    /// <summary>Loading is over: every pipeline is made. Keeps them in the file for the next start.</summary>
    public void EndLoading()
    {
        Enter();
        _loaded = true;
        if (_pipelineFile == null) return;
        nuint size;
        Check(Api.vkGetPipelineCacheData(_compiled, &size, null), "vkGetPipelineCacheData");
        byte[] data = new byte[size];
        fixed (byte* p = data) Check(Api.vkGetPipelineCacheData(_compiled, &size, p), "vkGetPipelineCacheData");
        _pipelineFile.Save(data);
    }

    /// <summary>
    /// Shaders changed while the program runs: every pipeline that has one of these names is made again under its handle; the
    /// old one ends with its frames. All or nothing: a pipeline that cannot be made throws and leaves the old ones.
    /// </summary>
    /// <returns>How many pipelines were made again.</returns>
    public int ReplaceShaders(IReadOnlyList<GpuShader> shaders)
    {
        Enter();
        GpuShader? Now(GpuShader? old) => old == null ? null : shaders.FirstOrDefault(s => s.Name == old.Name) ?? old;
        var made = new List<(PipelineRecord Record, GpuPipeline With, VkPipeline Pipeline)>();
        try
        {
            foreach (PipelineRecord record in _pipelines.Live)
            {
                GpuPipeline with = record.Made with { Vertex = Now(record.Made.Vertex), Fragment = Now(record.Made.Fragment), Compute = Now(record.Made.Compute) };
                if (with != record.Made) made.Add((record, with, Compile(with)));
            }
        }
        catch
        {
            foreach (var one in made) Api.vkDestroyPipeline(one.Pipeline);
            throw;
        }
        foreach (var (record, with, pipeline) in made)
        {
            _dying.Add(new PipelineRecord { Made = record.Made, Pipeline = record.Pipeline, TakesParameters = record.TakesParameters });
            (record.Made, record.Pipeline) = (with, pipeline);
        }
        return made.Count;
    }

    VkPipeline Compile(GpuPipeline made)
    {
        bool draws = made is { Vertex: not null, Compute: null }, fits = (made.Color.HasValue ? made.Fragment != null : made is { Depth: true, DepthKept: false, Blend.Blends: false }) && (made.Depth || !made.DepthKept) && made.Samples is 1 or 4;
        if (draws ? !fits : made is not { Compute: not null, Vertex: null, Fragment: null, Color: null, Depth: false, DepthKept: false, Blend.Blends: false, Samples: 1 })
            throw new GpuException($"pipeline '{made.Name}' neither draws (a vertex shader, with a fragment shader and a color format, or with depth alone and a fragment shader only if it makes holes, 1 or 4 samples) nor computes (a compute shader and nothing else)");
        if (draws && made.Color == null && made.Fragment?.HasOutput() == true)
            throw new GpuException($"pipeline '{made.Name}' has no color format, and its fragment shader '{made.Fragment.Name}' gives a color");
        VkFormat format = made.Color is { } color ? Native(color) : VkFormat.Undefined;
        VkShaderModule first = Module(made.Vertex ?? made.Compute!), second = default;
        VkResult result;
        VkPipeline pipeline;
        try
        {
            if (made.Fragment != null) second = Module(made.Fragment);
            result = draws ? CompileDrawing(made, first, second, format, &pipeline) : CompileCompute(first, &pipeline);
        }
        finally
        {
            Api.vkDestroyShaderModule(first);
            if (second.IsNotNull) Api.vkDestroyShaderModule(second);
        }
        Check(result, $"pipeline '{made.Name}'");
        Name(VkObjectType.Pipeline, pipeline.Handle, made.Name);
        return pipeline;
    }

    VkResult CompileDrawing(GpuPipeline made, VkShaderModule vertexModule, VkShaderModule fragmentModule, VkFormat format, VkPipeline* pipeline)
    {
        fixed (byte* main = "main\0"u8)
        {
            var stages = stackalloc VkPipelineShaderStageCreateInfo[2];
            stages[0] = new VkPipelineShaderStageCreateInfo { stage = VkShaderStageFlags.Vertex, module = vertexModule, pName = main };
            stages[1] = new VkPipelineShaderStageCreateInfo { stage = VkShaderStageFlags.Fragment, module = fragmentModule, pName = main };
            var vertexInput = new VkPipelineVertexInputStateCreateInfo();
            var assembly = new VkPipelineInputAssemblyStateCreateInfo { topology = VkPrimitiveTopology.TriangleList };
            var viewport = new VkPipelineViewportStateCreateInfo { viewportCount = 1, scissorCount = 1 };
            var raster = new VkPipelineRasterizationStateCreateInfo { polygonMode = VkPolygonMode.Fill, cullMode = made.FrontOnly ? VkCullModeFlags.Back : VkCullModeFlags.None, frontFace = VkFrontFace.CounterClockwise, lineWidth = 1 };
            var samples = new VkPipelineMultisampleStateCreateInfo { rasterizationSamples = (VkSampleCountFlags)made.Samples };
            var depthState = new VkPipelineDepthStencilStateCreateInfo { depthTestEnable = made.Depth, depthWriteEnable = made.Depth && !made.DepthKept, depthCompareOp = made.DepthKept ? VkCompareOp.GreaterOrEqual : VkCompareOp.Greater };
            var target = new VkPipelineColorBlendAttachmentState
            {
                colorWriteMask = VkColorComponentFlags.All, blendEnable = made.Blend.Blends,
                srcColorBlendFactor = made.Blend.Source, dstColorBlendFactor = VkBlendFactor.OneMinusSrcAlpha,
                srcAlphaBlendFactor = VkBlendFactor.One, dstAlphaBlendFactor = VkBlendFactor.OneMinusSrcAlpha,
            };
            uint colors = made.Color.HasValue ? 1u : 0u;
            var blend = new VkPipelineColorBlendStateCreateInfo { attachmentCount = colors, pAttachments = &target };
            var changing = stackalloc VkDynamicState[2] { VkDynamicState.Viewport, VkDynamicState.Scissor };
            var dynamic = new VkPipelineDynamicStateCreateInfo { dynamicStateCount = 2, pDynamicStates = changing };
            var rendering = new VkPipelineRenderingCreateInfo
            {
                colorAttachmentCount = colors, pColorAttachmentFormats = &format, depthAttachmentFormat = made.Depth ? VkFormat.D32Sfloat : VkFormat.Undefined,
            };
            var info = new VkGraphicsPipelineCreateInfo
            {
                pNext = &rendering, stageCount = made.Fragment != null ? 2u : 1u, pStages = stages, pVertexInputState = &vertexInput, pInputAssemblyState = &assembly,
                pViewportState = &viewport, pRasterizationState = &raster, pMultisampleState = &samples, pDepthStencilState = &depthState,
                pColorBlendState = &blend, pDynamicState = &dynamic, layout = PipelineLayout,
            };
            return Api.vkCreateGraphicsPipelines(_compiled, 1, &info, pipeline);
        }
    }

    VkResult CompileCompute(VkShaderModule module, VkPipeline* pipeline)
    {
        fixed (byte* main = "main\0"u8)
        {
            var info = new VkComputePipelineCreateInfo
            {
                stage = new VkPipelineShaderStageCreateInfo { stage = VkShaderStageFlags.Compute, module = module, pName = main }, layout = PipelineLayout,
            };
            return Api.vkCreateComputePipelines(_compiled, 1, &info, pipeline);
        }
    }

    VkShaderModule Module(GpuShader shader)
    {
        fixed (uint* p = shader.Words)
        {
            var info = new VkShaderModuleCreateInfo { codeSize = (nuint)shader.Words.Length * 4, pCode = p };
            Check(Api.vkCreateShaderModule(&info, out VkShaderModule module), $"shader '{shader.Name}'");
            return module;
        }
    }

    void EndPipelines()
    {
        Api.vkDestroyPipelineCache(_compiled);
        Api.vkDestroyPipelineLayout(PipelineLayout);
    }
}
