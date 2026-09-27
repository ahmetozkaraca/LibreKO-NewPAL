"""Camera placements. target is a zone point (x, z); the eye sits dist metres away at compass yaw
(0 = north of the target, 90 = east) and height metres above the ground there."""

BACKGROUNDS = [
    {"file": "login/01.jpg", "stem": "zone_021", "target": (512, 512), "dist": 250, "height": 60, "yaw": 125,
     "light": "golden"},
    {"file": "login/02.jpg", "stem": "zone_002", "target": (850, 1136), "dist": 150, "height": 9, "yaw": 0,
     "light": "morning", "up": 9.0, "fov": 32.0},
    {"file": "login/03.jpg", "stem": "zone_011", "target": (190, 512), "dist": 230, "height": 45, "yaw": 115,
     "light": "snow_dusk"},
    {"file": "login/04.jpg", "stem": "zone_001", "target": (560, 600), "dist": 420, "height": 70, "yaw": 215,
     "light": "dusk", "up": 30.0},
    {"file": "login/05.jpg", "stem": "zone_030", "target": (512, 600), "dist": 300, "height": 45, "yaw": 160,
     "light": "golden"},
    {"file": "login/06.jpg", "stem": "zone_032", "target": (256, 300), "dist": 150, "height": 22, "yaw": 180,
     "light": "abyss"},
    {"file": "login/07.jpg", "stem": "zone_071", "target": (1024, 1024), "dist": 420, "height": 70, "yaw": 225,
     "light": "storm"},
    {"file": "login/08.jpg", "stem": "zone_021", "target": (512, 512), "dist": 200, "height": 55, "yaw": 300,
     "light": "night"},
    {"file": "loading/01.jpg", "stem": "zone_002", "target": (1628, 1628), "dist": 300, "height": 70, "yaw": 215,
     "light": "morning"},
    {"file": "loading/02.jpg", "stem": "zone_072", "target": (512, 512), "dist": 160, "height": 30, "yaw": 250,
     "light": "golden"},
    {"file": "loading/03.jpg", "stem": "zone_073", "target": (512, 512), "dist": 95, "height": 10, "yaw": 125,
     "light": "dusk", "fov": 50.0},
    {"file": "loading/04.jpg", "stem": "zone_082", "target": (128, 160), "dist": 120, "height": 18, "yaw": 180,
     "light": "golden", "fov": 60.0},
    {"file": "nation_select.jpg", "stem": "zone_061", "target": (512, 512), "dist": 200, "height": 35, "yaw": 225,
     "light": "golden", "up": 8.0},
    {"file": "closing.jpg", "stem": "zone_011", "target": (140, 512), "dist": 120, "height": 30, "yaw": 60,
     "light": "night"},
    {"file": "launcher.png", "stem": "zone_030", "target": (512, 610), "dist": 250, "height": 40, "yaw": 215,
     "light": "golden", "up": 10.0},
    {"file": "splash.png", "stem": "zone_001", "target": (1100, 1100), "dist": 260, "height": 45, "yaw": 150,
     "light": "golden", "up": 15.0},
]

STAGE_EYE = (2.367, 0.757, 2.347)
STAGE_AIM = (-42.017, 1.12, -27.08)
STAGE_PULLBACK = 1.2

STAGES = [
    {"stem": "zone_001", "stand": (397.0, 397.0), "yaw": 12.2},
    {"stem": "zone_002", "stand": (1651.0, 1651.0), "yaw": 192.2},
]

GROUND_VIEWS = {
    "zone_021": [
        {"name": "aerial", "target": (590, 520), "dist": 560, "height": 330, "yaw": 205, "up": 0.0, "shadow": 900.0},
        {"name": "city", "target": (512, 512), "dist": 190, "height": 75, "yaw": 150, "light": "golden"},
        {"name": "bridge_north", "target": (712, 700), "dist": 75, "height": 20, "yaw": 215},
        {"name": "bridge_south", "target": (718, 330), "dist": 60, "height": 12, "yaw": 320, "light": "golden"},
        {"name": "road", "target": (340, 512), "dist": 22, "height": 3.0, "yaw": 95},
        {"name": "field", "target": (400, 640), "dist": 45, "height": 9, "yaw": 200},
        {"name": "wood_edge", "target": (330, 610), "dist": 40, "height": 7, "yaw": 20},
        {"name": "mmo_spawn", "target": (512, 690), "dist": 14, "height": 9, "yaw": 180},
        {"name": "riverbank", "target": (705, 560), "dist": 18, "height": 4, "yaw": 260},
    ],
}
