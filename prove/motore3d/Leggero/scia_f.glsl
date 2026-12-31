in vec2 q; out vec4 esce; uniform vec3 colore; uniform bool cono;
void main() {
    float f = cono ? pow(1.0 - q.x * q.x, 1.5) * pow(1.0 - q.y, 2.0) * smoothstep(0.0, 0.01, q.y + 0.004) : exp(-q.x * q.x * 5.0);
    esce = vec4(colore * f, 0.0);
}
