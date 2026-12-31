// The floor can't be seen: only what falls on it, the shadow and a little light
in vec2 q; in vec4 vOmbra; uniform highp sampler2DShadow ombra; uniform float lampo, resta; out vec4 esce;
void main() {
    vec3 p = vOmbra.xyz / vOmbra.w * 0.5 + 0.5;
    float s = 0.0;
    for (int x = -2; x <= 2; x++) for (int y = -2; y <= 2; y++) s += texture(ombra, vec3(p.xy + vec2(x, y) * 2.4 / vec2(textureSize(ombra, 0)), p.z));
    float bordo = 1.0 - smoothstep(0.35, 1.0, length(q));
    bordo *= resta;
    float luce = bordo * bordo * (0.035 + 0.05 * lampo) * s / 25.0;
    esce = vec4(vec3(1.0, 0.94, 0.82) * luce, 0.6 * bordo * (1.0 - s / 25.0));
}
