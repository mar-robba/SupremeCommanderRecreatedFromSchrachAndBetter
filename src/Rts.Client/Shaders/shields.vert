#version 460
#extension GL_GOOGLE_include_directive : require
// A dome becomes the smallest upright square of the screen that holds it, at the depth of its nearest point: what stands wholly before the dome hides it early.
#include "view.glsl"
#include "fog.glsl"
#include "ground.glsl"
#include "shields.glsl"
layout(location = 0) out vec3 ray; // 1 long along the middle of the view
layout(location = 1) flat out uint dome;

void main() {
    ShieldRow row = shields.rows[gl_InstanceIndex];
    dome = gl_InstanceIndex;
    const vec2 Corner[6] = vec2[6](vec2(0, 0), vec2(0, 1), vec2(1, 1), vec2(0, 0), vec2(1, 1), vec2(1, 0));
    // The rows x, y and w of the matrix that takes the ball of radius 1 to the screen.
    vec4 middle = ToScreen(view, FromCamera(view, row.center));
    vec3 radii = Radii(row);
    mat3 turn = mat3(view.toScreen);
    vec3 x = vec3(turn[0][0], turn[1][0], turn[2][0]) * radii, y = vec3(turn[0][1], turn[1][1], turn[2][1]) * radii;
    vec3 w = vec3(view.toScreen[0][3], view.toScreen[1][3], view.toScreen[2][3]) * radii;
    float near = view.toScreen[3][2], nearest = middle.w - length(w);
    vec2 low = vec2(-1), high = vec2(1);
    if (middle.w + length(w) < near) high = low; // behind the camera
    else if (nearest > near) {
        // An upright line of the screen touches the ball where a plane through the camera does: at the two roots of a x^2 - 2 b x + c.
        float a = middle.w * middle.w - dot(w, w);
        vec2 b = middle.xy * middle.w - vec2(dot(x, w), dot(y, w)), c = middle.xy * middle.xy - vec2(dot(x, x), dot(y, y));
        vec2 root = sqrt(max(vec2(0), b * b - a * c));
        low = max(low, (b - root) / a);
        high = max(low, min(high, (b + root) / a));
    }
    vec2 place = mix(low, high, Corner[gl_VertexIndex]);
    ray = Ray(view, place);
    gl_Position = vec4(place, near / max(nearest, near), 1);
}
