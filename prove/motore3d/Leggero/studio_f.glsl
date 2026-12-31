// The photo studio of the panel's preview: a dark room with four lamps, blurred by how rough the surface is
in vec2 q; out vec4 esce; uniform int faccia; uniform float ruvido; uniform bool diffusa;
const float PI = 3.14159265;
float scatola(vec3 d, vec3 c, vec3 m) {
    vec3 i = 1.0 / d, a = (c - m) * i, b = (c + m) * i, l = min(a, b), h = max(a, b);
    float n = max(l.x, max(l.y, l.z)), f = min(h.x, min(h.y, h.z));
    return n < f && n > 0.0 ? 1.0 : 0.0;
}
vec3 stanza(vec3 d) {
    vec3 t = vec3(1.0, 0.97, 0.92);
    vec3 c = vec3(0.0242, 0.0232, 0.0203);
    c = mix(c, 9.0 * t, scatola(d, vec3(0.0, 5.5, 0.0), vec3(3.0, 0.05, 2.0)));
    c = mix(c, 7.0 * t, scatola(d, vec3(5.5, 1.5, 2.0), vec3(0.05, 2.0, 1.5)));
    c = mix(c, 5.0 * t, scatola(d, vec3(-5.5, 1.0, -2.0), vec3(0.05, 2.5, 1.5)));
    c = mix(c, 3.0 * t, scatola(d, vec3(0.0, 1.0, 5.8), vec3(2.5, 1.0, 0.05)));
    return c;
}
void main() {
    vec3 N = faccia == 0 ? vec3(1.0, -q.y, -q.x) : faccia == 1 ? vec3(-1.0, -q.y, q.x) : faccia == 2 ? vec3(q.x, 1.0, q.y) : faccia == 3 ? vec3(q.x, -1.0, -q.y) : faccia == 4 ? vec3(q.x, -q.y, 1.0) : vec3(-q.x, -q.y, -1.0);
    N = normalize(N);
    vec3 su = abs(N.y) < 0.99 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0), T = normalize(cross(su, N)), B = cross(N, T);
    vec3 somma = vec3(0.0); float peso = 0.0;
    float gira = fract(sin(dot(gl_FragCoord.xy, vec2(12.9898, 78.233))) * 43758.5453);
    int quanti = diffusa ? 2048 : ruvido < 0.05 ? 1 : 512;
    float a = ruvido * ruvido;
    for (int i = 0; i < quanti; i++) {
        float u = (float(i) + 0.5) / float(quanti), f = 2.0 * PI * fract(float(i) * 0.61803399 + gira);
        if (diffusa) {
            float s = sqrt(u);
            somma += stanza(T * (s * cos(f)) + B * (s * sin(f)) + N * sqrt(1.0 - u)); peso += 1.0;
        } else {
            float c = quanti == 1 ? 1.0 : sqrt((1.0 - u) / (1.0 + (a * a - 1.0) * u)), s = sqrt(max(0.0, 1.0 - c * c));
            vec3 H = T * (s * cos(f)) + B * (s * sin(f)) + N * c, L = 2.0 * dot(N, H) * H - N;
            float nl = dot(N, L);
            if (nl > 0.0) { somma += stanza(L) * nl; peso += nl; }
        }
    }
    esce = vec4(somma / peso, 1.0);
}
