shader_type spatial;
render_mode unshaded, depth_test_disabled, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

// A vehicle's status display (style guide section 8), the same size on screen at any zoom and drawn over everything:
// a health bar with a border, a thinner borderless fuel bar right under it, and a gas pump while fuel is low.
// Instance data: x is health 0..1, y is fuel 0..1 (negative for a vehicle that burns none), z is 1 when fuel is low.
const vec2 SIZE = vec2(36.0, 31.0);
const float HEALTH_TOP = 20.0;
const float FUEL_TOP = 27.0;
// The pump, 11 by 10 dots; each row's highest bit is its left edge.
const int PUMP[10] = {992, 548, 546, 994, 1018, 1002, 1006, 992, 992, 2032};

uniform vec4 healthy_color : source_color = vec4(0.36, 0.8, 0.36, 1.0);
uniform vec4 damaged_color : source_color = vec4(0.95, 0.82, 0.25, 1.0);
uniform vec4 critical_color : source_color = vec4(0.9, 0.28, 0.3, 1.0);
uniform vec4 fuel_color : source_color = vec4(0.95, 0.66, 0.23, 1.0);
uniform vec4 low_fuel_color : source_color = vec4(0.95, 0.16, 0.16, 1.0);
uniform vec4 back_color : source_color = vec4(0.07, 0.08, 0.09, 1.0);

varying flat vec3 status;

void vertex() {
	status = INSTANCE_CUSTOM.rgb;
	vec4 clip = PROJECTION_MATRIX * (VIEW_MATRIX * vec4(MODEL_MATRIX[3].xyz, 1.0));
	clip.xy += VERTEX.xy * vec2(1.0, sign(PROJECTION_MATRIX[1][1])) * SIZE * 2.0 / VIEWPORT_SIZE * clip.w;
	POSITION = clip;
}

void fragment() {
	vec2 p = UV * SIZE;
	vec3 color = back_color.rgb;
	if (p.y >= FUEL_TOP) {
		if (status.y < 0.0) discard;
		if (p.x / SIZE.x <= status.y) color = status.z > 0.5 ? low_fuel_color.rgb : fuel_color.rgb;
	} else if (p.y >= HEALTH_TOP) {
		bool edge = p.x < 1.0 || p.x > SIZE.x - 1.0 || p.y < HEALTH_TOP + 1.0 || p.y > FUEL_TOP - 1.0;
		if (!edge && (p.x - 1.0) / (SIZE.x - 2.0) <= status.x)
			color = status.x > 0.5 ? healthy_color.rgb : status.x > 0.25 ? damaged_color.rgb : critical_color.rgb;
	} else {
		// The pump sits in a red badge centered above the bars.
		vec2 badge = p - vec2((SIZE.x - 20.0) * 0.5, 0.0);
		if (status.z < 0.5 || badge.x < 0.0 || badge.x >= 20.0 || badge.y >= 18.0) discard;
		color = low_fuel_color.rgb;
		ivec2 dot_at = ivec2(floor((badge - vec2(2.0, 1.5)) / 1.5));
		if (dot_at.x >= 0 && dot_at.x < 11 && dot_at.y >= 0 && dot_at.y < 10 && ((PUMP[dot_at.y] >> (10 - dot_at.x)) & 1) == 1)
			color = vec3(1.0);
	}
	ALBEDO = color;
	ALPHA = 1.0;
}
