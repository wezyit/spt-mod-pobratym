shader_type spatial;
render_mode cull_disabled, diffuse_lambert, specular_schlick_ggx;
uniform sampler2D mappa : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D rilievo : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D lucido : filter_linear_mipmap_anisotropic, repeat_enable;
uniform bool ha_mappa; uniform bool ha_rilievo; uniform bool ha_lucido; uniform bool compatto; uniform bool ritaglio;
uniform vec3 colore : source_color = vec3(1.0);
uniform float soglia = 0.5; uniform float forza = 1.0; uniform float nitidezza = 1.0;
instance uniform float acceso = 0.0;

void fragment() {
    vec4 m = ha_mappa ? texture(mappa, UV) : vec4(0.067, 0.064, 0.056, 0.2);
    if (ritaglio && m.a < soglia) { discard; }
    vec3 t = m.rgb * (ha_mappa ? colore : vec3(1.0));
    ALBEDO = mix(vec3(dot(t, vec3(0.2126, 0.7152, 0.0722))), t, 0.72);
    if (ha_rilievo) {
        vec4 b = texture(rilievo, UV);
        vec2 xy = (compatto ? vec2(b.r * b.a, b.g) : b.rg) * 2.0 - 1.0;
        NORMAL = normalize(TANGENT * xy.x + BINORMAL * xy.y + NORMAL * sqrt(max(0.0, 1.0 - dot(xy, xy))));
    }
    ROUGHNESS = 0.75; float f0 = 0.04;
    if (ha_lucido && ha_mappa) {
        ROUGHNESS = 1.0 - clamp(texture(lucido, UV).r * (0.35 + 0.3 * min(nitidezza, 2.0)), 0.0, 0.85);
        f0 = clamp(m.a * m.a * forza * 0.6, 0.01, 0.6);
    }
    SPECULAR = sqrt(f0 / 0.16);
    EMISSION = vec3(0.60, 0.50, 0.20) * acceso * (0.012 + 0.7 * pow(1.0 - max(dot(NORMAL, VIEW), 0.0), 2.5));
}
