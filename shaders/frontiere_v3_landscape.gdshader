shader_type spatial;
render_mode cull_disabled;

uniform sampler2D forest_texture : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D earth_texture : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D sand_texture : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D rock_texture : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform bool sea_surface = false;

varying vec3 world_position;
varying vec3 world_normal;

void vertex() {
	world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_normal = MODEL_NORMAL_MATRIX * NORMAL;
}

float hash_cell(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float field(vec2 p) {
	vec2 i = floor(p);
	vec2 t = smoothstep(vec2(0.0), vec2(1.0), fract(p));
	return mix(mix(hash_cell(i), hash_cell(i + vec2(1.0, 0.0)), t.x),
		mix(hash_cell(i + vec2(0.0, 1.0)), hash_cell(i + vec2(1.0)), t.x), t.y);
}

vec3 varied_sample(sampler2D tex, vec2 p, float metres) {
	float mask = field(p / 28.0);
	vec2 warp = vec2(field(p / 13.0), field(p / 13.0 + vec2(29.0, 51.0))) - 0.5;
	vec2 q = p + warp * 3.2;
	vec2 diagonal = mat2(vec2(0.81, 0.59), vec2(-0.59, 0.81)) * q;
	vec3 a = texture(tex, q / metres).rgb;
	vec3 b = texture(tex, diagonal / (metres * 2.14) + vec2(0.38, 0.16)).rgb;
	return mix(a, b, smoothstep(0.11, 0.88, mask));
}

vec3 cliff_tex(vec3 p, vec3 n) {
	vec3 weight = pow(abs(normalize(n)), vec3(4.0));
	weight /= max(0.001, weight.x + weight.y + weight.z);
	vec3 x = varied_sample(rock_texture, p.zy, 9.0);
	vec3 y = varied_sample(rock_texture, p.xz, 9.0);
	vec3 z = varied_sample(rock_texture, p.xy, 9.0);
	return x * weight.x + y * weight.y + z * weight.z;
}

void fragment() {
	vec3 p = world_position;
	float variation = field(p.xz / 24.0);
	float dry = 1.0 - smoothstep(120.0, 360.0, length(p.xz - vec2(380.0, 350.0)));
	float alpine = 1.0 - smoothstep(105.0, 295.0, length(p.xz - vec2(-380.0, 350.0)));
	vec2 drift = vec2(p.x + p.z * 0.63, p.z - p.x * 0.63);
	float flakes = field(drift / 2.45 + vec2(7.0, 41.0));
	float drifts = field(drift / 37.0) * 0.68 + field(drift / 11.0) * 0.32;
	vec3 snow_tint = vec3(0.65, 0.71, 0.76) * mix(0.78, 1.08, flakes) * mix(0.91, 1.10, drifts);
	ROUGHNESS = 0.94;
	if (sea_surface || UV.x > 1.5) {
		float swell = sin(p.x * 0.15 + p.z * 0.09 + TIME * 1.25);
		float ripple = sin(p.z * 0.37 - p.x * 0.1 - TIME * 2.4 + swell);
		float detail = 1.0 - smoothstep(100.0, 900.0, distance(CAMERA_POSITION_WORLD, p));
		float glint = smoothstep(0.72, 0.98, swell * 0.36 + ripple * 0.64) * detail;
		ALBEDO = mix(vec3(0.012, 0.074, 0.11), vec3(0.10, 0.27, 0.34), 0.16 + glint * 0.42);
		EMISSION = ALBEDO * 0.15;
		ROUGHNESS = 0.34;
	} else if (UV.x > 0.5) {
		vec3 sample_rock = cliff_tex(p, world_normal);
		float rock_luma = dot(sample_rock, vec3(0.2126, 0.7152, 0.0722));
		vec3 cool_rock = mix(vec3(rock_luma), sample_rock, 0.24) * vec3(0.73, 0.88, 1.05);
		vec3 rock = mix(cool_rock, sample_rock * vec3(1.1, 0.92, 0.71), dry);
		float strata = field(vec2((p.x + p.z * 0.37) / 46.0, p.y / 5.2 + variation));
		rock *= mix(0.72, 1.22, strata) * mix(0.85, 1.13, variation);
		float up = normalize(world_normal).y;
		float moss = (1.0 - dry) * smoothstep(0.45, 0.83, up) * smoothstep(0.29, 0.73, variation);
		vec3 slope_ground = varied_sample(forest_texture, p.xz, 6.0) * vec3(0.54, 0.85, 0.49);
		rock = mix(rock, slope_ground, moss * 0.60);
		float snow = alpine * smoothstep(44.0, 74.0, p.y) * smoothstep(0.23, 0.88, up + (drifts - 0.5) * 0.16);
		ALBEDO = mix(rock, snow_tint, snow);
	} else {
		vec3 forest = varied_sample(forest_texture, p.xz, 5.0) * vec3(0.79, 1.16, 0.66);
		forest = mix(forest, vec3(0.082, 0.143, 0.058), 0.29);
		vec3 earth = varied_sample(earth_texture, p.xz, 6.0);
		vec3 sand = varied_sample(sand_texture, p.xz, 7.0) * vec3(1.12, 0.92, 0.72);
		vec3 ground = mix(forest * mix(0.74, 1.13, variation), sand, dry * 0.92);
		float snow = alpine * smoothstep(32.0, 49.0, p.y) * smoothstep(0.25, 0.72, drifts);
		ground = mix(ground, snow_tint, snow);
		float path = 1.0 - smoothstep(2.0, 10.0, UV.y + variation * 2.0);
		ALBEDO = mix(ground, mix(earth, sand, dry * 0.6), path * 0.88);
	}
}
