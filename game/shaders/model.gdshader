shader_type spatial;

// Gray-box models: vertex color is the paint, its alpha is the team mask.
uniform bool instanced = true;
uniform vec4 team_color : source_color = vec4(1.0);

varying vec4 team;

void vertex() {
	team = instanced ? INSTANCE_CUSTOM : team_color;
}

void fragment() {
	ALBEDO = mix(COLOR.rgb, team.rgb, COLOR.a);
	ROUGHNESS = 0.8;
}
