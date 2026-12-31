shader_type spatial;
render_mode diffuse_burley, specular_disabled;

// R = ground contamination, G = vegetation, B = dose, A = 1 when measured. One texel per cell.
uniform sampler2D state_smooth : filter_linear, repeat_disable;
uniform sampler2D state_cells : filter_nearest, repeat_disable;
// R = order of the player: 1 = to be cleaned, 0.5 = to be measured.
uniform sampler2D flags : filter_nearest, repeat_disable;
uniform vec2 map_size = vec2(120.0);
uniform float cell_size = 2.0;
uniform float heat = 0.0;
uniform float grid_lines = 0.0;
// x = caution, y = danger, z = lethal.
uniform vec3 thresholds = vec3(2.0, 10.0, 50.0);
// Highlighted rectangle, in cells: first cell and size. Size 0 = none.
uniform vec4 cursor_rect = vec4(0.0);
uniform vec4 cursor_color : source_color = vec4(1.0);

varying vec3 world;

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

// Each level has its own colour and its own pattern, so that it can be read without telling colours apart.
vec3 heat_color(float dose, vec2 p) {
	float stripes = step(0.72, fract((p.x + p.y) * 1.0));
	float cross_stripes = step(0.72, fract((p.x - p.y) * 1.0));
	if (dose < thresholds.x) {
		return mix(vec3(0.05, 0.42, 0.40), vec3(0.16, 0.58, 0.48), dose / thresholds.x);
	}
	if (dose < thresholds.y) {
		float t = (dose - thresholds.x) / (thresholds.y - thresholds.x);
		return mix(vec3(0.93, 0.80, 0.36), vec3(0.93, 0.62, 0.20), t) * mix(1.0, 0.72, stripes);
	}
	if (dose < thresholds.z) {
		float t = (dose - thresholds.y) / (thresholds.z - thresholds.y);
		return mix(vec3(0.88, 0.38, 0.18), vec3(0.66, 0.12, 0.14), t) * mix(1.0, 0.62, max(stripes, cross_stripes));
	}
	vec2 dots = abs(fract(p * 2.0) - 0.5);
	return mix(vec3(0.42, 0.10, 0.52), vec3(0.95, 0.85, 1.0), step(length(dots), 0.16));
}

void fragment() {
	vec2 cells = world.xz / cell_size + 0.5;
	vec2 uv = cells / map_size;
	bool inside = uv.x >= 0.0 && uv.y >= 0.0 && uv.x < 1.0 && uv.y < 1.0;
	vec4 state = texture(state_smooth, clamp(uv, vec2(0.0), vec2(1.0)));
	vec4 exact = texture(state_cells, clamp(uv, vec2(0.0), vec2(1.0)));
	float fine = noise(world.xz * 1.7);
	float broad = noise(world.xz * 0.23);

	vec3 dead = mix(vec3(0.30, 0.285, 0.26), vec3(0.40, 0.375, 0.335), fine * 0.6 + broad * 0.4);
	vec3 scorched = mix(vec3(0.17, 0.165, 0.16), vec3(0.25, 0.235, 0.215), fine);
	vec3 soil = mix(vec3(0.42, 0.34, 0.24), vec3(0.50, 0.41, 0.29), fine);
	vec3 grass = mix(vec3(0.22, 0.36, 0.12), vec3(0.40, 0.52, 0.19), fine * 0.5 + broad * 0.5);

	vec3 color = mix(dead, scorched, smoothstep(8.0, 30.0, state.r));
	if (inside) {
		color = mix(color, soil, 1.0 - smoothstep(0.6, 2.5, state.r));
		color = mix(color, grass, smoothstep(0.08, 0.75, state.g + (fine - 0.5) * 0.35));
		// Unknown ground looks darker.
		color *= mix(0.62, 1.0, state.a);
	} else {
		color = mix(dead, scorched, 0.45 + 0.3 * broad) * 0.62;
	}

	// Only the mountains rise inside the map.
	bool rock = inside && world.y > 0.12;
	if (rock) {
		vec3 stone = mix(vec3(0.36, 0.335, 0.31), vec3(0.50, 0.475, 0.44), fine * 0.55 + broad * 0.45);
		color = mix(stone * 0.82, stone * 1.12, smoothstep(1.0, 9.0, world.y));
		color = mix(color, grass, 0.55 * smoothstep(0.3, 0.9, state.g));
	}

	// Under the water, mud.
	bool wet = world.y < -0.04;
	if (wet) {
		color = mix(vec3(0.34, 0.29, 0.21), vec3(0.22, 0.21, 0.16), smoothstep(-0.04, -0.6, world.y)) * mix(0.9, 1.1, fine);
	}

	vec2 in_cell = fract(cells);
	float edge = max(step(0.965, in_cell.x) + step(in_cell.x, 0.035), step(0.965, in_cell.y) + step(in_cell.y, 0.035));

	if (inside && !rock && !wet) {
		if (heat > 0.0) {
			vec2 dots = abs(fract(cells * 3.0) - 0.5);
			vec3 unknown = vec3(0.16, 0.18, 0.19) + 0.14 * step(length(dots), 0.12);
			vec3 overlay = exact.a > 0.5 ? heat_color(exact.b, cells) : unknown;
			color = mix(color, overlay, heat * 0.86);
			color *= 1.0 - 0.16 * edge * heat;
		}
		color = mix(color, vec3(0.92), edge * grid_lines * 0.10);
		float order = texture(flags, uv).r;
		if (order > 0.75) {
			float band = step(0.5, fract((cells.x + cells.y) * 1.5 - TIME * 0.25));
			color = mix(color, vec3(0.72, 0.92, 0.45), 0.08 + 0.26 * band);
		} else if (order > 0.25) {
			// Rings instead of stripes: the two orders differ in more than the colour.
			vec2 middle = fract(cells / 3.0) - 0.5;
			float ring = step(0.5, fract(length(middle) * 4.0 - TIME * 0.4));
			color = mix(color, vec3(0.35, 0.72, 0.95), 0.12 + 0.24 * ring);
		}
	}

	vec2 local = cells - cursor_rect.xy;
	if (cursor_rect.z > 0.0 && local.x >= 0.0 && local.y >= 0.0 && local.x < cursor_rect.z && local.y < cursor_rect.w) {
		vec2 border = min(local, cursor_rect.zw - local);
		float line = 1.0 - step(0.09, min(border.x, border.y));
		color = mix(color, cursor_color.rgb, max(line * 0.95, 0.28));
	}

	ALBEDO = color * color;
	ROUGHNESS = 1.0;
	NORMAL = normalize(cross(dFdy(VERTEX), dFdx(VERTEX)));
}
