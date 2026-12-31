shader_type spatial;
render_mode cull_disabled, depth_draw_never;
uniform sampler2D mappa : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform bool ha_mappa;
uniform vec3 colore : source_color = vec3(1.0);
uniform float opaco = 0.3;
instance uniform float acceso = 0.0;
void fragment() {
    ALBEDO = (ha_mappa ? texture(mappa, UV).rgb : vec3(0.067, 0.064, 0.056)) * colore;
    ROUGHNESS = 0.2; ALPHA = opaco;
    EMISSION = vec3(0.60, 0.50, 0.20) * acceso * 0.1;
}
