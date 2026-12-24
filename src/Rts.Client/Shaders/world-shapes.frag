#version 460
layout(location = 0) noperspective in vec2 fromMiddle;
layout(location = 1) flat in float reach;
layout(location = 2) flat in vec4 colour;
layout(location = 0) out vec4 result;
void main() { result = vec4(colour.rgb, colour.a * clamp(reach + 0.5 - length(fromMiddle), 0, 1)); }
