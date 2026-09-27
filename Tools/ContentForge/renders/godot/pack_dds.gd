extends SceneTree
# Packs ground material PNGs into BC7 DDS files with mipmaps. Run through Tools/ContentForge/terrain3d/materials.py:
#   godot --headless --path Tools/ContentForge/renders/godot --script pack_dds.gd -- <job.json>
# Job: [{"src": <png>, "out": <dds>, "normal": bool}]


func _init() -> void:
	var jobs = JSON.parse_string(FileAccess.get_file_as_string(OS.get_cmdline_user_args()[0]))
	for j in jobs:
		var img := Image.load_from_file(str(j["src"]))
		img.convert(Image.FORMAT_RGBA8)
		img.generate_mipmaps(bool(j["normal"]))
		var source := Image.COMPRESS_SOURCE_GENERIC if bool(j["normal"]) else Image.COMPRESS_SOURCE_SRGB
		if img.compress(Image.COMPRESS_BPTC, source) != OK:
			push_error("compress failed " + str(j["src"]))
			continue
		img.save_dds(str(j["out"]))
		print("packed ", j["out"])
	quit()
