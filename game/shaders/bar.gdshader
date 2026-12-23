shader_type spatial;
render_mode unshaded, depth_test_disabled, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

// A unit's status display (style guide section 8), the same size on screen at any zoom and drawn over everything.
// It is either a health bar or a row of warning badges; fuel and ammunition have no bars.
// Instance data: x is health 0..1 (negative for no bar), y is fuel (0 fine, 1 low, 2 empty; 3 and 4 for charge) and z ammunition,
// w adds 1 when a robot has lost the network, 4 when that is an enemy jammer's doing, and 2 when the display hangs below its
// anchor instead of above it.
const vec2 SIZE = vec2(62.0, 27.0);
const float BAR = 42.0;
const float HEALTH_TOP = 20.0;
// The pump, 11 by 10 dots; each row's highest bit is its left edge.
const int PUMP[10] = {992, 548, 546, 994, 1018, 1002, 1006, 992, 992, 2032};
// A bolt: charge.
const int BOLT[10] = {56, 112, 224, 508, 56, 112, 224, 384, 256, 0};
// Signal bars struck through.
const int NOLINK[10] = {1027, 515, 259, 155, 91, 59, 251, 219, 1759, 1755};
// Two jagged waves: jammed.
const int JAMMED[10] = {0, 546, 1911, 1501, 136, 0, 546, 1911, 1501, 136};
// Three rounds standing side by side.
const int ROUNDS[10] = {0, 546, 1911, 1911, 1911, 1911, 1911, 0, 1911, 1911};

uniform vec4 healthy_color : source_color = vec4(0.36, 0.8, 0.36, 1.0);
uniform vec4 damaged_color : source_color = vec4(0.95, 0.82, 0.25, 1.0);
uniform vec4 critical_color : source_color = vec4(0.9, 0.28, 0.3, 1.0);
uniform vec4 low_color : source_color = vec4(0.98, 0.83, 0.18, 1.0);
uniform vec4 empty_color : source_color = vec4(0.95, 0.16, 0.16, 1.0);
uniform vec4 no_link_color : source_color = vec4(0.45, 0.35, 0.75, 1.0);
uniform vec4 jammed_color : source_color = vec4(0.85, 0.2, 0.55, 1.0);
uniform vec4 back_color : source_color = vec4(0.07, 0.08, 0.09, 1.0);

varying flat vec4 status;

void vertex() {
	status = INSTANCE_CUSTOM;
	vec4 clip = PROJECTION_MATRIX * (VIEW_MATRIX * vec4(MODEL_MATRIX[3].xyz, 1.0));
	vec2 corner = VERTEX.xy * SIZE;
	// Below: move the whole quad down so that the bar's top sits just under the anchor.
	if ((int(status.w + 0.5) & 2) != 0) corner.y -= HEALTH_TOP * 0.5 + 8.0;
	clip.xy += corner * vec2(1.0, sign(PROJECTION_MATRIX[1][1])) * 2.0 / VIEWPORT_SIZE * clip.w;
	POSITION = clip;
}

void fragment() {
	vec2 p = UV * SIZE;
	vec3 color = back_color.rgb;
	if (p.y >= HEALTH_TOP) {
		float bx = p.x - (SIZE.x - BAR) * 0.5;
		if (status.x < 0.0 || bx < 0.0 || bx > BAR) discard;
		bool edge = bx < 1.0 || bx > BAR - 1.0 || p.y < HEALTH_TOP + 1.0 || p.y > SIZE.y - 1.0;
		if (!edge && (bx - 1.0) / (BAR - 2.0) <= status.x)
			color = status.x > 0.5 ? healthy_color.rgb : status.x > 0.25 ? damaged_color.rgb : critical_color.rgb;
	} else {
		// Badges centered side by side: pump, rounds, lost link.
		int fuel = int(status.y + 0.5), ammo = int(status.z + 0.5);
		bool no_link = (int(status.w + 0.5) & 1) != 0;
		bool jammed = (int(status.w + 0.5) & 4) != 0;
		int count = (fuel > 0 ? 1 : 0) + (ammo > 0 ? 1 : 0) + (no_link ? 1 : 0);
		float x = p.x - (SIZE.x - (float(count) * 21.0 - 1.0)) * 0.5;
		int slot = int(floor(x / 21.0));
		if (x < 0.0 || slot >= count || p.y >= 18.0) discard;
		x -= float(slot) * 21.0;
		if (x >= 20.0) discard;
		// Which badge is in this slot.
		int kind = fuel > 0 && slot == 0 ? 0 : ammo > 0 && slot == (fuel > 0 ? 1 : 0) ? 1 : 2;
		bool charge = fuel > 2;
		int level = kind == 0 ? (charge ? fuel - 2 : fuel) : ammo;
		color = kind == 2 ? (jammed ? jammed_color.rgb : no_link_color.rgb) : level == 2 ? empty_color.rgb : low_color.rgb;
		// White on red and purple; dark on yellow, where white would not show.
		vec3 ink = kind != 2 && level == 1 ? back_color.rgb : vec3(1.0);
		ivec2 dot_at = ivec2(floor((vec2(x, p.y) - vec2(2.0, 1.5)) / 1.5));
		if (dot_at.x >= 0 && dot_at.x < 11 && dot_at.y >= 0 && dot_at.y < 10) {
			int row = kind == 0 ? (charge ? BOLT[dot_at.y] : PUMP[dot_at.y]) : kind == 1 ? ROUNDS[dot_at.y] : jammed ? JAMMED[dot_at.y] : NOLINK[dot_at.y];
			if (((row >> (10 - dot_at.x)) & 1) == 1) color = ink;
		}
	}
	ALBEDO = color;
	ALPHA = 1.0;
}
