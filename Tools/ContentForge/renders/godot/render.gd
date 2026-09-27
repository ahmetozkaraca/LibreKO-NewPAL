extends SceneTree
# Renders shots of one zone. Run through Tools/ContentForge/renders/render.py, which writes the job file:
#   godot --path Tools/ContentForge/renders/godot --script render.gd -- <job.json>
# Job: {"client": <Client dir>, "stem": "zone_021", "shots": [{"out", "size", "ortho", "eye", "target",
#       "fov", "extent", "light": {...}}]}. Positions are zone metres (x, y, z) as the client uses them.
# Optional: "city" (a city.json path; its kit pieces load from res://assets/original/kits, so the project
# must hold the imported kits, see renders/kitproject.py) and "flat" ({"size", "y"}: a flat test ground
# instead of the zone terrain).

const CELL := 4.0
const APRON := [8.0, 24.0, 60.0, 140.0, 300.0, 600.0, 1100.0, 1800.0]
const LAYER_COUNT := 16
const SETTLE_FRAMES := 6
const KIT_DIR := "res://assets/original/kits/"
const CITY_GROUNDED := 1
const CITY_STRUCTURE := 2

var job: Dictionary
var client := ""
var stem := ""
var vp: SubViewport
var cam: Camera3D
var sun: DirectionalLight3D
var env: Environment
var sky_mat: ShaderMaterial
var world_root: Node3D
var lights_root: Node3D
var heights := PackedFloat32Array()
var n := 0
var shot_index := -1
var wait := 0
var glow_spots := []
var water_mats := []
var terrain3d: Node3D
var cell := CELL


func _init() -> void:
	var args := OS.get_cmdline_user_args()
	job = JSON.parse_string(FileAccess.get_file_as_string(args[0]))
	client = job["client"]
	stem = job["stem"]
	vp = SubViewport.new()
	vp.render_target_update_mode = SubViewport.UPDATE_ALWAYS
	vp.msaa_3d = Viewport.MSAA_8X
	vp.screen_space_aa = Viewport.SCREEN_SPACE_AA_FXAA
	vp.positional_shadow_atlas_size = 4096
	root.add_child(vp)
	world_root = Node3D.new()
	vp.add_child(world_root)
	lights_root = Node3D.new()
	vp.add_child(lights_root)
	if job.has("flat"):
		build_flat(job["flat"])
	else:
		if job.get("t3d") == null:
			build_terrain()
		else:
			load_heights(float(job["t3d"]["cell"]))
		build_water()
		build_scenery()
	if job.has("city"):
		build_city(str(job["city"]))
	build_environment()


func load_png(path: String) -> Image:
	var f := FileAccess.open(path, FileAccess.READ)
	var img := Image.new()
	img.load_png_from_buffer(f.get_buffer(f.get_length()))
	return img


func ko(v: Array) -> Vector3:
	return Vector3(-float(v[0]), float(v[1]), float(v[2]))


func h_at(i: int, j: int) -> float:
	return heights[clampi(j, 0, n - 1) * n + clampi(i, 0, n - 1)]


func terrain_material() -> ShaderMaterial:
	var dir := client + "/assets/terrain/" + stem
	var ground = JSON.parse_string(FileAccess.get_file_as_string(dir + "/ground.json"))
	var images: Array[Image] = []
	var scales := PackedFloat32Array()
	for layer in ground["layers"]:
		var img := load_png(client + "/assets/original/ground/" + str(layer["texture"]) + ".png")
		img.generate_mipmaps()
		images.append(img)
		scales.append(float(layer["scale"]))
	while scales.size() < LAYER_COUNT:
		scales.append(1.0)
	var tiles := Texture2DArray.new()
	tiles.create_from_images(images)
	var shader := Shader.new()
	shader.code = FileAccess.get_file_as_string(client + "/shaders/terrain_blend.gdshader")
	var mat := ShaderMaterial.new()
	mat.shader = shader
	mat.set_shader_parameter("tiles", tiles)
	mat.set_shader_parameter("splat", ImageTexture.create_from_image(load_png(dir + "/splat.png")))
	mat.set_shader_parameter("cell_size", CELL)
	mat.set_shader_parameter("map_cells", n - 1)
	mat.set_shader_parameter("layer_count", images.size())
	mat.set_shader_parameter("layer_scale", scales)
	return mat


func h_bilinear(x: float, z: float) -> float:
	if n == 0:
		return flat_y
	var gx := clampf(x / cell, 0.0, n - 1.001)
	var gz := clampf(z / cell, 0.0, n - 1.001)
	var i := int(gx)
	var j := int(gz)
	var fx := gx - i
	var fz := gz - j
	if fx + fz <= 1.0:
		return h_at(i, j) + (h_at(i + 1, j) - h_at(i, j)) * fx + (h_at(i, j + 1) - h_at(i, j)) * fz
	return h_at(i + 1, j + 1) + (h_at(i, j + 1) - h_at(i + 1, j + 1)) * (1.0 - fx) 		+ (h_at(i + 1, j) - h_at(i + 1, j + 1)) * (1.0 - fz)


var flat_y := 0.0


func build_flat(f: Dictionary) -> void:
	var size := float(f.get("size", 200.0))
	flat_y = float(f.get("y", 0.0))
	var plane := PlaneMesh.new()
	plane.size = Vector2(size, size)
	var mat := StandardMaterial3D.new()
	var img := load_png(client + "/assets/original/ground/" + str(f.get("texture", "grass")) + ".png")
	img.generate_mipmaps()
	mat.albedo_texture = ImageTexture.create_from_image(img)
	mat.uv1_scale = Vector3(size / 4.0, size / 4.0, 1.0)
	mat.roughness = 1.0
	plane.material = mat
	var mi := MeshInstance3D.new()
	mi.mesh = plane
	var c: Array = f.get("center", [0.0, 0.0])
	mi.position = Vector3(-float(c[0]), flat_y, float(c[1]))
	world_root.add_child(mi)


func build_city(path: String) -> void:
	var city = JSON.parse_string(FileAccess.get_file_as_string(path))
	var pieces: Array = city["pieces"]
	var groups := {}
	for it in city["items"]:
		var k := int(it[0])
		var y := float(it[2])
		if int(it[6]) & CITY_GROUNDED:
			y += h_bilinear(float(it[1]), float(it[3]))
		var s: Array = it[5]
		var basis := Basis(Vector3.UP, -float(it[4])) * Basis.from_scale(Vector3(float(s[0]), float(s[1]), float(s[2])))
		if not groups.has(k):
			groups[k] = []
		groups[k].append(Transform3D(basis, Vector3(-float(it[1]), y, float(it[3]))))
	var missing := 0
	for k in groups:
		var res_path: String = KIT_DIR + str(pieces[k]) + ".gltf"
		var scene := load(res_path) as PackedScene
		if scene == null:
			missing += 1
			continue
		var root3d := scene.instantiate() as Node3D
		for mi in root3d.find_children("*", "MeshInstance3D", true, false):
			var local: Transform3D = mi.transform
			var node: Node = mi.get_parent()
			while node != null and node != root3d:
				if node is Node3D:
					local = (node as Node3D).transform * local
				node = node.get_parent()
			var am := mi.mesh as ArrayMesh
			if am != null:
				for si in am.get_surface_count():
					var mat := am.surface_get_material(si) as BaseMaterial3D
					if mat != null and am.surface_get_format(si) & Mesh.ARRAY_FORMAT_COLOR:
						mat.vertex_color_use_as_albedo = true
			var list: Array = groups[k]
			var mm := MultiMesh.new()
			mm.transform_format = MultiMesh.TRANSFORM_3D
			mm.mesh = mi.mesh
			mm.instance_count = list.size()
			for q in list.size():
				mm.set_instance_transform(q, list[q] * local)
			var mmi := MultiMeshInstance3D.new()
			mmi.multimesh = mm
			world_root.add_child(mmi)
		root3d.free()
	for lamp in city.get("lights", []):
		glow_spots.append(["lantern", Vector3(-float(lamp[0]), float(lamp[1]), float(lamp[2]))])
	print("city: ", city["items"].size(), " pieces, ", groups.size(), " kinds, ", missing, " missing")


func build_terrain() -> void:
	var hm := load_png(client + "/assets/terrain/" + stem + "/heightmap.png")
	n = hm.get_width()
	heights = hm.get_data().to_float32_array()
	var verts := PackedVector3Array()
	var idx := PackedInt32Array()
	verts.resize(n * n)
	for j in n:
		for i in n:
			verts[j * n + i] = Vector3(-i * CELL, heights[j * n + i], j * CELL)
	for j in n - 1:
		for i in n - 1:
			var a := j * n + i
			idx.append_array([a, a + n + 1, a + 1, a, a + n, a + n + 1])
	var ring := apron_ring()
	var base := verts.size()
	verts.append_array(ring[0])
	var per: int = ring[1]
	for r in APRON.size():
		for k in per:
			var k2 := (k + 1) % per
			var inner0: int
			var inner1: int
			if r == 0:
				inner0 = edge_index(k)
				inner1 = edge_index(k2)
			else:
				inner0 = base + (r - 1) * per + k
				inner1 = base + (r - 1) * per + k2
			var outer0 := base + r * per + k
			var outer1 := base + r * per + k2
			idx.append_array([inner0, outer1, outer0, inner0, inner1, outer1])
	var normals := PackedVector3Array()
	normals.resize(verts.size())
	for t in range(0, idx.size(), 3):
		var fn := (verts[idx[t + 2]] - verts[idx[t]]).cross(verts[idx[t + 1]] - verts[idx[t]])
		for k in 3:
			normals[idx[t + k]] += fn
	var up_count := 0
	for k in normals.size():
		normals[k] = normals[k].normalized()
		if normals[k].y > 0.0:
			up_count += 1
	if up_count < normals.size() / 2:
		for k in normals.size():
			normals[k] = -normals[k]
	var arrays := []
	arrays.resize(Mesh.ARRAY_MAX)
	arrays[Mesh.ARRAY_VERTEX] = verts
	arrays[Mesh.ARRAY_NORMAL] = normals
	arrays[Mesh.ARRAY_INDEX] = idx
	var mesh := ArrayMesh.new()
	mesh.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, arrays)
	var mi := MeshInstance3D.new()
	mi.mesh = mesh
	mi.material_override = terrain_material()
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_DOUBLE_SIDED
	world_root.add_child(mi)


func load_heights(cell_size: float) -> void:
	var hm := load_png(client + "/assets/terrain/" + stem + "/heightmap.png")
	n = hm.get_width()
	heights = hm.get_data().to_float32_array()
	cell = cell_size


func load_dds(path: String) -> Image:
	var img := Image.new()
	img.load_dds_from_buffer(FileAccess.get_file_as_bytes(path))
	return img


func raw_image(path: String, side: int, format: int) -> Image:
	return Image.create_from_data(side, side, false, format, FileAccess.get_file_as_bytes(path))


func build_terrain3d(t: Dictionary) -> void:
	var side := int(t["side"])
	terrain3d = ClassDB.instantiate("Terrain3D")
	terrain3d.set("region_size", int(t["region"]))
	terrain3d.set("vertex_spacing", float(t["cell"]))
	terrain3d.set("mesh_size", int(t["mesh_size"]))
	terrain3d.set("mesh_lods", int(t["mesh_lods"]))
	terrain3d.set("collision_mode", 0)
	terrain3d.set("show_checkered", false)
	world_root.add_child(terrain3d)
	var mat = terrain3d.get("material")
	mat.set("world_background", 0)
	mat.set("show_checkered", false)
	var shader: Dictionary = t["shader"]
	for key in shader:
		var v = shader[key]
		if v is Array:
			v = Color(float(v[0]), float(v[1]), float(v[2])) if v.size() >= 3 else Vector2(float(v[0]), float(v[1]))
		mat.call("set_shader_param", key, v)
	var assets = terrain3d.get("assets")
	var i := 0
	for l in t["layers"]:
		var ta = ClassDB.instantiate("Terrain3DTextureAsset")
		ta.set("name", l["name"])
		ta.set("albedo_texture", ImageTexture.create_from_image(load_dds(client + "/assets/original/ground3d/" + l["albedo"])))
		ta.set("normal_texture", ImageTexture.create_from_image(load_dds(client + "/assets/original/ground3d/" + l["normal"])))
		ta.set("uv_scale", 1.0 / float(l["metresPerRepeat"]))
		var tint: Array = l.get("tint", [1, 1, 1])
		ta.set("albedo_color", Color(float(tint[0]), float(tint[1]), float(tint[2])))
		ta.set("normal_depth", float(l.get("normalDepth", 1.0)))
		ta.set("roughness", float(l.get("roughness", 0.0)))
		ta.set("detiling_rotation", float(l.get("detileRotation", 0.0)))
		ta.set("detiling_shift", float(l.get("detileShift", 0.0)))
		assets.call("set_texture", i, ta)
		i += 1
	var images := [raw_image(t["height"], side, Image.FORMAT_RF), raw_image(t["control"], side, Image.FORMAT_RF),
		raw_image(t["color"], side, Image.FORMAT_RGBA8)]
	var origin: Array = t["origin"]
	terrain3d.get("data").call("import_images", images, Vector3(float(origin[0]), 0.0, float(origin[1])), 0.0, 1.0)


func edge_index(k: int) -> int:
	var side := n - 1
	if k < side:
		return k
	if k < 2 * side:
		return (k - side) * n + side
	if k < 3 * side:
		return side * n + (side - (k - 2 * side))
	return (side - (k - 3 * side)) * n


func apron_ring() -> Array:
	var side := n - 1
	var per := 4 * side
	var ext := side * CELL
	var c := Vector2(ext * 0.5, ext * 0.5)
	var noise := FastNoiseLite.new()
	noise.seed = hash(stem)
	noise.frequency = 0.004
	var pts := PackedVector3Array()
	for r in APRON.size():
		var d: float = APRON[r]
		for k in per:
			var e := edge_index(k)
			var ei := e % n
			var ej := e / n
			var p := Vector2(ei * CELL, ej * CELL)
			var out := (p - c)
			var dir := Vector2(signf(out.x) if absf(out.x) > ext * 0.5 - 1.0 else 0.0,
				signf(out.y) if absf(out.y) > ext * 0.5 - 1.0 else 0.0).normalized()
			var q := p + dir * d
			var rise := 40.0 * (1.0 - exp(-d / 250.0)) + 90.0 * smoothstep(300.0, 1800.0, d)
			var hn := noise.get_noise_2d(q.x, q.y) * 0.5 + 0.5
			var y := h_at(ei, ej) + rise * (0.4 + 1.2 * hn)
			pts.append(Vector3(-q.x, y, q.y))
	return [pts, per]


func build_water() -> void:
	var path := client + "/assets/terrain/" + stem + "/water.json"
	if not FileAccess.file_exists(path):
		return
	var patches = JSON.parse_string(FileAccess.get_file_as_string(path))
	var client_water: bool = job.get("t3d") != null
	var shader := client_water_shader() if client_water else load("res://water.gdshader") as Shader
	for p in patches:
		var cols := int(p["cols"])
		var rows := int(p["rows"])
		var vs: Array = p["verts"]
		var verts := PackedVector3Array()
		for v in vs:
			verts.append(ko(v))
		var idx := PackedInt32Array()
		for r in rows - 1:
			for c in cols - 1:
				var a := r * cols + c
				idx.append_array([a, a + 1, a + cols + 1, a, a + cols + 1, a + cols])
		var normals := PackedVector3Array()
		normals.resize(verts.size())
		for t in range(0, idx.size(), 3):
			var fn := (verts[idx[t + 1]] - verts[idx[t]]).cross(verts[idx[t + 2]] - verts[idx[t]])
			if fn.y < 0.0:
				fn = -fn
			for k in 3:
				normals[idx[t + k]] += fn
		for k in normals.size():
			normals[k] = normals[k].normalized() if normals[k].length() > 0.0 else Vector3.UP
		var arrays := []
		arrays.resize(Mesh.ARRAY_MAX)
		arrays[Mesh.ARRAY_VERTEX] = verts
		arrays[Mesh.ARRAY_NORMAL] = normals
		arrays[Mesh.ARRAY_INDEX] = idx
		var mesh := ArrayMesh.new()
		mesh.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, arrays)
		var mat := ShaderMaterial.new()
		mat.shader = shader
		if client_water:
			client_water_params(mat, not str(p["tex"]).contains("pond"))
		else:
			water_mats.append(mat)
		var mi := MeshInstance3D.new()
		mi.mesh = mesh
		mi.material_override = mat
		mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		world_root.add_child(mi)


func client_water_shader() -> Shader:
	var shader := Shader.new()
	shader.code = "shader_type spatial;\nrender_mode specular_schlick_ggx;\n" \
		+ FileAccess.get_file_as_string(client + "/shaders/water.gdshaderinc")
	return shader


func wave_normal(seed: int) -> ImageTexture:
	var noise := FastNoiseLite.new()
	noise.seed = seed
	noise.frequency = 0.02
	noise.fractal_octaves = 3
	var img := noise.get_seamless_image(256, 256)
	img.convert(Image.FORMAT_RGBA8)
	img.bump_map_to_normal_map(6.0)
	img.generate_mipmaps()
	return ImageTexture.create_from_image(img)


# The river and pond parameters Client/src/Terrain/Water.cs sets on the client water material.
func client_water_params(mat: ShaderMaterial, flowing: bool) -> void:
	var water: Dictionary = job["t3d"].get("water", {})
	mat.set_shader_parameter("wave_normal_a", wave_normal(1337))
	mat.set_shader_parameter("wave_normal_b", wave_normal(7919))
	for key in water:
		var v = water[key]
		if key.begins_with("scroll"):
			var pair: Array = v[0] if flowing else v[1]
			v = Vector2(float(pair[0]), float(pair[1]))
		elif v is Array:
			v = Color(float(v[0]), float(v[1]), float(v[2]))
		mat.set_shader_parameter(key, v)


func model_mesh(name: String) -> Mesh:
	var f := FileAccess.open(client + "/assets/original/objects/" + name + ".glb", FileAccess.READ)
	if f == null:
		return null
	var doc := GLTFDocument.new()
	var state := GLTFState.new()
	if doc.append_from_buffer(f.get_buffer(f.get_length()), "", state) != OK:
		return null
	var scene := doc.generate_scene(state)
	var found: Mesh = null
	for m in scene.find_children("*", "MeshInstance3D", true, false):
		found = m.mesh
		break
	if found != null:
		for s in found.get_surface_count():
			var mat = found.surface_get_material(s)
			if mat is StandardMaterial3D:
				mat.vertex_color_use_as_albedo = true
				if mat.emission_enabled:
					mat.emission_energy_multiplier = 2.5
	scene.free()
	return found


func build_scenery() -> void:
	var items = JSON.parse_string(FileAccess.get_file_as_string(client + "/assets/terrain/" + stem + "/placements.json"))
	var groups := {}
	for o in items:
		var name := str(o["name"])
		if not groups.has(name):
			groups[name] = []
		var r: Array = o["r"]
		var s: Array = o["s"]
		var q := Quaternion(float(r[0]), -float(r[1]), -float(r[2]), float(r[3])).normalized()
		var basis := Basis(q) * Basis.from_scale(Vector3(float(s[0]), float(s[1]), float(s[2])))
		groups[name].append(Transform3D(basis, ko(o["p"])))
		if name.contains("warp_stone") or name.contains("campfire") or name.contains("lava_rock") or name.contains("portal"):
			glow_spots.append([name, ko(o["p"])])
	for name in groups:
		var mesh := model_mesh(name)
		if mesh == null:
			continue
		var list: Array = groups[name]
		var mm := MultiMesh.new()
		mm.transform_format = MultiMesh.TRANSFORM_3D
		mm.mesh = mesh
		mm.instance_count = list.size()
		for k in list.size():
			mm.set_instance_transform(k, list[k])
		var mmi := MultiMeshInstance3D.new()
		mmi.multimesh = mm
		world_root.add_child(mmi)


func build_environment() -> void:
	sky_mat = ShaderMaterial.new()
	sky_mat.shader = load("res://sky.gdshader")
	var sky := Sky.new()
	sky.sky_material = sky_mat
	sky.radiance_size = Sky.RADIANCE_SIZE_256
	env = Environment.new()
	env.background_mode = Environment.BG_SKY
	env.sky = sky
	env.tonemap_mode = Environment.TONE_MAPPER_ACES
	env.ssao_enabled = true
	env.ssao_radius = 2.0
	env.ssao_intensity = 1.6
	env.glow_enabled = true
	env.glow_intensity = 0.6
	env.glow_bloom = 0.05
	env.glow_hdr_threshold = 1.1
	env.fog_enabled = true
	env.adjustment_enabled = true
	var we := WorldEnvironment.new()
	we.environment = env
	vp.add_child(we)
	sun = DirectionalLight3D.new()
	sun.shadow_enabled = true
	sun.directional_shadow_mode = DirectionalLight3D.SHADOW_PARALLEL_4_SPLITS
	sun.shadow_blur = 1.5
	vp.add_child(sun)
	cam = Camera3D.new()
	cam.far = 6000.0
	cam.near = 0.3
	vp.add_child(cam)


func col(v: Array) -> Color:
	return Color(float(v[0]), float(v[1]), float(v[2]))


func apply_shot(s: Dictionary) -> void:
	var size: Array = s["size"]
	vp.size = Vector2i(int(size[0]), int(size[1]))
	var l: Dictionary = s["light"]
	var sd := ko(l["sun_dir"]).normalized()
	sun.look_at_from_position(sd * 1000.0, Vector3.ZERO, Vector3.UP if absf(sd.y) < 0.99 else Vector3.FORWARD)
	sun.light_color = col(l["sun_color"])
	sun.light_energy = float(l["sun_energy"])
	sun.directional_shadow_max_distance = float(s.get("shadow_distance", 600.0))
	env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	env.ambient_light_color = col(l["ambient"])
	env.ambient_light_energy = float(l["ambient_energy"])
	env.reflected_light_source = Environment.REFLECTION_SOURCE_SKY
	env.tonemap_exposure = float(l["exposure"])
	env.fog_light_color = col(l["fog_color"])
	env.fog_density = float(l["fog_density"])
	env.fog_sun_scatter = float(l.get("fog_sun_scatter", 0.2))
	env.fog_aerial_perspective = float(l.get("aerial", 0.4))
	env.fog_height = float(l.get("fog_height", 0.0))
	env.fog_height_density = float(l.get("fog_height_density", 0.0))
	env.adjustment_contrast = float(l.get("contrast", 1.05))
	env.adjustment_saturation = float(l.get("saturation", 1.1))
	env.glow_intensity = float(l.get("glow", 0.6))
	for key in ["zenith", "horizon", "ground", "glow_color", "cloud_lit", "cloud_shade"]:
		sky_mat.set_shader_parameter(key, col(l[key]))
	for key in ["glow_strength", "disc_strength", "disc_size", "clouds", "stars"]:
		sky_mat.set_shader_parameter(key, float(l[key]))
	for m in water_mats:
		m.set_shader_parameter("lift", float(l.get("water_lift", 0.0)))
	for c in lights_root.get_children():
		c.free()
	var lamp := float(l.get("lamps", 0.0))
	if lamp > 0.0:
		for g in glow_spots:
			var name: String = g[0]
			var o := OmniLight3D.new()
			var lantern := name == "lantern"
			o.position = g[1] + (Vector3.ZERO if lantern else Vector3(0, 2.5, 0))
			o.omni_range = 26.0 if name.contains("lava") else (10.0 if lantern else 14.0)
			o.light_energy = minf(lamp, 2.0) * (5.0 if name.contains("lava") else (0.9 if lantern else 1.2))
			o.light_color = Color(0.45, 0.85, 1.0) if name.contains("warp") or name.contains("portal") else Color(1.0, 0.5, 0.18)
			lights_root.add_child(o)
	if s.get("ortho", false):
		cam.projection = Camera3D.PROJECTION_ORTHOGONAL
		var ext := float(s["extent"])
		cam.size = ext
		cam.transform = Transform3D(Basis(Vector3(-1, 0, 0), Vector3(0, 0, 1), Vector3(0, 1, 0)),
			Vector3(-ext * 0.5, 2000.0, ext * 0.5))
		cam.far = 4000.0
		env.fog_enabled = false
	else:
		cam.projection = Camera3D.PROJECTION_PERSPECTIVE
		cam.fov = float(s.get("fov", 55.0))
		cam.far = 6000.0
		cam.look_at_from_position(ko(s["eye"]), ko(s["target"]), Vector3.UP)
		env.fog_enabled = true


func _process(_delta: float) -> bool:
	if job.get("t3d") != null and terrain3d == null:
		build_terrain3d(job["t3d"])
		terrain3d.call("set_camera", cam)
		return false
	var shots: Array = job["shots"]
	if shot_index >= 0:
		wait -= 1
		if wait > 0:
			return false
		var img := vp.get_texture().get_image()
		img.save_png(str(shots[shot_index]["out"]))
		print("rendered ", shots[shot_index]["out"])
	shot_index += 1
	if shot_index >= shots.size():
		return true
	apply_shot(shots[shot_index])
	wait = SETTLE_FRAMES
	return false
