// The table of textures and samplers by number (src/Rts.Gpu/GpuDevice.Table.cs).
//   texture(FromTable(number, smooth), uv)      also textureLod, textureSize, texelFetch
// The numbers may differ between the instances of one draw: nonuniformEXT is part of the macro, nobody has to think of it.
#extension GL_EXT_nonuniform_qualifier : require
layout(set = 0, binding = 0) uniform texture2D tableOfTextures[];
layout(set = 0, binding = 1) uniform sampler tableOfSamplers[];
#define FromTable(textureNumber, samplerNumber) sampler2D(tableOfTextures[nonuniformEXT(textureNumber)], tableOfSamplers[nonuniformEXT(samplerNumber)])
// With a sampler that compares, for a shadow map: the same table of samplers under its other type.
layout(set = 0, binding = 1) uniform samplerShadow tableOfComparingSamplers[];
#define FromTableCompared(textureNumber, samplerNumber) sampler2DShadow(tableOfTextures[nonuniformEXT(textureNumber)], tableOfComparingSamplers[nonuniformEXT(samplerNumber)])
