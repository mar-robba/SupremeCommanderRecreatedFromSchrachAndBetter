// The one vertex shader of the proof scene. SHADOW: seen from the sun, depth alone. MATRIX: the pose the processor calculated.
#include "proof.glsl"
#ifndef SHADOW
layout(location = 0) out vec3 place;
layout(location = 1) out vec3 normal;
layout(location = 2) out vec3 color;
#endif
void main() {
    ProofVertex corner = corners.vertices[gl_VertexIndex];
    vec4 inModel = vec4(corner.x, corner.y, corner.z, 1);
    vec3 n = unpackSnorm4x8(corner.normal).xyz;
#ifdef MATRIX
    ProofMatrix pose = matrices.matrices[gl_InstanceIndex];
    vec3 fromCamera = vec3(dot(pose.x, inModel), dot(pose.y, inModel), dot(pose.z, inModel));
    n = normalize(vec3(dot(pose.x.xyz, n), dot(pose.y.xyz, n), dot(pose.z.xyz, n)));
    vec3 tint = pose.tint.rgb;
#else
    UnitRow pose = Between(view, before.rows[gl_InstanceIndex], now.rows[gl_InstanceIndex]);
    vec3 fromCamera = Placed(pose, inModel.xyz);
    n = Turned(pose.rotation, n);
    vec3 tint = unpackUnorm4x8(pose.tint).rgb;
#endif
#ifdef SHADOW
    gl_Position = sun.toShadow * vec4(fromCamera, 1);
#else
    gl_Position = ToScreen(view, fromCamera);
    place = fromCamera;
    normal = n;
    color = unpackUnorm4x8(corner.color).rgb * tint;
#endif
}
