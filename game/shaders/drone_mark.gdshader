shader_type spatial;
render_mode unshaded, depth_test_disabled, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

// A drone's icon (style guide section 9): a diamond the same size on screen at any zoom, in the team color with a
// light rim. Instance data: rgb is the team color.
const float SIZE = 15.0;

varying flat vec4 team;

void vertex() {
	team = INSTANCE_CUSTOM;
	vec4 clip = PROJECTION_MATRIX * (VIEW_MATRIX * vec4(MODEL_MATRIX[3].xyz, 1.0));
	clip.xy += VERTEX.xy * vec2(1.0, sign(PROJECTION_MATRIX[1][1])) * SIZE * 2.0 / VIEWPORT_SIZE * clip.w;
	POSITION = clip;
}

void fragment() {
	float d = abs(UV.x - 0.5) + abs(UV.y - 0.5);
	if (d > 0.5) discard;
	ALBEDO = d > 0.32 ? vec3(0.95) : team.rgb;
}
