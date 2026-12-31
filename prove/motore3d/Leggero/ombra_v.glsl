layout(location=0) in vec3 punto;
uniform mat4 mondo, vista;
void main() { gl_Position = vista * mondo * vec4(punto, 1.0); }
