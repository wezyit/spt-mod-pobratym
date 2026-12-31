// The glow around what is too bright for the tube: once across, keeping only the bright, and once down
in vec2 q; out vec4 esce; uniform sampler2D foto; uniform vec2 passo; uniform bool primo;
void main() {
    vec3 c = vec3(0.0); float somma = 0.0;
    for (int i = -7; i <= 7; i++) {
        float x = float(i), k = exp(-x * x * 0.045);
        vec3 s = textureLod(foto, q * 0.5 + 0.5 + passo * x, 0.0).rgb;
        if (primo) s = vec3(smoothstep(0.66, 1.0, dot(s, vec3(0.35, 0.5, 0.15))));
        c += s * k; somma += k;
    }
    esce = vec4(c / somma, 1.0);
}
