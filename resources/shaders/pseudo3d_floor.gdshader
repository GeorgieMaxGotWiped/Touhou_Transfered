shader_type canvas_item;
// 伪 3D 洞穴地面 + 洞壁。
// 逐行 / 逐列映射照抄 src/engine/pseudo3d.py 的 _rebuild_geometry() + draw()：
//   地面：屏幕每一行对应地面上的固定深度 d，取贴图的一行横向拉伸；
//         采样行 v = int(K_f / d + scroll)，横向按「该行的可见子段」展开。
//   洞壁：屏幕每一列对应洞壁上的固定深度，取墙纸的一列纵向拉伸；
//         采样列 v = int(K_w / q + scroll)，q = |x-cx|/cx。
//   压暗：洞壁整体压暗 wall_dark/255；中央远景开口与地面行不压暗。
//   雾：地面按 1-d/d_wall、洞壁按 1-q，饱和到背景色。

uniform sampler2D floor_tex : source_color, filter_nearest, repeat_enable;
uniform sampler2D wall_tex : source_color, filter_nearest, repeat_enable;

uniform vec2 area = vec2(576.0, 670.0);
uniform vec2 floor_size = vec2(798.0, 798.0);
uniform vec2 wall_size = vec2(512.0, 128.0);

uniform float scroll = 0.0;
uniform float horizon = 261.0;
uniform float d_max = 409.0;
uniform float d_wall = 255.625;
uniform float w_far = 32.0;
uniform float exit_bottom = 289.0;
uniform float drop = 0.0;

uniform vec4 bg_color : source_color = vec4(0.031, 0.031, 0.094, 1.0);
uniform float wall_dark = 120.0;
uniform float fog_start = 0.35;
uniform float fog_full = 0.85;
uniform float fog_exp = 1.6;

float fog_alpha(float t) {
	if (t <= fog_start) {
		return 0.0;
	}
	float u = min(1.0, (t - fog_start) / (fog_full - fog_start));
	return min(1.0, pow(u, fog_exp));
}

void fragment() {
	// 源版按整数像素行/列计算几何（x/y 都是整数），这里对齐到像素中心，
	// 否则 0.5px 的偏移会让洞壁的采样列整体错开一条
	vec2 p = clamp(floor(UV * area), vec2(0.0), area - 1.0);
	float cx = area.x * 0.5;
	float dx = abs(p.x - cx);
	float d = p.y - horizon - drop;

	vec3 col = bg_color.rgb;
	float fog_t = -1.0;
	bool is_floor = false;

	// --- 地面 ---
	if (p.y >= exit_bottom && d > 0.0) {
		float hw_virtual = cx * d / d_wall;
		float half_w = clamp(round(hw_virtual), 1.0, cx);
		if (dx <= half_w) {
			float half_tile = floor_size.x * 0.5;
			float half_extent = min(half_tile, half_w * half_tile / max(hw_virtual, 0.0001));
			float sub_w = round(half_extent * 2.0);
			float sub_x = round(half_tile - half_extent);

			// int() 截断：源版取整行像素
			float k = floor(d_max * d_max / d);
			float v = mod(k + scroll, floor_size.y);

			// 源版用 pygame.transform.scale（最近邻）：目标像素中心落在哪个源纹素就取哪个
			float src_x = sub_x + floor((p.x - (cx - half_w) + 0.5) * sub_w / max(2.0 * half_w, 0.0001));
			float u_px = src_x;
			col = texture(floor_tex, vec2((u_px + 0.5) / floor_size.x, (v + 0.5) / floor_size.y)).rgb;
			fog_t = 1.0 - d / d_wall;
			is_floor = true;
		}
	}

	// --- 洞壁 ---
	if (!is_floor) {
		float q = dx / cx;
		if (q > 0.0 && dx > w_far) {
			float height = floor(min(area.y, horizon + d_wall * q + drop) + 0.5);
			if (p.y <= height) {
				float k = floor((d_max * d_max / d_wall) / q);
				float v = mod(k + scroll, wall_size.x);
				float src_y = floor((p.y + 0.5) * wall_size.y / max(height, 1.0));
				col = texture(wall_tex, vec2((v + 0.5) / wall_size.x, (src_y + 0.5) / wall_size.y)).rgb;
				col *= 1.0 - wall_dark / 255.0;
				fog_t = 1.0 - q;
			}
		}
	}

	// --- 距离雾 ---
	if (fog_t >= 0.0) {
		col = mix(col, bg_color.rgb, fog_alpha(fog_t));
	}

	COLOR = vec4(col, 1.0);
}
