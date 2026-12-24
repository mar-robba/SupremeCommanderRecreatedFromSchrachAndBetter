#version 460
// Not a sample: which of the areas of check-depth.vert was drawn last at a pixel, by its depth.
layout(location = 0) out vec4 result;
void main() { result = vec4(gl_FragCoord.z, 0, 0, 1); }
