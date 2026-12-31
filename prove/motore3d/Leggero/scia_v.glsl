uniform mat4 vista; uniform vec3 da, a, occhio; uniform vec2 larghe; uniform float pixel; out vec2 q;
void main() {
    // Many short pieces: near the eye a long one would bend wrongly
    float t = float(gl_VertexID >> 1) / 32.0; t *= t;
    float lato = float(gl_VertexID & 1) * 2.0 - 1.0;
    vec3 p = mix(da, a, t);
    vec3 fianco = normalize(cross(a - da, p - occhio) + vec3(1e-9));
    q = vec2(lato, t);
    gl_Position = vista * vec4(p + fianco * lato * max(mix(larghe.x, larghe.y, t), length(p - occhio) * pixel * 1.5), 1.0);
}
