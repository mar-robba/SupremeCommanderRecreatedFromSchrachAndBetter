namespace Rts.Client.Rendering;

/// <summary>(I5) Interface text: the SDF fragment shader of <see cref="UI.Ui"/>'s large text. It is a superset of
/// raylib's default 2D fragment shader: a texture of exactly the SDF atlas size (<see cref="UI.UiFont.SdfCanvas"/>,
/// uniform <c>sdfAtlas</c>) is read as a distance field (alpha 0.5 = the glyph edge, about one screen pixel of
/// anti-aliasing from the screen-space derivative), any other texture draws exactly as with the default shader. So
/// the shader can stay bound for the rest of the 2D pass: no batch flush per text call.</summary>
public static partial class Shaders
{
    public const string UiTextFs = """
        #version 330
        in vec2 fragTexCoord;
        in vec4 fragColor;
        uniform sampler2D texture0;
        uniform vec4 colDiffuse;
        uniform vec2 sdfAtlas;
        out vec4 finalColor;
        void main() {
            vec4 t = texture(texture0, fragTexCoord);
            float d = t.a - 0.5;
            float w = max(length(vec2(dFdx(d), dFdy(d))) * 0.75, 1e-4);
            if (vec2(textureSize(texture0, 0)) != sdfAtlas) { finalColor = t * colDiffuse * fragColor; return; }
            finalColor = vec4(fragColor.rgb * colDiffuse.rgb, fragColor.a * colDiffuse.a * smoothstep(-w, w, d));
        }
        """;
}
