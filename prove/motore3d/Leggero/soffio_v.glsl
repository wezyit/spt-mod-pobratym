uniform mat4 vista; uniform vec3 dove, destra, su; uniform float largo;
out vec2 q;
void main() {
    q = vec2(float(gl_VertexID & 1), float(gl_VertexID >> 1)) * 2.0 - 1.0;
    gl_Position = vista * vec4(dove + (destra * q.x + su * q.y) * largo, 1.0);
}
