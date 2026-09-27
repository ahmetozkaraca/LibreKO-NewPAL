"""Camera spots for the city previews (zone metres). Street views stand at eye height."""

VIEWS = {
    "aerial": {"kind": "aerial", "centre": (512, 505), "dist": 230, "height": 150, "yaw": 200},
    "aerial_ne": {"kind": "aerial", "centre": (520, 515), "dist": 190, "height": 95, "yaw": 40},
    "roofs": {"kind": "aerial", "centre": (560, 470), "dist": 45, "height": 30, "yaw": 150, "fov": 55},
    "dusk_square": {"kind": "street", "at": (512, 494), "toward": (520, 540), "look_up": 4.0, "light": "dusk"},
    "night_street": {"kind": "street", "at": (512, 480), "toward": (511, 430), "light": "night"},
    "square": {"kind": "street", "at": (512, 492), "toward": (514, 540), "look_up": 4.0},
    "square_hall": {"kind": "street", "at": (516, 508), "toward": (540, 545), "look_up": 5.0},
    "market": {"kind": "street", "at": (492.5, 505), "toward": (492.5, 488), "look_up": 1.5},
    "farm": {"kind": "street", "at": (596, 636), "toward": (640, 655), "look_up": 1.5},
    "old_watch": {"kind": "street", "at": (150, 820), "toward": (190, 858), "look_up": 3.0},
    "west_gate": {"kind": "street", "at": (352, 505), "toward": (392, 512), "look_up": 6.0},
    "shop_street": {"kind": "street", "at": (512, 418), "toward": (512, 470)},
    "shop_street_n": {"kind": "street", "at": (512, 482), "toward": (509, 430)},
    "south_gate": {"kind": "street", "at": (506, 372), "toward": (512, 420), "look_up": 6.0},
    "east_gate": {"kind": "street", "at": (672, 520), "toward": (632, 512), "look_up": 6.0},
    "lane": {"kind": "street", "at": (452, 470), "toward": (452, 540)},
    "courtyard": {"kind": "street", "at": (430, 485), "toward": (470, 490), "look_up": 3.0},
    "bridge": {"kind": "street", "at": (690, 690), "toward": (730, 705), "look_up": 1.0},
    "walls_outside": {"kind": "street", "at": (360, 440), "toward": (400, 470), "look_up": 5.0},
}
