// World-space grid for gray-box geometry: 1 m minor lines, 10 m major lines.
// Lets you judge distances and speeds at a glance while playtesting.
shader_type spatial;
render_mode cull_back;

uniform vec3 base_color : source_color = vec3(0.55);
uniform vec3 line_color : source_color = vec3(0.32);
uniform vec3 major_color : source_color = vec3(0.18);
uniform float cell_size = 1.0;
uniform float major_every = 10.0;
uniform float line_width = 0.015;
uniform float roughness_value : hint_range(0.0, 1.0) = 0.85;

varying vec3 world_pos;
varying vec3 world_normal;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

float grid_lines(vec2 p, float size, float width) {
	vec2 g = abs(fract(p / size - 0.5) - 0.5) * size;
	vec2 fw = fwidth(p) * 1.5;
	vec2 l = 1.0 - smoothstep(vec2(width) - fw, vec2(width) + fw, g);
	return max(l.x, l.y);
}

void fragment() {
	vec3 n = abs(world_normal);
	vec2 uv = n.y > n.x && n.y > n.z ? world_pos.xz : (n.x > n.z ? world_pos.zy : world_pos.xy);
	float minor_line = grid_lines(uv, cell_size, line_width);
	float major_line = grid_lines(uv, cell_size * major_every, line_width * 2.0);
	vec3 col = mix(base_color, line_color, minor_line);
	col = mix(col, major_color, major_line);
	ALBEDO = col;
	ROUGHNESS = roughness_value;
}
