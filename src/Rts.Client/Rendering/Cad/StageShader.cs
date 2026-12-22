namespace Rts.Client.Rendering.Cad;

/// <summary>(Track C, G1) The stage's own shader: palette colour, a sun and a sky, a plain ground with a scale grid and the model's flat
/// shadow on it. None of the game's terrain, shadow or fog uniforms: motion and shape are judged here, not the game's look.</summary>
internal static class StageShader
{
    public const string Vertex = """
        #version 330
        in vec3 vertexPosition;
        in vec3 vertexNormal;
        in vec4 vertexColor;
        layout(location = 10) in mat4 instTransform;
        layout(location = 14) in vec4 instData;
        uniform mat4 uViewProj;
        uniform vec3 uSun;
        uniform int uPass; // 0 model, 1 ground, 2 shadow
        out vec3 vPos;
        out vec3 vNormal;
        out vec4 vColor;
        flat out vec4 vData;
        void main()
        {
            vec4 p = instTransform * vec4(vertexPosition, 1.0);
            if (uPass == 2) p.xyz = vec3(p.x - uSun.x / uSun.y * p.y, 0.0, p.z - uSun.z / uSun.y * p.y);
            vPos = p.xyz;
            vNormal = mat3(instTransform) * vertexNormal;
            vColor = vertexColor;
            vData = instData;
            gl_Position = uViewProj * p;
            if (uPass == 2) gl_Position.z -= 1e-4 * gl_Position.w; // the ground is drawn first, at the same height
        }
        """;

    public const string Fragment = """
        #version 330
        in vec3 vPos;
        in vec3 vNormal;
        in vec4 vColor;
        flat in vec4 vData;
        uniform vec3 uSun;
        uniform vec3 uEye;
        uniform vec3 uFocus;   // the model's place on the ground
        uniform vec3 uBack;
        uniform float uLength; // the model's longest side
        uniform float uGrid;   // grid step, metres
        uniform float uHealth;
        uniform int uPass;
        out vec4 finalColor;

        float lines(vec2 p, float width)
        {
            vec2 d = fwidth(p) * width;
            vec2 g = abs(fract(p - 0.5) - 0.5);
            vec2 l = 1.0 - smoothstep(d * 0.5, d * 1.5, g);
            return max(l.x, l.y) * clamp(1.0 - max(d.x, d.y) * 2.0, 0.0, 1.0);
        }

        void main()
        {
            if (uPass != 0)
            {
                vec3 ground = vec3(0.60, 0.61, 0.60);
                ground = mix(ground, vec3(0.47, 0.48, 0.49), 0.55 * lines(vPos.xz / uGrid, 1.0));
                ground = mix(ground, vec3(0.36, 0.38, 0.41), 0.65 * lines(vPos.xz / (uGrid * 5.0), 1.4));
                if (uPass == 2) ground *= 0.58;
                finalColor = vec4(mix(ground, uBack, smoothstep(2.0, 9.0, length(vPos.xz - uFocus.xz) / uLength)), 1.0);
                return;
            }
            float tag = vColor.a * 255.0;
            vec3 c = vColor.rgb;
            if (tag < 64.0) c *= vec3(0.30, 0.52, 0.86);                      // team colour
            vec3 n = normalize(vNormal), v = normalize(uEye - vPos);
            if (dot(n, v) < 0.0) n = -n;
            float sun = max(dot(n, uSun), 0.0);
            vec3 light = vec3(1.0, 0.97, 0.91) * sun * 0.95 + mix(vec3(0.34, 0.33, 0.32), vec3(0.55, 0.59, 0.66), n.y * 0.5 + 0.5);
            float gloss = pow(max(dot(n, normalize(uSun + v)), 0.0), 40.0) * 0.18;
            vec3 lit = c * c * light * 1.25 + gloss;
            lit = sqrt(lit);
            if (tag > 64.0 && tag < 164.0) lit = c;                           // glows
            lit *= mix(vec3(0.62, 0.42, 0.36), vec3(1.0), uHealth);
            finalColor = vec4(mix(lit, vData.rgb, vData.a), 1.0);
        }
        """;
}
