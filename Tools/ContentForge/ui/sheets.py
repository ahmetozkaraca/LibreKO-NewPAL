"""Icon finishing and contact sheets for visual review."""
from PIL import Image, ImageDraw

from paint import downsample, frame, sharpen

ICON_PX = 64


def finish(cv, size=ICON_PX):
    img = cv.image()
    img = sharpen(downsample(img, size), 0.35)
    return frame(img)


def contact(rows, path, zoom=2, label_w=0, bg=(28, 26, 24, 255)):
    """rows: list of lists of PIL images. Each image shown at 1x and `zoom`x next to a 32 px copy."""
    cell = max(im.size[0] for r in rows for im in r)
    pad = 6
    col_w = cell * zoom + 32 + cell + pad * 3
    ncols = max(len(r) for r in rows)
    w = label_w + ncols * col_w + pad
    h = len(rows) * (cell * zoom + pad) + pad
    sheet = Image.new("RGBA", (w, h), bg)
    for ri, r in enumerate(rows):
        y = pad + ri * (cell * zoom + pad)
        for ci, im in enumerate(r):
            x = label_w + pad + ci * col_w
            sheet.alpha_composite(im.resize((cell * zoom, cell * zoom), Image.NEAREST), (x, y))
            sheet.alpha_composite(im, (x + cell * zoom + pad, y))
            sheet.alpha_composite(im.resize((32, 32), Image.LANCZOS), (x + cell * zoom + cell + pad * 2, y))
    sheet.save(path)
    return sheet


def grid_sheet(images, path, cols=16, scale=1, bg=(28, 26, 24, 255), captions=None):
    cell = images[0].size[0] * scale
    rows = (len(images) + cols - 1) // cols
    cap_h = 12 if captions else 0
    sheet = Image.new("RGBA", (cols * (cell + 4) + 4, rows * (cell + 4 + cap_h) + 4), bg)
    d = ImageDraw.Draw(sheet)
    for i, im in enumerate(images):
        x = 4 + (i % cols) * (cell + 4)
        y = 4 + (i // cols) * (cell + 4 + cap_h)
        sheet.alpha_composite(im.resize((cell, cell), Image.NEAREST) if scale != 1 else im, (x, y))
        if captions:
            d.text((x, y + cell), captions[i][:12], fill=(200, 190, 170, 255))
    sheet.save(path)
    return sheet
