// Fog of war, laid over the finished picture: a full-screen pass that finds where each pixel is on the map.
shader_type spatial;
render_mode unshaded, blend_mix, depth_test_disabled, depth_draw_never, cull_disabled, fog_disabled;

uniform sampler2D depth_tex : hint_depth_texture, filter_nearest;
// One texel per map cell: 0 never seen, 0.5 seen before, 1 in sight now.
uniform sampler2D mask : filter_linear, repeat_disable;
uniform float world_size;

void vertex() {
	POSITION = vec4(VERTEX.xy, 1.0, 1.0);
}

void fragment() {
	float depth = texture(depth_tex, SCREEN_UV).r;
	if (depth <= 0.000001) discard; // sky
	vec4 view = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, depth, 1.0);
	vec3 world = (INV_VIEW_MATRIX * vec4(view.xyz / view.w, 1.0)).xyz;
	vec2 uv = world.xz / world_size;
	// Four samples around the point, so the edge of sight has no cell-sized steps.
	vec2 t = vec2(0.6) / vec2(textureSize(mask, 0));
	float m = (texture(mask, uv + t).r + texture(mask, uv - t).r
		+ texture(mask, uv + vec2(t.x, -t.y)).r + texture(mask, uv + vec2(-t.x, t.y)).r) * 0.25;
	float known = smoothstep(0.0, 0.5, m);
	ALBEDO = mix(vec3(0.003, 0.004, 0.007), vec3(0.05, 0.06, 0.075), known);
	ALPHA = m < 0.5 ? mix(0.97, 0.5, known) : mix(0.5, 0.0, smoothstep(0.5, 1.0, m));
}
