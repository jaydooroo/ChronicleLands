// Terrain at 8 pixels per tile, with slow pixel-sized glints rolling across the water, and the seasons:
// fresh greens in spring, turning leaves in autumn, snow creeping south from the northern edge in winter.
// water_mask: one texel per tile, red = 1 for deep water, ~0.55 for shallows, 0 for land.
shader_type canvas_item;

uniform sampler2D water_mask : filter_nearest;
uniform vec2 grid_size;
uniform float spring = 0.0;  // 0..1
uniform float autumn = 0.0;  // 0..1
uniform float snow = 0.0;    // 0..1: how far south the snow reaches
uniform float wet = 0.0;     // 0..1: rain darkens the land

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }

void fragment() {
	vec4 c = texture(TEXTURE, UV);
	float m = texture(water_mask, UV).r;
	vec2 p = floor(UV * grid_size * 8.0);
	if (m > 0.0) {
		float wave = sin(p.x * 0.35 + p.y * 0.9 + TIME * 1.6) * sin(p.x * 0.13 - p.y * 0.21 - TIME * 0.9);
		float glint = step(0.82, wave) * 0.10;
		float swell = sin(p.y * 0.08 + p.x * 0.05 + TIME * 0.6) * 0.025;
		c.rgb += (glint + swell) * m;
		// Northern shallows freeze over in deep winter.
		float ice = step(1.0 - snow * 0.55, (1.0 - UV.y) * 0.8 + hash(p) * 0.2) * step(m, 0.7);
		c.rgb = mix(c.rgb, vec3(0.82, 0.9, 0.95), ice * 0.8);
	} else {
		bool leafy = c.g > c.r && c.g > c.b;
		if (leafy) {
			c.rgb = mix(c.rgb, c.rgb * vec3(0.95, 1.08, 0.92), spring);
			// Autumn: greens turn gold and rust, a few pixels at a time.
			float turn = autumn * (0.6 + 0.4 * hash(p + 3.0));
			vec3 fall = vec3(c.g * 1.15 + 0.06, c.g * 0.82, c.b * 0.55);
			c.rgb = mix(c.rgb, fall, turn);
		}
		// Snow: thickest in the north, a speckled edge where it gives out.
		float lat = 1.0 - UV.y;
		float cover = lat * 0.75 + hash(p) * 0.25;
		float s = smoothstep(1.0 - snow, 1.0 - snow + 0.06, cover);
		c.rgb = mix(c.rgb, vec3(0.93, 0.95, 0.98) - hash(p * 1.7) * 0.05, s * 0.88);
		c.rgb *= 1.0 - wet * 0.12;
	}
	COLOR = c;
}
