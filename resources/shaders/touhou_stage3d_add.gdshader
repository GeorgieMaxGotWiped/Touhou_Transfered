shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled;

uniform sampler2D mask_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform vec4 glow_color : source_color = vec4(1.0, 0.62, 0.25, 1.0);
uniform vec2 uv_scale = vec2(1.0, 1.0);
uniform vec2 uv_offset = vec2(0.0, 0.0);
uniform float intensity = 1.0;
uniform float falloff = 2.2;
uniform float fog_start = 20.0;
uniform float fog_end = 76.0;
uniform bool billboard = true;
uniform bool radial_mask = true;

varying float v_depth;

void vertex() {
	if (billboard) {
		float sx = length(MODEL_MATRIX[0].xyz);
		float sy = length(MODEL_MATRIX[1].xyz);
		float sz = length(MODEL_MATRIX[2].xyz);
		MODELVIEW_MATRIX = VIEW_MATRIX * mat4(
			vec4(INV_VIEW_MATRIX[0].xyz * sx, 0.0),
			vec4(INV_VIEW_MATRIX[1].xyz * sy, 0.0),
			vec4(INV_VIEW_MATRIX[2].xyz * sz, 0.0),
			MODEL_MATRIX[3]
		);
	}
	v_depth = -(MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).z;
}

void fragment() {
	float mask;
	if (radial_mask) {
		vec2 p = UV * 2.0 - 1.0;
		float r = clamp(length(p), 0.0, 1.0);
		mask = pow(max(1.0 - r, 0.0), falloff);
	} else {
		vec2 uv = UV * uv_scale + uv_offset;
		vec3 tex = texture(mask_tex, uv).rgb;
		float lum = max(tex.r, max(tex.g, tex.b));
		// Soft edge vignette so beam/mist planes never show hard quad borders
		float edge = smoothstep(0.0, 0.22, UV.y) * smoothstep(1.0, 0.78, UV.y);
		mask = lum * edge;
	}
	float fog = clamp((v_depth - fog_start) / max(fog_end - fog_start, 0.001), 0.0, 1.0);
	ALBEDO = glow_color.rgb * intensity * mask * (1.0 - fog);
}
