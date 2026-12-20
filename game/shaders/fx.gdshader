shader_type spatial;
render_mode unshaded, depth_draw_never, cull_back, shadows_disabled, blend_mix;

// Tracers, flashes and smoke. Instance data is the color, with its alpha.
varying flat vec4 tint;

void vertex() {
	tint = INSTANCE_CUSTOM;
}

void fragment() {
	ALBEDO = tint.rgb;
	ALPHA = tint.a;
}
