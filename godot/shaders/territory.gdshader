// Draws nation fills and borders on the GPU.
// owner_tex: one texel per tile. R + G*256 = owner id + 1 (0 = nobody), B = 1 where the tile borders an enemy at war.
// palette: one texel per nation id with that nation's colour.
shader_type canvas_item;

uniform sampler2D owner_tex : filter_nearest;
uniform sampler2D palette : filter_nearest;
uniform vec2 grid_size;
uniform float palette_size;
uniform int selected = -1;
// Fill opacity: strong when zoomed out (a political map), faint up close so towns and fields show through.
uniform float fill_alpha = 0.31;
// Border width in tiles and opacity: about the same few screen pixels at any zoom, and quiet up close so they don't fence the towns in.
uniform float edge = 0.14;
uniform float border_alpha = 0.88;

int owner_at(vec2 cell) {
	vec4 c = texture(owner_tex, (cell + 0.5) / grid_size);
	return int(round(c.r * 255.0)) + int(round(c.g * 255.0)) * 256 - 1;
}

void fragment() {
	vec2 p = UV * grid_size;
	vec2 cell = floor(p);
	vec2 f = p - cell;
	int o = owner_at(cell);
	if (o < 0) {
		COLOR = vec4(0.0);
	} else {
		vec3 col = texture(palette, vec2((float(o) + 0.5) / palette_size, 0.5)).rgb;
		bool border =
			(f.x < edge && owner_at(cell + vec2(-1.0, 0.0)) != o) ||
			(f.x > 1.0 - edge && owner_at(cell + vec2(1.0, 0.0)) != o) ||
			(f.y < edge && owner_at(cell + vec2(0.0, -1.0)) != o) ||
			(f.y > 1.0 - edge && owner_at(cell + vec2(0.0, 1.0)) != o);
		bool front = texture(owner_tex, (cell + 0.5) / grid_size).b > 0.5;
		if (border) {
			COLOR = front ? vec4(0.92, 0.31, 0.22, min(border_alpha + 0.3, 1.0)) : vec4(col, o == selected ? min(border_alpha + 0.3, 1.0) : border_alpha);
		} else {
			COLOR = vec4(col, o == selected ? fill_alpha + 0.16 : fill_alpha);
		}
	}
}
