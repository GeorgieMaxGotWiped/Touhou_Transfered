shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never;

uniform sampler2D albedo_tex : source_color, filter_nearest_mipmap, repeat_enable;
uniform vec4 tint_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform vec2 uv_scale = vec2(1.0, 1.0);
uniform vec2 uv_offset = vec2(0.0, 0.0);
uniform vec4 fog_color : source_color = vec4(0.051, 0.031, 0.024, 1.0);
uniform vec4 fog_color_high : source_color = vec4(0.082, 0.043, 0.110, 1.0);
uniform float fog_height_low = 1.0;
uniform float fog_height_high = 14.0;
uniform float fog_start = 20.0;
uniform float fog_end = 76.0;
uniform float brightness = 1.0;
uniform bool use_luma_alpha = true;
uniform float luma_low = 0.14;
uniform float luma_high = 0.62;

varying float v_depth;
varying float v_world_y;
varying vec3 v_color;

void vertex() {
	vec4 world_pos = MODEL_MATRIX * vec4(VERTEX, 1.0);
	v_world_y = world_pos.y;
	v_depth = -(MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).z;
	v_color = COLOR.rgb;
}

void fragment() {
	vec2 uv = UV * uv_scale + uv_offset;
	vec4 tex = texture(albedo_tex, uv);
	float a = use_luma_alpha
		? smoothstep(luma_low, luma_high, max(tex.r, max(tex.g, tex.b))) * tint_color.a
		: tex.a * tint_color.a;
	if (a < 0.02) {
		discard;
	}
	vec3 col = tex.rgb * tint_color.rgb * v_color * brightness;
	float h = clamp((v_world_y - fog_height_low) / max(fog_height_high - fog_height_low, 0.001), 0.0, 1.0);
	vec3 fcol = mix(fog_color.rgb, fog_color_high.rgb, h);
	float fog = clamp((v_depth - fog_start) / max(fog_end - fog_start, 0.001), 0.0, 1.0);
	ALBEDO = mix(col, fcol, fog);
	ALPHA = a * (1.0 - fog * 0.85);
}
