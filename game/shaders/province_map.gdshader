// Province overlay drawn on top of the painted background map.
// The index image holds a cell value per pixel in RG (0 = outside the slice, 1 = sea zone or
// unassigned, n + 2 = land province n). The palette (1 pixel high, x = cell value) gives each
// cell its tint for the current map mode; its alpha sets how strongly it covers the painting.
shader_type canvas_item;

uniform sampler2D palette : filter_nearest;
uniform int selected_cell = -1;
uniform vec4 border_color : source_color = vec4(0.24, 0.16, 0.10, 0.85);

// Built-in TEXTURE cannot be passed to a function, so fragment() samples and this decodes.
int cell_of(vec4 texel) {
	return int(round(texel.r * 255.0)) + int(round(texel.g * 255.0)) * 256;
}

void fragment() {
	int c = cell_of(texture(TEXTURE, UV));
	if (c < 2) {
		COLOR = vec4(0.0);
	} else {
		vec4 col = texelFetch(palette, ivec2(c, 0), 0);
		vec2 px = TEXTURE_PIXEL_SIZE;
		bool edge = cell_of(texture(TEXTURE, UV + vec2(px.x, 0.0))) != c || cell_of(texture(TEXTURE, UV - vec2(px.x, 0.0))) != c
			|| cell_of(texture(TEXTURE, UV + vec2(0.0, px.y))) != c || cell_of(texture(TEXTURE, UV - vec2(0.0, px.y))) != c;
		if (c == selected_cell) {
			col = vec4(mix(col.rgb, vec3(1.0, 0.95, 0.8), 0.45), 0.8);
		}
		COLOR = edge ? border_color : col;
	}
}
