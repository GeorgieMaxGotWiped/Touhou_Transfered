shader_type canvas_item;

uniform sampler2D walls : source_color, filter_linear, repeat_enable;
uniform sampler2D floor_texture : source_color, filter_linear, repeat_enable;
uniform float yaw;
uniform float junction;
uniform float floor_repeats;
uniform float wall_seam;
uniform vec2 floor_seam;
uniform bool has_floor = true;

void fragment() {
    // Cast the screen ray at the cylindrical wall with a 60-degree horizontal field of view.
    float phi = atan((2.0 * UV.x - 1.0) * tan(PI / 6.0));
    float u = fract(yaw + phi / TAU);
    float depth = (UV.y - 0.5) * cos(phi);
    vec3 rgb;
    if (has_floor && depth >= junction - 0.5) {
        vec2 floor_uv = fract(vec2(u * floor_repeats, 3.0 * (junction - 0.5) / depth));
        vec2 seam_weight = clamp((floor_uv - 1.0 + floor_seam) / floor_seam, vec2(0.0), vec2(1.0));
        vec2 wrapped = max(floor_uv - 1.0 + floor_seam, vec2(0.0));
        vec3 upper = mix(texture(floor_texture, floor_uv).rgb,
            texture(floor_texture, vec2(wrapped.x, floor_uv.y)).rgb, seam_weight.x);
        vec3 lower = mix(texture(floor_texture, vec2(floor_uv.x, wrapped.y)).rgb,
            texture(floor_texture, wrapped).rgb, seam_weight.x);
        rgb = mix(upper, lower, seam_weight.y);
    } else {
        float v = 0.5 + depth;
        rgb = mix(texture(walls, vec2(u, v)).rgb, texture(walls, vec2(0.0, v)).rgb,
            clamp((u - 1.0 + wall_seam) / wall_seam, 0.0, 1.0));
    }
    COLOR *= vec4(rgb, 1.0);
}
