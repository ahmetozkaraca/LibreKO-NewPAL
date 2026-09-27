"""Camera spots for the city previews (zone metres). Street views stand at eye height."""

VIEWS = {
    "aerial": {"kind": "aerial", "centre": (512, 505), "dist": 230, "height": 150, "yaw": 200},
    "aerial_ne": {"kind": "aerial", "centre": (520, 515), "dist": 190, "height": 95, "yaw": 40},
    "square": {"kind": "street", "at": (500, 497), "toward": (536, 540)},
    "square_hall": {"kind": "street", "at": (520, 500), "toward": (538, 545), "look_up": 5.0},
    "shop_street": {"kind": "street", "at": (512, 418), "toward": (512, 470)},
    "shop_street_n": {"kind": "street", "at": (512, 482), "toward": (509, 430)},
    "south_gate": {"kind": "street", "at": (506, 372), "toward": (512, 420), "look_up": 6.0},
    "east_gate": {"kind": "street", "at": (672, 520), "toward": (632, 512), "look_up": 6.0},
    "lane": {"kind": "street", "at": (452, 470), "toward": (452, 540)},
}
