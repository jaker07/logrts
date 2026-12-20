shader_type spatial;
// River and lake water: ripples that move, clear and brown-green in the shallows, dark in the deep, with the sky in it.
render_mode blend_mix, depth_draw_opaque, cull_back;

uniform sampler2D depth_texture : hint_depth_texture, repeat_disable, filter_nearest;

varying vec3 world;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }

float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

float ripples(vec2 p) {
	return noise(p / 6.0 + vec2(TIME * 0.22, TIME * 0.11)) + 0.55 * noise(p / 2.3 - vec2(TIME * 0.31, -TIME * 0.17))
		+ 1.6 * noise(p / 23.0 + vec2(-TIME * 0.05, TIME * 0.07));
}

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	// How far below the surface the ground is here.
	vec4 behind = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, texture(depth_texture, SCREEN_UV).r, 1.0);
	float bed = (INV_VIEW_MATRIX * vec4(behind.xyz / behind.w, 1.0)).y;
	// Uneven, so the waterline isn't a smooth curve.
	float depth = max(world.y - bed + (noise(world.xz / 4.0) - 0.5) * 0.5, 0.0);

	float deep = smoothstep(0.1, 2.6, depth);
	float cloud = noise(world.xz / 140.0);
	ALBEDO = mix(vec3(0.115, 0.105, 0.060), vec3(0.014, 0.040, 0.047) * (0.8 + 0.5 * cloud), deep);
	float h = ripples(world.xz);
	vec3 n = normalize(vec3((h - ripples(world.xz + vec2(0.6, 0.0))) * 0.55, 1.0, (h - ripples(world.xz + vec2(0.0, 0.6))) * 0.55));
	NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);
	// A thin broken line of foam and wet shine along the edge.
	float edge = (1.0 - smoothstep(0.05, 0.3, depth)) * smoothstep(0.45, 0.8, noise(world.xz / 1.6 + TIME * 0.2));
	ALBEDO = mix(ALBEDO, vec3(0.3, 0.31, 0.29), edge * 0.5);
	ROUGHNESS = 0.08;
	SPECULAR = 0.5;
	ALPHA = clamp(mix(0.3, 0.95, smoothstep(0.0, 1.8, depth)) + edge * 0.2, 0.0, 1.0) * smoothstep(0.0, 0.12, depth);
}
