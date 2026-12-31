shader_type sky;
// The photo studio of the panel's preview: a dark room with four lamps
float scatola(vec3 d, vec3 c, vec3 m) {
    vec3 i = 1.0 / d; vec3 a = (c - m) * i; vec3 b = (c + m) * i; vec3 l = min(a, b); vec3 h = max(a, b);
    float n = max(l.x, max(l.y, l.z)); float f = min(h.x, min(h.y, h.z));
    return n < f && n > 0.0 ? 1.0 : 0.0;
}
void sky() {
    vec3 t = vec3(1.0, 0.97, 0.92); vec3 d = EYEDIR;
    vec3 c = vec3(0.0242, 0.0232, 0.0203);
    c = mix(c, 9.0 * t, scatola(d, vec3(0.0, 5.5, 0.0), vec3(3.0, 0.05, 2.0)));
    c = mix(c, 7.0 * t, scatola(d, vec3(5.5, 1.5, 2.0), vec3(0.05, 2.0, 1.5)));
    c = mix(c, 5.0 * t, scatola(d, vec3(-5.5, 1.0, -2.0), vec3(0.05, 2.5, 1.5)));
    c = mix(c, 3.0 * t, scatola(d, vec3(0.0, 1.0, 5.8), vec3(2.5, 1.0, 0.05)));
    COLOR = c;
}
