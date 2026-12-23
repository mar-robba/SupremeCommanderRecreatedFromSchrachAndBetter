// (VK4) One shape of the interface: the twin of FlatShape in Backend/Vulkan/VulkanDraw2D.cs, which says what a, b and the kinds hold.
#extension GL_EXT_buffer_reference : require
struct FlatShape { vec4 a; vec4 b; uint first; uint second; uint kind; uint picture; };
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer FlatShapes { FlatShape shapes[]; };
layout(push_constant) uniform FlatParameters {
    FlatShapes stream;
    vec2 size;      // of the window, in its pixels
    float scale;    // pixels of the card in one of the window
    uint nearest, smoothing, clamped;
};
const uint Box = 0, BoxAcross = 1, Fan = 2, Triangle = 3, Poly = 4, Ring = 5, Line = 6, Picture = 7, PictureNearest = 8, PictureClamped = 9, Letter = 10, FogOfMinimap = 11;
