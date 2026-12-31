// The lamps of the weapon, in the room's own axes: at most two on together
uniform int quantiFari; uniform vec3 faroDove[2], faroVerso[2], faroColore[2]; uniform vec2 faroCome[2];
uniform sampler2D fascio0, fascio1;

vec3 faro(int i, vec3 p, vec3 N) {
    vec3 v = p - faroDove[i];
    float lungo = dot(v, faroVerso[i]);
    if (lungo <= 0.0) return vec3(0.0);
    vec3 a = normalize(cross(faroVerso[i], vec3(0.0, 1.0, 0.001))), b = cross(a, faroVerso[i]);
    vec2 q = vec2(dot(v, a), dot(v, b)) / (lungo * faroCome[i].y);
    if (dot(q, q) >= 1.0) return vec3(0.0);
    // The game's own picture of the beam
    float disegno = i == 0 ? textureLod(fascio0, q * 0.5 + 0.5, 0.0).r : textureLod(fascio1, q * 0.5 + 0.5, 0.0).r;
    float d = length(v), k = d / faroCome[i].x;
    return faroColore[i] * disegno * max(dot(N, -v / d), 0.0) / (1.0 + 25.0 * k * k) * (1.0 - smoothstep(0.7, 1.0, k * 0.8));
}

vec3 fari(vec3 p, vec3 N) {
    vec3 c = vec3(0.0);
    for (int i = 0; i < quantiFari; i++) c += faro(i, p, N);
    return c;
}

// Khronos neutral: keeps the colours of the textures
vec3 neutra(vec3 c) {
    float x = min(c.r, min(c.g, c.b)), o = x < 0.08 ? x - 6.25 * x * x : 0.04;
    c -= o;
    float p = max(c.r, max(c.g, c.b));
    if (p < 0.76) return c;
    float n = 1.0 - 0.0576 / (p + 0.24 - 0.76);
    c *= n / p;
    return mix(c, vec3(n), 1.0 - 1.0 / (0.15 * (p - n) + 1.0));
}

vec3 aSchermo(vec3 c) { return mix(c * 12.92, 1.055 * pow(max(c, vec3(0.0)), vec3(1.0 / 2.4)) - 0.055, step(0.0031308, c)); }
