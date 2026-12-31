in vec2 q; out vec4 esce; uniform sampler2D foto;
void main() { esce = vec4(texture(foto, q * 0.5 + 0.5).rgb, 1.0); }
