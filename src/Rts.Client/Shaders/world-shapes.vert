#version 460
#extension GL_GOOGLE_include_directive : require
// The simple shapes of Draw3D: lines some pixels wide, discs that face the camera, triangles. C# twins: VulkanDraw3D.cs, WorldShapes.cs.
#include "view.glsl"
struct WorldShape { vec3 a; uint colour; vec3 b; float radius; vec3 c; uint kind; };
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer WorldShapeRows { WorldShape rows[]; };
layout(push_constant) uniform WorldShapeParameters { View view; WorldShapeRows shapes; vec2 size; float lineWidth; };
layout(location = 0) noperspective out vec2 fromMiddle; // pixels
layout(location = 1) flat out float reach;              // how far the colour goes from the middle, pixels
layout(location = 2) flat out vec4 colour;
const uint Line = 0, Disc = 1, Triangle = 2, Through = 4;

// What lies behind the near plane is cut off here: divided by its distance it would lie on the wrong side of the screen.
vec4 Before(vec4 end, vec4 other) { return end.w >= end.z ? end : mix(end, other, (end.z - end.w) / (other.w - end.w)); }

void main() {
    WorldShape shape = shapes.rows[gl_InstanceIndex];
    const vec2 Corner[6] = vec2[6](vec2(-1, -1), vec2(-1, 1), vec2(1, 1), vec2(-1, -1), vec2(1, 1), vec2(1, -1));
    vec2 corner = Corner[gl_VertexIndex];
    uint kind = shape.kind & 3;
    colour = unpackUnorm4x8(shape.colour);
    fromMiddle = vec2(0);
    reach = 1;
    gl_Position = vec4(0);
    vec3 a = FromCamera(view, shape.a);
    if (kind == Line) {
        vec4 first = ToScreen(view, a), second = ToScreen(view, FromCamera(view, shape.b));
        if (first.w < first.z && second.w < second.z) return;
        vec4 from = Before(first, second), to = Before(second, first);
        vec2 along = (to.xy / to.w - from.xy / from.w) * size;
        along = length(along) > 1e-3 ? normalize(along) : vec2(1, 0);
        reach = lineWidth / 2;
        fromMiddle.x = corner.y * (reach + 1);
        gl_Position = corner.x < 0 ? from : to;
        gl_Position.xy += vec2(-along.y, along.x) * fromMiddle.x * 2 / size * gl_Position.w;
    } else if (kind == Disc) {
        float away = length(a), nearest = ToScreen(view, a).w - shape.radius;
        if (nearest <= 0 || shape.radius <= 0) return;
        vec3 right = normalize(cross(a, vec3(view.toScreen[0][1], view.toScreen[1][1], view.toScreen[2][1]))), up = cross(right, a / away);
        reach = shape.radius / away * length(vec3(view.toScreen[0][1], view.toScreen[1][1], view.toScreen[2][1])) * size.y / 2;
        float seen = max(reach, 1);
        fromMiddle = corner * (seen + 1);
        gl_Position = ToScreen(view, a + (right * corner.x + up * corner.y) * shape.radius * (seen + 1) / reach);
        gl_Position.z *= gl_Position.w / nearest; // as near as the sphere's nearest point
        reach = seen;
    } else {
        gl_Position = ToScreen(view, gl_VertexIndex == 0 ? a : FromCamera(view, gl_VertexIndex == 1 ? shape.b : shape.c)); // the second three: no area
    }
    gl_Position.z = (shape.kind & Through) != 0 ? gl_Position.w : gl_Position.z * 1.002; // as the deposits: the far ground has larger triangles than the map
}
