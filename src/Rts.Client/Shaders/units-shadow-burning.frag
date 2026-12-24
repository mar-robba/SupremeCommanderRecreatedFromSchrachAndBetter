#version 460
#include "units-pass.glsl"
#include "units-holes.glsl"
layout(location = 0) in vec3 inModel;
layout(location = 1) flat in float gone;
void main() { if (Left(sky, inModel, gone) < 0) discard; }
