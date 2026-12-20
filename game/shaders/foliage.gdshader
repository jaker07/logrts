shader_type spatial;
// Leaves and grass: cut-out cards seen from both sides, each plant a little different in color, swaying gently.
render_mode cull_disabled;

uniform sampler2D atlas : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
uniform float sway = 0.1;

varying vec3 tint;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }

void vertex() {
	vec3 root = MODEL_MATRIX[3].xyz;
	// Warmer or cooler, lighter or darker, from one plant to the next.
	tint = mix(vec3(0.86, 0.94, 0.9), vec3(1.16, 1.08, 0.86), hash(root.xz)) * (0.82 + 0.34 * hash(root.zx + 7.0));
	float gust = sin(TIME * 1.4 + root.x * 0.09 + root.z * 0.07 + VERTEX.y * 0.6);
	VERTEX.xz += vec2(gust, gust * 0.6) * sway * clamp(VERTEX.y * 0.3, 0.0, 1.0);
}

void fragment() {
	vec4 leaf = texture(atlas, UV);
	// Smaller mipmaps thin the leaves out; make up for it so that distant crowns stay full.
	float mip = textureQueryLod(atlas, UV).y;
	ALPHA = leaf.a * (1.0 + max(mip, 0.0) * 0.3);
	ALPHA_SCISSOR_THRESHOLD = 0.45;
	ALBEDO = leaf.rgb * COLOR.rgb * tint;
	// Both sides are lit by the normal the mesh gives.
	if (!FRONT_FACING) NORMAL = -NORMAL;
	BACKLIGHT = ALBEDO * 0.6;
	ROUGHNESS = 0.9;
	SPECULAR = 0.15;
}
