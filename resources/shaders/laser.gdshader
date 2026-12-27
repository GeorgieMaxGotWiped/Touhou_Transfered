shader_type canvas_item;

// 沿线段的距离采样同一条图集光芯。两端使用与侧面相同的柔光断面。
void fragment() {
    float aspect = fwidth(UV.x) / max(fwidth(UV.y), 0.000001);
    float cap = max(0.0, 1.0 - 2.0 * aspect * min(UV.y, 1.0 - UV.y));
    float distance_to_beam = length(vec2(UV.x * 2.0 - 1.0, cap));
    vec4 strip = texture(TEXTURE, vec2(0.5 + 0.5 * min(distance_to_beam, 1.0), 0.5));
    strip.a *= 1.0 - smoothstep(0.2, 1.0, distance_to_beam);
    COLOR = strip;
}
