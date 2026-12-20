shader_type spatial;

// The one shader for every unit and building (style guide section 5).
// Gray-box models: vertex color is the paint, its alpha is the team mask.
// Generated models: the texture is the paint, pulled toward the palette; vertex alpha is still the team mask.
uniform bool instanced = true;
uniform vec4 team_color : source_color = vec4(1.0);

uniform bool textured = false;
uniform sampler2D albedo_texture : source_color, filter_linear_mipmap_anisotropic;
uniform sampler2D roughness_texture : hint_default_white, filter_linear_mipmap;
uniform sampler2D normal_texture : hint_normal, filter_linear_mipmap;
uniform vec4 roughness_channel = vec4(0.0, 1.0, 0.0, 0.0);
uniform bool has_mask = true;
uniform vec4 paint_color : source_color = vec4(1.0);
/** How far the texture is pulled toward the paint color. */
uniform float tint = 0.6;
/** The brightness a typical surface should end up at. */
uniform float value_target = 0.15;
/** Average linear brightness of the texture, measured by the cleanup script. */
uniform float mean_luminance = 0.2;
/** How strongly a vehicle's side shows on the parts painted for it. Buildings show it in full. */
uniform float team_strength = 0.55;
/** Height of this part above the ground, for the dust near the bottom. */
uniform float part_height = 0.0;

varying vec4 team;
varying float height;

void vertex() {
	team = instanced ? INSTANCE_CUSTOM : team_color;
	height = VERTEX.y + part_height;
}

void fragment() {
	float strength = instanced ? team_strength : 1.0;
	if (textured) {
		vec3 source = texture(albedo_texture, UV).rgb;
		const vec3 weights = vec3(0.2126, 0.7152, 0.0722);
		float paint_luminance = dot(paint_color.rgb, weights);
		float gain = value_target / max(mean_luminance, 0.02);
		float value = dot(source, weights) / max(mean_luminance, 0.02);
		// Normalize brightness across assets, then pull the hue toward the shared palette.
		vec3 normalized = source * mix(1.0, gain, 0.85);
		vec3 base = mix(normalized, paint_color.rgb / paint_luminance * value_target * value, tint);
		float mask = (has_mask ? COLOR.a : 0.0) * strength;
		base = mix(base, team.rgb * clamp(value, 0.6, 1.3), mask);
		float dust = smoothstep(1.4, 0.0, height) * 0.35;
		ALBEDO = mix(base, vec3(0.19, 0.16, 0.11), dust);
		ROUGHNESS = clamp(dot(texture(roughness_texture, UV), roughness_channel), 0.6, 0.85);
		NORMAL_MAP = texture(normal_texture, UV).rgb;
	} else {
		ALBEDO = mix(COLOR.rgb, team.rgb, COLOR.a * strength);
		ROUGHNESS = 0.8;
	}
}
