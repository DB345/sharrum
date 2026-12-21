extends RefCounted
# Single seamless height field. Linear sampling, including mipmaps, is important
# here: the same material is used on a 40 px map glyph and a 1000 px study.
static var tile:Texture2D
const EQUIPMENT=preload("res://scripts/Equipment.gdshader")
const DISTRICT=preload("res://scripts/District.gdshader")
const LAND=preload("res://scripts/Lane.gdshader")
const TIDE=preload("res://scripts/Quay.gdshader")

static func make(shader:Shader)->ShaderMaterial:
    if tile==null:
        var n:=FastNoiseLite.new()
        n.seed=531
        n.frequency=.026
        n.fractal_octaves=5
        n.fractal_gain=.54
        var height:=n.get_seamless_image(256,256,false,false,.19)
        height.generate_mipmaps()
        tile=ImageTexture.create_from_image(height)
    var mat:=ShaderMaterial.new()
    mat.shader=shader
    mat.set_shader_parameter("grain",tile)
    return mat

static func equipment(kind:String,shell:bool,weather:int,mirror:float,compact:=false)->ShaderMaterial:
    var mat:=make(EQUIPMENT)
    var foot:=kind in ["infantry","special_forces",""]
    var plain:=kind.begins_with("air/") or kind.begins_with("sea/")
    mat.set_shader_parameter("compact",compact)
    mat.set_shader_parameter("fabric",foot)
    mat.set_shader_parameter("camouflage",not plain)
    mat.set_shader_parameter("loft",shell)
    mat.set_shader_parameter("weather",weather)
    mat.set_shader_parameter("mirror",mirror)
    return mat
