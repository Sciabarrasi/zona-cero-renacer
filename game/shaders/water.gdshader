shader_type spatial;
render_mode diffuse_burley, cull_disabled;

// COLOR.r = 1 in a swamp, 0 in a river. UV.x = 0 at the bank, 1 where it is deep.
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

void fragment() {
	vec2 p = world.xz;
	// Two sets of ripples that cross each other, in flat tones like everything else.
	float ripples = noise(p * 0.75 + vec2(TIME * 0.55, TIME * 0.32)) * 0.6 + noise(p * 1.7 - vec2(TIME * 0.4, -TIME * 0.6)) * 0.4;
	vec3 river = mix(vec3(0.20, 0.42, 0.50), vec3(0.27, 0.52, 0.60), smoothstep(0.40, 0.52, ripples));
	river = mix(river, vec3(0.62, 0.80, 0.82), smoothstep(0.70, 0.74, ripples));
	float foam = 1.0 - smoothstep(0.24, 0.42, UV.x + (ripples - 0.5) * 0.18);
	river = mix(river, vec3(0.70, 0.82, 0.80), foam * 0.55);

	// Still water, almost covered by weeds.
	float weeds = noise(p * 0.55) * 0.65 + noise(p * 2.1) * 0.35;
	vec3 swamp = mix(vec3(0.19, 0.23, 0.15), vec3(0.24, 0.28, 0.17), smoothstep(0.45, 0.55, noise(p * 0.8 + TIME * 0.06)));
	swamp = mix(swamp, vec3(0.38, 0.46, 0.20), smoothstep(0.55, 0.60, weeds));

	float muddy = step(0.5, COLOR.r);
	vec3 color = mix(river, swamp, muddy);
	ALBEDO = color * color;
	ALPHA = mix(0.88, 0.95, muddy);
	ROUGHNESS = mix(0.35, 0.9, muddy);
	NORMAL = normalize(cross(dFdy(VERTEX), dFdx(VERTEX)));
}
