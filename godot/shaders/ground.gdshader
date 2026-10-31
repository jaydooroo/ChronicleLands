// Terrain at 8 pixels per tile, with slow pixel-sized glints rolling across the water.
// water_mask: one texel per tile, red = 1 for deep water, ~0.55 for shallows, 0 for land.
shader_type canvas_item;

uniform sampler2D water_mask : filter_nearest;
uniform vec2 grid_size;

void fragment() {
	vec4 c = texture(TEXTURE, UV);
	float m = texture(water_mask, UV).r;
	if (m > 0.0) {
		vec2 p = floor(UV * grid_size * 8.0);
		float wave = sin(p.x * 0.35 + p.y * 0.9 + TIME * 1.6) * sin(p.x * 0.13 - p.y * 0.21 - TIME * 0.9);
		float glint = step(0.82, wave) * 0.10;
		float swell = sin(p.y * 0.08 + p.x * 0.05 + TIME * 0.6) * 0.025;
		c.rgb += (glint + swell) * m;
	}
	COLOR = c;
}
