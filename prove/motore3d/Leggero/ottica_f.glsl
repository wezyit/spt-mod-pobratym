#include luci
#include stanza
// The rear lens of a scope. What leaves it depends only on the direction one looks in, as in a real one: so the picture needs no second drawing of the scene
in vec3 vP; out vec4 esce; uniform vec3 occhio, centro, destra, su, avanti; uniform mat4 inStanza; uniform sampler2D segno; uniform bool haSegno;
uniform float raggio, distanza, campo, pupilla, pixel, dentro, notte, acceso;
void main() {
    vec3 d = normalize(vP - occhio);
    float lungo = dot(d, avanti);
    if (lungo <= 0.05) { esce = vec4(0.0, 0.0, 0.0, 1.0); return; }
    vec2 a = vec2(dot(d, destra), dot(d, su)) / lungo;
    vec2 n = a * distanza / raggio;
    float r = length(n);
    // The light comes out in a small disc behind the lens. The eye has to be there, or a shadow comes in from the side
    vec3 l = vP - centro;
    vec2 e = vec2(dot(l, destra), dot(l, su)) - a * distanza * (1.0 - 0.16 * r * r);
    float chiaro = 1.0 - smoothstep(pupilla * 0.75, pupilla * 1.35, length(e));
    chiaro *= 1.0 - smoothstep(0.955, 0.985, r);
    vec3 da = (inStanza * vec4(centro + avanti * 0.13, 1.0)).xyz;
    vec3 verso = normalize(mat3(inStanza) * (avanti + (destra * n.x + su * n.y) * campo));
    vec3 c = stanza(da, verso, pixel * campo * distanza / raggio) * 0.92;
    if (haSegno && r < 1.0) {
        // Same picture as the game's: the reticle in the alpha, red only where it is lit
        vec4 m = textureLod(segno, n * 0.5 + 0.5, 0.0);
        c = mix(c, mix(vec3(0.004), vec3(1.6, 0.05, 0.03), m.r * (1.0 - notte) * min(acceso, 1.0)) * mix(1.0, max(acceso, 1.0), m.r), m.a);
    }
    c *= chiaro * (1.0 - 0.35 * r * r) * mix(0.55, 1.0, dentro);
    c += vec3(0.010, 0.014, 0.018) * luci;
    esce = vec4(aSchermo(neutra(c)), 1.0);
}
