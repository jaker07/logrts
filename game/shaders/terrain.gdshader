shader_type spatial;

uniform sampler2D ground_tex : source_color, filter_linear, repeat_disable;
// R: existing road, G: player-built road, B: planned road
uniform sampler2D road_tex : filter_linear, repeat_disable;
uniform float world_size;
uniform bool show_grid = false;
uniform int hub_count = 0;
// x, z, radius per base; drawn as rings while placing things
uniform vec4 hubs[64];

varying vec3 world;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }

float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

void vertex() { world = VERTEX; }

void fragment() {
	vec2 uv = world.xz / world_size;
	vec3 color = texture(ground_tex, uv).rgb;
	color *= 0.9 + 0.12 * noise(world.xz / 11.0) + 0.08 * noise(world.xz / 2.7);

	vec3 road = texture(road_tex, uv).rgb;
	// 0.5 is a road's edge (see TerrainView.RoadImage); soften it by about a pixel.
	float soft = clamp(fwidth(max(road.r, max(road.g, road.b))), 0.01, 0.12);
	float any = smoothstep(0.5 - soft, 0.5 + soft, max(road.r, road.g));
	float built = smoothstep(0.45, 0.55, road.g - road.r + 0.5);
	vec3 asphalt = mix(vec3(0.115, 0.11, 0.10), vec3(0.075, 0.078, 0.082), built);
	color = mix(color, asphalt * (0.93 + 0.14 * noise(world.xz / 1.3)), any);
	float planned = smoothstep(0.5 - soft, 0.5 + soft, road.b) * (1.0 - any) * step(0.5, fract((world.x + world.z) / 5.0));
	color = mix(color, vec3(0.75, 0.62, 0.2), planned * 0.7);

	if (show_grid) {
		vec2 g = abs(fract(world.xz / 8.0 - 0.5) - 0.5) * 8.0;
		vec2 w = fwidth(world.xz);
		float line = 1.0 - min(min(g.x / (w.x + 0.12), g.y / (w.y + 0.12)), 1.0);
		color = mix(color, vec3(0.9), line * 0.16);
	}
	if (show_grid) {
		for (int i = 0; i < hub_count; i++) {
			float d = distance(world.xz, hubs[i].xy);
			float ring = 1.0 - smoothstep(0.6, 1.4, abs(d - hubs[i].z));
			color = mix(color, vec3(0.75, 0.85, 1.0), max(ring * 0.8, d < hubs[i].z ? 0.07 : 0.0));
		}
	}
	ALBEDO = color;
	ROUGHNESS = 0.95;
	SPECULAR = 0.2;
}
