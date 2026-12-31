layout(location=0) in vec3 punto; layout(location=1) in vec3 normale; layout(location=2) in vec4 tangente; layout(location=3) in vec2 uv;
uniform mat4 mondo, vista; uniform mat4 ombraVista;
out vec3 vP, vN; out vec4 vT; out vec2 vUv; out vec4 vOmbra;
void main() {
    vec4 p = mondo * vec4(punto, 1.0);
    vP = p.xyz; vN = mat3(mondo) * normale; vT = vec4(mat3(mondo) * tangente.xyz, tangente.w); vUv = uv;
    vOmbra = ombraVista * vec4(p.xyz + normalize(vN) * 0.0015, 1.0);
    gl_Position = vista * p;
}
