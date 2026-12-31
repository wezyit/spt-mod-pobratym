in vec3 qq; out vec4 esce; uniform vec3 colore; uniform bool cono; uniform float notte;
void main() {
    vec2 q = vec2(qq.x / qq.z, qq.y);
    float f = cono ? pow(1.0 - q.x * q.x, 1.5) * pow(1.0 - q.y, mix(2.0, 1.4, notte)) * smoothstep(0.0, 0.01, q.y + 0.004) * (1.0 + notte * 2.5 * exp(-q.x * q.x * 9.0) * (1.0 - q.y)) : exp(-q.x * q.x * 5.0);
    esce = vec4(colore * f, 0.0);
}
