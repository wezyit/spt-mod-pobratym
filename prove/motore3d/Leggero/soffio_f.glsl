in vec2 q; uniform float forza; uniform bool fiamma, tinta; uniform float notte; uniform vec3 colore; out vec4 esce;
void main() {
    float r = length(q);
    if (tinta) {
        float f = 0.9 * exp(-r * r * 7.0) + 0.9 * exp(-r * r * 60.0); f *= 1.0 - smoothstep(0.7, 1.0, r);
        // The tube's own halo: a flat disc with a sharp edge, the same for every strong light
        f += notte * 0.32 * (1.0 - smoothstep(0.52, 0.62, r));
        esce = vec4((colore * f + vec3(0.8) * exp(-r * r * 90.0)) * forza, 0.0);
    } else if (fiamma) {
        float a = atan(q.y, q.x), punte = 0.55 + 0.45 * pow(abs(cos(a * 2.5 + 0.6)), 6.0);
        float f = pow(max(0.0, 1.0 - r / punte), 2.0) + 1.6 * exp(-r * r * 26.0);
        esce = vec4(vec3(1.0, 0.72, 0.36) * f * forza + vec3(0.5) * exp(-r * r * 40.0) * forza, 0.0);
    } else {
        float f = pow(max(0.0, 1.0 - r), 1.6) * forza;
        esce = vec4(vec3(0.62, 0.60, 0.56) * f, f);
    }
}
