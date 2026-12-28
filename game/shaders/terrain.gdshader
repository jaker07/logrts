shader_type spatial;

// Ground color per cell (terrain type and deposits); it tints the photo textures, so the map stays calm.
uniform sampler2D ground_tex : source_color, filter_linear, repeat_disable;
// The terrain type of each cell, as a number in the order of Ground.
uniform sampler2D type_tex : filter_nearest, repeat_disable;
// R: existing road, G: player-built road, B: planned road
uniform sampler2D road_tex : filter_linear, repeat_disable;
// One layer per terrain type (see TerrainView.Layers).
uniform sampler2DArray albedo_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2DArray normal_tex : filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec3 layer_average[8];
uniform float layer_meters[8];
uniform sampler2D gravel_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform float world_size;
uniform bool show_grid = false;
uniform int hub_count = 0;
// x, z, radius per base; drawn as rings while placing things
uniform vec4 hubs[64];

varying vec3 world;
varying vec3 flat_normal;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }

float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

void vertex() {
	world = VERTEX;
	flat_normal = NORMAL;
}

// A layer's color as a variation around 1, and its normal. Two scales, one turned, so the tiling doesn't show.
void sample_layer(int layer, float weight, inout vec3 detail, inout vec3 bumps) {
	vec2 near = world.xz / layer_meters[layer];
	vec2 far = mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8)) * world.xz / (layer_meters[layer] * 4.3);
	float blend = 0.3 + 0.4 * noise(world.xz / 37.0);
	vec3 color = mix(texture(albedo_tex, vec3(near, float(layer))).rgb, texture(albedo_tex, vec3(far, float(layer))).rgb, blend);
	detail += weight * color / max(layer_average[layer], vec3(0.02));
	bumps += weight * texture(normal_tex, vec3(near, float(layer))).rgb;
}

// Farmland in irregular plots: crops in rows, ploughed earth, stubble and pasture, with rough margins between them.
vec3 fields(vec2 p, vec3 color) {
	vec2 q = mat2(vec2(0.94, 0.34), vec2(-0.34, 0.94)) * (p + 14.0 * vec2(noise(p / 120.0), noise(p / 120.0 + 9.1)));
	vec2 size = vec2(150.0, 105.0);
	float column = floor(q.x / size.x);
	q.y += hash(vec2(column, 3.0)) * size.y;
	vec2 plot = vec2(column, floor(q.y / size.y));
	vec2 inside = fract(q / size) * size;
	float margin = min(min(inside.x, size.x - inside.x), min(inside.y, size.y - inside.y));
	float kind = hash(plot);
	float across = hash(plot + 5.0) < 0.5 ? q.x : q.y;
	// Rows fade out as they get too fine to draw.
	float rows = sin(across * 6.2831 / 3.2) * (1.0 - smoothstep(0.6, 1.6, fwidth(across)));
	vec3 field = color;
	if (kind < 0.22) field = color * vec3(0.66, 0.88, 0.55) * (1.0 + 0.2 * rows); // young crop
	else if (kind < 0.36) field = vec3(0.105, 0.070, 0.043) * dot(color, vec3(2.6, 3.4, 0.8)) * 1.1 * (1.0 + 0.3 * rows); // ploughed
	else if (kind < 0.52) field = color * vec3(1.35, 1.14, 0.74) * (1.0 + 0.1 * rows); // stubble
	else if (kind < 0.62) field = color * vec3(1.05, 1.08, 0.6); // ripening
	else field = color * (0.86 + 0.28 * hash(plot + 2.0)); // pasture
	field *= 0.93 + 0.14 * noise(p / 11.0);
	return mix(color * vec3(0.72, 0.8, 0.62), field, smoothstep(1.2, 3.4, margin + 1.6 * noise(p / 3.0)));
}

void fragment() {
	vec2 uv = world.xz / world_size;
	// Ragged borders between kinds of ground, rather than the grid's squares.
	vec2 wander = vec2(noise(world.xz / 9.0), noise(world.xz / 9.0 + 31.7)) + 0.5 * vec2(noise(world.xz / 2.9), noise(world.xz / 2.9 + 11.3)) - 0.75;
	vec3 tint = texture(ground_tex, uv + wander * 6.0 / world_size).rgb;

	// The four nearest cells' textures, blended by how close each is.
	vec2 cell = (world.xz + wander * 6.0) / 8.0 - 0.5;
	vec2 base = floor(cell), f = smoothstep(0.2, 0.8, fract(cell));
	int cells = textureSize(type_tex, 0).x;
	vec3 detail = vec3(0.0), bumps = vec3(0.0);
	float grassland = 0.0, ford = 0.0;
	for (int k = 0; k < 4; k++) {
		ivec2 c = clamp(ivec2(base) + ivec2(k & 1, k >> 1), ivec2(0), ivec2(cells - 1));
		float weight = ((k & 1) == 1 ? f.x : 1.0 - f.x) * ((k >> 1) == 1 ? f.y : 1.0 - f.y);
		int layer = int(texelFetch(type_tex, c, 0).r * 255.0 + 0.5);
		if (layer < 2) grassland += weight;
		if (layer == 7) ford += weight;
		if (weight > 0.001) sample_layer(layer, weight, detail, bumps);
	}
	// Steep banks and slopes show rock.
	float steep = smoothstep(0.12, 0.3, 1.0 - normalize(flat_normal).y);
	if (steep > 0.0) {
		vec3 rock_detail = vec3(0.0), rock_bumps = vec3(0.0);
		sample_layer(5, 1.0, rock_detail, rock_bumps);
		detail = mix(detail, rock_detail, steep);
		bumps = mix(bumps, rock_bumps, steep);
		tint = mix(tint, vec3(0.16, 0.15, 0.13), steep);
	}

	vec3 color = tint * mix(vec3(1.0), detail, 0.95) * 0.82;
	// Broad patches, so fields don't look poured from one bucket.
	color *= 0.86 + 0.2 * noise(world.xz / 90.0) + 0.1 * noise(world.xz / 23.0);
	// Farm the flatter grassland in some parts of the map and leave others rough.
	float farmed = smoothstep(0.42, 0.52, noise(world.xz / 330.0 + 4.0)) * smoothstep(0.6, 0.9, grassland) * (1.0 - steep)
		* smoothstep(0.8, 1.6, world.y);
	if (farmed > 0.0) color = mix(color, fields(world.xz, color), farmed);
	// Stony, muddy shores.
	float shore = 1.0 - smoothstep(0.25, 1.1, world.y + 0.7 * (noise(world.xz / 7.0) - 0.5));
	if (shore > 0.0) color = mix(color, texture(gravel_tex, world.xz / 9.0).rgb * vec3(0.3, 0.26, 0.2), shore * 0.85);
	// Wet ground darkens toward the water.
	color *= mix(0.55, 1.0, smoothstep(-0.3, 1.2, world.y));
	// A ford is a stretch of light, shallow water: pale gravel seen through it, in patches, with a ragged edge.
	if (ford > 0.0) {
		float shoal = smoothstep(0.25, 0.75, ford + 0.7 * (noise(world.xz / 6.0) - 0.5));
		float patches = noise(world.xz / 13.0) * 0.6 + noise(world.xz / 4.0) * 0.4;
		vec3 bed = texture(gravel_tex, world.xz / 7.0).rgb * mix(vec3(0.16, 0.30, 0.31), vec3(0.42, 0.56, 0.52), patches);
		color = mix(color, bed, shoal * 0.92);
	}

	// Higher ground is a little drier and paler than the valley bottoms.
	color *= mix(vec3(0.86, 0.9, 0.9), vec3(1.14, 1.08, 0.98), smoothstep(4.0, 34.0, world.y));

	vec3 road = texture(road_tex, uv).rgb;
	// 0.5 is a road's edge (see TerrainView.RoadImage); soften it by about a pixel.
	float soft = clamp(fwidth(max(road.r, max(road.g, road.b))), 0.01, 0.12);
	float any = smoothstep(0.5 - soft, 0.5 + soft, max(road.r, road.g));
	// A gravel verge just outside the asphalt.
	float verge = smoothstep(0.22, 0.42, max(road.r, road.g) + 0.08 * (noise(world.xz / 1.7) - 0.5)) * (1.0 - any);
	float grit = texture(albedo_tex, vec3(world.xz / 6.0, 4.0)).g / max(layer_average[4].g, 0.02);
	color = mix(color, vec3(0.17, 0.15, 0.12) * grit, verge * 0.8);
	float built = smoothstep(0.45, 0.55, road.g - road.r + 0.5);
	vec3 asphalt = mix(vec3(0.115, 0.11, 0.10), vec3(0.075, 0.078, 0.082), built);
	// Paler wheel tracks either side of the middle, and patchy wear.
	float along = max(road.r, road.g);
	float tracks = 1.0 - smoothstep(0.02, 0.14, abs(along - 0.82));
	asphalt *= (1.0 + 0.13 * tracks) * (0.9 + 0.2 * noise(world.xz / 6.0));
	color = mix(color, asphalt * mix(1.0, grit, 0.35), any);
	float planned = smoothstep(0.5 - soft, 0.5 + soft, road.b) * (1.0 - any) * step(0.5, fract((world.x + world.z) / 5.0));
	color = mix(color, vec3(0.75, 0.62, 0.2), planned * 0.7);

	if (show_grid) {
		vec2 g = abs(fract(world.xz / 8.0 - 0.5) - 0.5) * 8.0;
		vec2 w = fwidth(world.xz);
		float line = 1.0 - min(min(g.x / (w.x + 0.12), g.y / (w.y + 0.12)), 1.0);
		color = mix(color, vec3(0.9), line * 0.16);
		for (int i = 0; i < hub_count; i++) {
			float d = distance(world.xz, hubs[i].xy);
			float ring = 1.0 - smoothstep(0.6, 1.4, abs(d - hubs[i].z));
			color = mix(color, vec3(0.75, 0.85, 1.0), max(ring * 0.8, d < hubs[i].z ? 0.07 : 0.0));
		}
	}
	ALBEDO = color;
	// The textures' bumps, laid along the world's X and Z on top of the terrain's own slope.
	vec3 bump = bumps * 2.0 - 1.0;
	// Slopes are lit as if three times as steep, so that gentle relief can be read from above.
	vec3 ground = normalize(flat_normal * vec3(3.0, 1.0, 3.0));
	vec3 tilted = normalize(ground + vec3(bump.x, 0.0, -bump.y) * 0.6 * (1.0 - any * 0.7));
	NORMAL = normalize((VIEW_MATRIX * vec4(tilted, 0.0)).xyz);
	ROUGHNESS = mix(0.95, 0.85, any);
	SPECULAR = 0.2;
}
