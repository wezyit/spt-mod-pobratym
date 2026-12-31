shader_type canvas_item;
void fragment() {
    vec2 q = UV * 2.0 - 1.0;
    float d = length(q * vec2(0.75, 0.95) + vec2(0.0, 0.1));
    vec3 c = mix(vec3(0.155, 0.149, 0.131), vec3(0.055, 0.053, 0.047), smoothstep(0.0, 1.25, d));
    COLOR = vec4(c + (fract(sin(dot(FRAGCOORD.xy, vec2(12.9898, 78.233))) * 43758.5453) - 0.5) / 255.0, 1.0);
}
