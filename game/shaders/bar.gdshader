shader_type spatial;
render_mode unshaded, depth_test_disabled, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

// A unit's status display (style guide section 8), the same size on screen at any zoom and drawn over everything:
// a health bar with a border, thin borderless fuel and ammunition bars under it, and a badge for whichever is low.
// Instance data: x is health 0..1, y is fuel and z ammunition 0..1 (negative for none),
// w adds 1 when fuel is low, 2 when ammunition is, and 4 when a robot has lost the network.
// The quad is wide enough for three badges; the bars sit in the middle of it.
const vec2 SIZE = vec2(62.0, 35.0);
const float BAR = 42.0;
const float HEALTH_TOP = 20.0;
const float FUEL_TOP = 27.0;
const float AMMO_TOP = 31.0;
const float AMMO_HEIGHT = 3.0;
// The pump, 11 by 10 dots; each row's highest bit is its left edge.
const int PUMP[10] = {992, 548, 546, 994, 1018, 1002, 1006, 992, 992, 2032};
// Signal bars struck through.
const int NOLINK[10] = {1027, 515, 259, 155, 91, 59, 251, 219, 1759, 1755};
// Three rounds standing side by side.
const int ROUNDS[10] = {0, 546, 1911, 1911, 1911, 1911, 1911, 0, 1911, 1911};

uniform vec4 healthy_color : source_color = vec4(0.36, 0.8, 0.36, 1.0);
uniform vec4 damaged_color : source_color = vec4(0.95, 0.82, 0.25, 1.0);
uniform vec4 critical_color : source_color = vec4(0.9, 0.28, 0.3, 1.0);
uniform vec4 fuel_color : source_color = vec4(0.95, 0.66, 0.23, 1.0);
uniform vec4 ammo_color : source_color = vec4(0.72, 0.75, 0.36, 1.0);
uniform vec4 low_fuel_color : source_color = vec4(0.95, 0.16, 0.16, 1.0);
uniform vec4 no_link_color : source_color = vec4(0.45, 0.35, 0.75, 1.0);
uniform vec4 back_color : source_color = vec4(0.07, 0.08, 0.09, 1.0);

varying flat vec4 status;

void vertex() {
	status = INSTANCE_CUSTOM;
	vec4 clip = PROJECTION_MATRIX * (VIEW_MATRIX * vec4(MODEL_MATRIX[3].xyz, 1.0));
	clip.xy += VERTEX.xy * vec2(1.0, sign(PROJECTION_MATRIX[1][1])) * SIZE * 2.0 / VIEWPORT_SIZE * clip.w;
	POSITION = clip;
}

void fragment() {
	vec2 p = UV * SIZE;
	vec3 color = back_color.rgb;
	int flags = int(status.w + 0.5);
	bool low_fuel = (flags & 1) != 0, low_ammo = (flags & 2) != 0, no_link = (flags & 4) != 0;
	float bx = p.x - (SIZE.x - BAR) * 0.5;
	if (p.y >= HEALTH_TOP && (bx < 0.0 || bx > BAR)) discard;
	if (p.y >= AMMO_TOP) {
		if (status.z < 0.0 || p.y >= AMMO_TOP + AMMO_HEIGHT) discard;
		if (bx / BAR <= status.z) color = low_ammo ? low_fuel_color.rgb : ammo_color.rgb;
	} else if (p.y >= FUEL_TOP) {
		// A pixel of dark between the two thin bars keeps them apart.
		if (status.y < 0.0) discard;
		if (p.y < FUEL_TOP + 3.0 && bx / BAR <= status.y) color = low_fuel ? low_fuel_color.rgb : fuel_color.rgb;
	} else if (p.y >= HEALTH_TOP) {
		bool edge = bx < 1.0 || bx > BAR - 1.0 || p.y < HEALTH_TOP + 1.0 || p.y > FUEL_TOP - 1.0;
		if (!edge && (bx - 1.0) / (BAR - 2.0) <= status.x)
			color = status.x > 0.5 ? healthy_color.rgb : status.x > 0.25 ? damaged_color.rgb : critical_color.rgb;
	} else {
		// Badges centered above the bars, side by side: pump, rounds, lost link.
		int count = (low_fuel ? 1 : 0) + (low_ammo ? 1 : 0) + (no_link ? 1 : 0);
		float x = p.x - (SIZE.x - (float(count) * 21.0 - 1.0)) * 0.5;
		int slot = int(floor(x / 21.0));
		if (x < 0.0 || slot >= count || p.y >= 18.0) discard;
		x -= float(slot) * 21.0;
		if (x >= 20.0) discard;
		// Which badge is in this slot.
		int kind = low_fuel && slot == 0 ? 0 : low_ammo && slot == (low_fuel ? 1 : 0) ? 1 : 2;
		color = kind == 2 ? no_link_color.rgb : low_fuel_color.rgb;
		ivec2 dot_at = ivec2(floor((vec2(x, p.y) - vec2(2.0, 1.5)) / 1.5));
		if (dot_at.x >= 0 && dot_at.x < 11 && dot_at.y >= 0 && dot_at.y < 10) {
			int row = kind == 0 ? PUMP[dot_at.y] : kind == 1 ? ROUNDS[dot_at.y] : NOLINK[dot_at.y];
			if (((row >> (10 - dot_at.x)) & 1) == 1) color = vec3(1.0);
		}
	}
	ALBEDO = color;
	ALPHA = 1.0;
}
