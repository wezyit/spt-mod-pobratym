in vec2 q; out vec4 esce;
void main() {
    float d = length(q * vec2(0.75, 0.95) - vec2(0.0, 0.1));
    vec3 c = mix(vec3(0.155, 0.149, 0.131), vec3(0.055, 0.053, 0.047), smoothstep(0.0, 1.25, d));
    c += (fract(sin(dot(gl_FragCoord.xy, vec2(12.9898, 78.233))) * 43758.5453) - 0.5) / 255.0;
    esce = vec4(c, 1.0);
}
