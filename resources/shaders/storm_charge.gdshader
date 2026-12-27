shader_type canvas_item;

uniform float darkness;
uniform vec4 standing;

void fragment() {
	vec2 p = UV * vec2(576.0, 670.0);
	vec4 distances = vec4(
		distance(p, vec2(152.0, 250.0)),
		distance(p, vec2(424.0, 250.0)),
		distance(p, vec2(152.0, 430.0)),
		distance(p, vec2(424.0, 430.0))
	);
	vec4 refuge = (1.0 - smoothstep(vec4(33.0), vec4(35.0), distances)) * standing;
	float safe_area = max(max(refuge.x, refuge.y), max(refuge.z, refuge.w));
	COLOR = vec4(0.02, 0.03, 0.09, darkness * (1.0 - safe_area));
}
