out vec2 q;
void main() { vec2 p = vec2(float((gl_VertexID << 1) & 2), float(gl_VertexID & 2)); q = p * 2.0 - 1.0; gl_Position = vec4(q, 0.0, 1.0); }
