in vec3 vP, vN; in vec4 vT; in vec2 vUv; in vec4 vOmbra;
uniform sampler2D mappa, rilievo, lucido; uniform highp samplerCube ambiente, diffusa; uniform highp sampler2DShadow ombra;
uniform bool haMappa, haRilievo, haLucido, compatto, vetro, ritaglio; uniform vec4 colore; uniform float soglia, forza, nitidezza, acceso;
uniform vec3 occhio, sole; uniform vec4 lampo;
out vec4 esce;
const float PI = 3.14159265;

vec3 luce(vec3 L, vec3 I, vec3 N, vec3 V, vec3 base, vec3 F0, float a) {
    vec3 H = normalize(L + V);
    float nl = max(dot(N, L), 0.0), nv = max(dot(N, V), 1e-3), nh = max(dot(N, H), 0.0), vh = max(dot(V, H), 0.0);
    float a2 = a * a, d = nh * nh * (a2 - 1.0) + 1.0, D = a2 / (PI * d * d);
    float G = 0.5 / max(nl * sqrt(nv * nv * (1.0 - a2) + a2) + nv * sqrt(nl * nl * (1.0 - a2) + a2), 1e-4);
    vec3 F = F0 + (1.0 - F0) * pow(1.0 - vh, 5.0);
    return I * nl * (base / PI + D * G * F);
}

float buio() {
    vec3 p = vOmbra.xyz / vOmbra.w * 0.5 + 0.5;
    float s = 0.0;
    for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) s += texture(ombra, vec3(p.xy + vec2(x, y) * 1.8 / vec2(textureSize(ombra, 0)), p.z));
    return s / 9.0;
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

void main() {
    vec4 m = haMappa ? texture(mappa, vUv) : vec4(0.067, 0.064, 0.056, 0.2);
    vec4 tinta = m * vec4(haMappa ? colore.rgb : vec3(1.0), 1.0);
    if (ritaglio && m.a < soglia) discard;
    vec3 base = mix(vec3(dot(tinta.rgb, vec3(0.2126, 0.7152, 0.0722))), tinta.rgb, 0.72);
    vec3 N = normalize(vN), V = normalize(occhio - vP);
    if (haRilievo) {
        vec4 b = texture(rilievo, vUv);
        vec2 xy = (compatto ? vec2(b.r * b.a, b.g) : b.rg) * 2.0 - 1.0;
        vec3 T = normalize(vT.xyz), B = cross(N, T) * vT.w;
        N = normalize(T * xy.x + B * xy.y + N * sqrt(max(0.0, 1.0 - dot(xy, xy))));
    }
    if (!gl_FrontFacing) N = -N;
    float ruvido = 0.75; vec3 F0 = vec3(0.04);
    if (haLucido && haMappa) {
        ruvido = 1.0 - clamp(texture(lucido, vUv).r * (0.35 + 0.3 * min(nitidezza, 2.0)), 0.0, 0.85);
        F0 = vec3(clamp(m.a * m.a * forza * 0.6, 0.01, 0.6));
    }
    // Small bumps far away would sparkle: they become roughness
    vec3 dx = dFdx(N), dy = dFdy(N);
    float a = clamp(sqrt(ruvido * ruvido * ruvido * ruvido + min(0.5 * (dot(dx, dx) + dot(dy, dy)), 0.18)), 0.03, 1.0);
    ruvido = sqrt(a);
    float nv = max(dot(N, V), 0.0);
    vec3 R = reflect(-V, N);
    vec4 r = ruvido * vec4(-1.0, -0.0275, -0.572, 0.022) + vec4(1.0, 0.0425, 1.04, -0.04);
    vec2 ab = vec2(-1.04, 1.04) * (min(r.x * r.x, exp2(-9.28 * nv)) * r.x + r.y) + r.zw;
    // A reflection that points into the surface can't see the lamps
    float sotto = clamp(1.0 + dot(R, normalize(vN)), 0.0, 1.0);
    vec3 c = texture(diffusa, N).rgb * base + textureLod(ambiente, R, ruvido * 6.0).rgb * (F0 * ab.x + ab.y) * sotto * sotto;
    c += luce(sole, vec3(2.6, 2.13, 1.62) * buio(), N, V, base, F0, a);
    c += luce(normalize(vec3(-3.0, 2.5, -3.0)), vec3(0.86, 1.05, 1.32), N, V, base, F0, a);
    if (lampo.w > 0.0) {
        vec3 L = lampo.xyz - vP;
        c += luce(normalize(L), vec3(3.4, 2.3, 1.1) * lampo.w / (0.6 + 26.0 * dot(L, L)), N, V, base, F0, a);
    }
    c = neutra(c * 1.9);
    c += vec3(0.60, 0.50, 0.20) * acceso * (0.035 + 1.1 * pow(1.0 - nv, 2.5));
    c = mix(c * 12.92, 1.055 * pow(max(c, vec3(0.0)), vec3(1.0 / 2.4)) - 0.055, step(0.0031308, c));
    float opaco = vetro ? clamp(colore.a, 0.15, 0.6) : 1.0;
    esce = vec4(c * opaco, opaco);
}
