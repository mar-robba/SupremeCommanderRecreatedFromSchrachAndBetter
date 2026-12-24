#version 460
// Not a sample: a shadow map for IncludeTests, its left half at depth 0.5, nothing on the right; for PassTests two more, one instance each:
// the whole target at depth 0, its upper half at depth 0.75.
const vec4 Areas[3] = vec4[3](vec4(-1, -1, 0, 1), vec4(-1, -1, 1, 1), vec4(-1, -1, 1, 0));
void main() {
    vec4 area = Areas[gl_InstanceIndex];
    vec2 corner = vec2[6](vec2(0, 0), vec2(1, 0), vec2(1, 1), vec2(0, 0), vec2(1, 1), vec2(0, 1))[gl_VertexIndex];
    gl_Position = vec4(mix(area.xy, area.zw, corner), vec3(0.5, 0, 0.75)[gl_InstanceIndex], 1);
}
