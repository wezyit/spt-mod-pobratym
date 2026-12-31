#include luci
// The glass of a red dot: it reflects a point that is infinitely far, so the dot stays on the target from wherever one looks
in vec3 vP; out vec4 esce; uniform vec3 occhio, centro, destra, su, avanti, colore; uniform sampler2D segno; uniform bool haSegno; uniform float larga, luci, raggio, acceso;
void main() {
    vec3 d = normalize(vP - occhio);
    float lungo = dot(d, avanti), r = length(vP - centro) / raggio;
    vec3 c = vec3(0.012, 0.022, 0.032) * (0.3 + 0.7 * r * r) * luci; float opaco = 0.07;
    if (lungo > 0.05 && haSegno) {
        vec2 a = vec2(dot(d, destra), dot(d, su)) / lungo / larga;
        if (max(abs(a.x), abs(a.y)) < 0.5) {
            float s = textureLod(segno, a + 0.5, 0.0).a;
            float alone = exp(-dot(a, a) * 420.0) * 0.20;
            c += (colore * (s * 1.1 + alone) + vec3(0.32) * s) * acceso;
            opaco = max(opaco, s * min(acceso, 1.0));
        }
    }
    esce = vec4(aSchermo(c), opaco);
}
