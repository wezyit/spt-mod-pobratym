uniform mat4 vista; uniform vec3 da, a, occhio; uniform vec2 larghe; uniform float pixel; out vec3 qq;
void main() {
    // Many short pieces: near the eye a long one would bend wrongly
    float t = float(gl_VertexID >> 1) / 32.0; t *= t;
    float lato = float(gl_VertexID & 1) * 2.0 - 1.0;
    vec3 p = mix(da, a, t);
    vec3 fianco = normalize(cross(a - da, p - occhio) + vec3(1e-9));
    float largo = max(mix(larghe.x, larghe.y, t), length(p - occhio) * pixel * 1.5);
    // The place across goes multiplied by the width, or each widening piece would bend its two triangles
    qq = vec3(lato * largo, t, largo);
    gl_Position = vista * vec4(p + fianco * lato * largo, 1.0);
}
