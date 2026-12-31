in vec2 q; out vec4 esce; uniform sampler2D foto, alone; uniform float notte, caso, aspetto, tubo; uniform vec3 abbaglio; uniform bool haAlone;
void main() {
    vec3 c = texture(foto, q * 0.5 + 0.5).rgb;
    if (notte > 0.0) {
        // Through an image intensifier: one colour, some grain, a round picture
        float l = dot(c, vec3(0.35, 0.5, 0.15));
        float g = fract(sin(dot(floor(gl_FragCoord.xy / 2.0) + caso, vec2(12.9898, 78.233))) * 43758.5453) - 0.5;
        if (haAlone) l += texture(alone, q * 0.5 + 0.5).r * 0.4;
        l = pow(max(l, 0.0), 0.85);
        // A shot: a disc of light around the muzzle, a veil on everything, and for a moment the tube sees less
        float r = length((q - abbaglio.xy) * vec2(aspetto, 1.0));
        l = l * tubo + abbaglio.z * (1.3 * exp(-r * r * 7.0) + 0.5 * exp(-r * 1.6));
        l = clamp(l * 1.15 + 0.02 + g * mix(0.09, 0.05, tubo), 0.0, 1.0);
        float bordo = 1.0 - smoothstep(0.75, 1.25, length(q * vec2(min(aspetto, 1.6) * 0.62, 0.8)));
        c = mix(vec3(0.05, 0.42, 0.16), vec3(0.75, 1.0, 0.72), l) * l * bordo;
    }
    esce = vec4(c, 1.0);
}
