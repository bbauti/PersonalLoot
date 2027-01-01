"""Draws the magnet of the game (assets/magnet.png). assets/icon.png comes from screenshots. Usage: uvx --with pillow python tools/make_icon.py"""
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter

SCALE = 4
SIZE = 256
OUTLINE = (255, 128, 0, 255)
RED = (214, 48, 49, 255)
DARK_RED = (150, 28, 36, 255)
STEEL = (223, 230, 233, 255)
DARK_STEEL = (150, 160, 168, 255)


def horseshoe(draw, box, width, colour):
    left, top, right, bottom = box
    radius = (right - left) / 2
    draw.arc((left, top, right, top + 2 * radius), 180, 360, fill=colour, width=width)
    draw.rectangle((left, top + radius - 1, left + width, bottom), fill=colour)
    draw.rectangle((right - width, top + radius - 1, right, bottom), fill=colour)


def draw_magnet():
    s = SCALE
    image = Image.new('RGBA', (SIZE * s, SIZE * s))
    draw = ImageDraw.Draw(image)
    box = (52 * s, 40 * s, 204 * s, 212 * s)
    width = 50 * s
    horseshoe(draw, box, width, RED)
    left, top, right, bottom = box
    shade = 14 * s
    inner = width - shade
    horseshoe(draw, (left + inner, top + inner, right - inner, bottom), shade, DARK_RED)
    tip = bottom - 44 * s
    for x, shaded in ((left, left + inner), (right - width, right - width)):
        draw.rectangle((x, tip, x + width, bottom), fill=STEEL)
        draw.rectangle((shaded, tip, shaded + shade, bottom), fill=DARK_STEEL)
    image = image.rotate(35, resample=Image.BICUBIC, expand=True)
    image = image.crop(image.getbbox())
    image.thumbnail((206 * s, 206 * s), Image.LANCZOS)
    centred = Image.new('RGBA', (SIZE * s, SIZE * s))
    centred.paste(image, ((SIZE * s - image.width) // 2, (SIZE * s - image.height) // 2))
    image = centred

    alpha = image.getchannel('A').resize((SIZE, SIZE), Image.LANCZOS)
    small = image.resize((SIZE, SIZE), Image.LANCZOS)
    border = Image.new('RGBA', (SIZE, SIZE), OUTLINE)
    border.putalpha(alpha.filter(ImageFilter.MaxFilter(11)))
    return Image.alpha_composite(border, small)


if __name__ == '__main__':
    root = Path(__file__).resolve().parent.parent / 'assets'
    root.mkdir(exist_ok=True)
    icon = draw_magnet()
    icon.resize((128, 128), Image.LANCZOS).save(root / 'magnet.png')
