uniform mat4 vista, ombraVista; uniform vec3 centro; uniform float largo;
out vec2 q; out vec4 vOmbra;
void main() {
    vec2 p = vec2(float(gl_VertexID & 1), float(gl_VertexID >> 1)) * 2.0 - 1.0;
    q = p;
    vec4 w = vec4(centro + vec3(p.x, 0.0, p.y) * largo, 1.0);
    vOmbra = ombraVista * w;
    gl_Position = vista * w;
}
