// A bare corridor with four boards, worked out for each pixel: nothing to load, and as sharp through a scope as with the naked eye
uniform float luci, guadagno; uniform vec4 tavole[4]; uniform vec3 scatola; uniform vec2 capi;
uniform int quantiPunti; uniform vec4 puntoDove[2]; uniform vec3 puntoColore[2]; uniform vec4 vampa;

float grana(vec2 p) {
    vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
    vec4 h = fract(sin(vec4(dot(i, vec2(127.1, 311.7)), dot(i + vec2(1.0, 0.0), vec2(127.1, 311.7)), dot(i + vec2(0.0, 1.0), vec2(127.1, 311.7)), dot(i + vec2(1.0, 1.0), vec2(127.1, 311.7)))) * 43758.5453);
    return mix(mix(h.x, h.y, f.x), mix(h.z, h.w, f.x), f.y);
}

// 1 on a line, blurred as much as one pixel is large there
float riga(float d, float mezza, float px) { return 1.0 - smoothstep(max(mezza - px, 0.0), mezza + px, abs(d)); }

vec3 stanza(vec3 o, vec3 d, float pixel) {
    o = clamp(o, vec3(-scatola.x, 0.0, capi.x) + 0.01, vec3(scatola.x, scatola.y, capi.y) - 0.01);
    vec3 t3 = vec3(((d.x > 0.0 ? scatola.x : -scatola.x) - o.x) / d.x, ((d.y > 0.0 ? scatola.y : 0.0) - o.y) / d.y, ((d.z > 0.0 ? capi.y : capi.x) - o.z) / d.z);
    float t = min(t3.x, min(t3.y, t3.z));
    vec3 N = t == t3.x ? vec3(-sign(d.x), 0.0, 0.0) : t == t3.y ? vec3(0.0, -sign(d.y), 0.0) : vec3(0.0, 0.0, -sign(d.z));
    int tavola = -1;
    for (int i = 0; i < 4; i++) {
        float q = (tavole[i].z - o.z) / d.z;
        vec2 p = abs(o.xy + d.xy * q - tavole[i].xy);
        if (q > 0.0 && q < t && p.x < tavole[i].w && p.y < tavole[i].w * 1.5) { t = q; tavola = i; N = vec3(0.0, 0.0, -sign(d.z)); }
    }
    vec3 p = o + d * t;
    float px = t * pixel, storto = px / max(abs(dot(d, N)), 0.02);
    vec3 base; vec3 sua = vec3(0.0);
    if (tavola >= 0) {
        vec2 q = p.xy - tavole[tavola].xy;
        float r = length(q), bordo = tavole[tavola].w - max(abs(q.x), abs(q.y) / 1.5);
        base = vec3(0.62, 0.60, 0.55);
        base = mix(base, vec3(0.045), 1.0 - smoothstep(0.10 - px, 0.10 + px, r));
        for (int i = 1; i < 5; i++) base = mix(base, i < 3 ? vec3(0.5) : vec3(0.07), riga(r - float(i) * 0.045, 0.0015, px));
        base = mix(base, vec3(0.6, 0.12, 0.05), 1.0 - smoothstep(0.012 - px, 0.012 + px, r));
        base = mix(base, vec3(0.12), 1.0 - smoothstep(0.008 - px, 0.008 + px, bordo));
        // As many small squares as its place in the row, from the nearest
        for (int i = 0; i <= tavola; i++) {
            vec2 s = abs(q - vec2(-0.19 + 0.045 * float(i), 0.31)) - 0.014;
            base = mix(base, vec3(0.06), 1.0 - smoothstep(-px, px, max(s.x, s.y)));
        }
    } else {
        vec2 q = abs(N.x) > 0.5 ? p.zy : abs(N.y) > 0.5 ? p.zx : p.xy;
        float lontano = clamp(1.0 - storto * 1.5, 0.0, 1.0);
        base = vec3(0.20, 0.195, 0.18) * (N.y > 0.5 ? 0.8 : N.y < -0.5 ? 0.5 : 1.0);
        base *= 1.0 + ((grana(q * 1.7) - 0.5) * 0.35 + (grana(q * 11.0) - 0.5) * 0.18) * lontano;
        // Joints of the concrete, and a line on the floor every 5 metres
        float ogni = abs(fract(q.x / 2.5 + 0.5) - 0.5) * 2.5;
        if (abs(N.z) < 0.5) base *= 1.0 - 0.55 * riga(ogni, 0.012, storto);
        if (N.y > 0.5) base = mix(base, vec3(0.34, 0.31, 0.18), riga(abs(fract(p.z / 5.0 + 0.5) - 0.5) * 5.0, 0.03, storto) * 0.8);
        if (abs(N.x) > 0.5) base *= 1.0 - 0.4 * riga(p.y - 1.1, 0.012, storto);
        if (N.y < -0.5) sua = vec3(3.2, 3.0, 2.6) * luci * luci * riga(p.x, 0.09, px) * riga(abs(fract(p.z / 6.0) - 0.5) * 6.0, 0.7, storto);
    }
    // Lamps along the ceiling, every 6 metres
    float sotto = 0.5 + 0.5 * cos((p.z / 6.0 - 0.5) * 6.2831853);
    float cielo = (0.30 + 0.25 * sotto) * (N.y > 0.5 ? 1.15 : N.y < -0.5 ? 0.35 : 0.6 + 0.4 * p.y / scatola.y);
    vec3 c = base * vec3(1.0, 0.95, 0.86) * cielo * luci + sua + base * fari(p, N) * 6.0;
    // The flash of a shot, for the instant it lasts
    if (vampa.w > 0.0) {
        vec3 v = vampa.xyz - p; float d2 = dot(v, v);
        c += base * vec3(1.0, 0.72, 0.4) * vampa.w * max(dot(N, v), 0.0) / sqrt(d2) * 5.0 / (1.0 + d2);
    }
    for (int i = 0; i < quantiPunti; i++) {
        vec3 v = p - puntoDove[i].xyz;
        float largo = max(puntoDove[i].w, px * 1.3), r = length(v) / largo;
        c += (puntoColore[i] * 2.2 + 0.35) * exp(-r * r * 1.6) / guadagno + puntoColore[i] * 0.10 * exp(-r * 0.7) / guadagno;
    }
    return c * 1.6 * guadagno;
}
