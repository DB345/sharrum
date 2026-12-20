shader_type spatial;
render_mode blend_add, unshaded, cull_disabled, depth_draw_never;
void fragment() {
    vec2 radius=UV*2.-1.;
    float d=dot(radius,radius);
    ALBEDO=COLOR.rgb;
    ALPHA=(.38*exp(-3.6*d)+.39*exp(-14.*d))*(1.-smoothstep(.47,1.,d));
}
