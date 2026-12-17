"""Icon (512 x 512) and thumbnails (1920 x 1080) of the game's Roblox page, from in-game shots in store/shots.
Run: python Roblox/store/make_page_art.py"""
import os
from PIL import Image, ImageChops, ImageDraw, ImageEnhance, ImageFilter, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
FONT = None
for root, _, files in os.walk(os.path.expandvars(r'%LOCALAPPDATA%\Roblox\Versions')):
    if 'FredokaOne-Regular.ttf' in files:
        FONT = os.path.join(root, 'FredokaOne-Regular.ttf')
INK, GOLD, VIOLET = (34, 14, 58), (255, 206, 64), (206, 138, 255)


def shot(name, box, size):
    return Image.open(os.path.join(HERE, 'shots', name + '.jpg')).convert('RGB').crop(box).resize(size, Image.LANCZOS)


def grade(im, colour=1.28, contrast=1.10, light=1.03):
    im = ImageEnhance.Color(im).enhance(colour)
    im = ImageEnhance.Contrast(im).enhance(contrast)
    im = ImageEnhance.Brightness(im).enhance(light)
    return im.filter(ImageFilter.UnsharpMask(2, 70, 2))


def glow(im, centre, radius, colour, power):
    """Adds light around a point."""
    m = Image.new('L', im.size, 0)
    x, y = centre
    ImageDraw.Draw(m).ellipse([x - radius, y - radius, x + radius, y + radius], fill=int(255 * power))
    m = m.filter(ImageFilter.GaussianBlur(radius * .55))
    return ImageChops.screen(im, Image.composite(Image.new('RGB', im.size, colour), Image.new('RGB', im.size), m))


def vignette(im, power):
    w, h = im.size
    m = Image.new('L', (w // 4, h // 4), 0)
    ImageDraw.Draw(m).ellipse([-w // 22, -h // 22, w // 4 + w // 22, h // 4 + h // 22], fill=255)
    m = m.filter(ImageFilter.GaussianBlur(w // 34)).resize((w, h))
    return Image.composite(im, ImageEnhance.Brightness(ImageEnhance.Color(im).enhance(1.2)).enhance(1 - power), m)


def text(im, at, words, size, fill, edge, anchor='lm'):
    f = ImageFont.truetype(FONT, size)
    d = ImageDraw.Draw(im)
    x, y = at
    d.text((x, y + edge * .8), words, font=f, fill=INK, anchor=anchor, stroke_width=edge, stroke_fill=INK)
    d.text((x, y), words, font=f, fill=fill, anchor=anchor, stroke_width=edge, stroke_fill=INK)
    # a lighter top half, like the title in the game
    top = Image.new('L', im.size, 0)
    ImageDraw.Draw(top).text((x, y), words, font=f, fill=255, anchor=anchor)
    cut = Image.new('L', im.size, 0)
    ImageDraw.Draw(cut).rectangle([0, 0, im.size[0], y], fill=110)
    im.paste(Image.new('RGB', im.size, (255, 255, 255)), (0, 0), ImageChops.multiply(top, cut))


def icon():
    im = grade(shot('face', (352, 62, 1262, 972), (1024, 1024)), 1.34, 1.12)
    im = glow(im, (168, 240), 210, (255, 70, 90), .55)
    im = glow(im, (700, 650), 120, (255, 240, 90), .25)
    im = vignette(im, .34)
    im.resize((512, 512), Image.LANCZOS).save(os.path.join(HERE, 'page_icon.png'))


def thumb(name, source, box, lights, title=None, line=None, tone=(1.26, 1.10, 1.03)):
    im = grade(shot(source, box, (1920, 1080)), *tone)
    for centre, radius, colour, power in lights:
        im = glow(im, centre, radius, colour, power)
    im = vignette(im, .30)
    if title:
        text(im, (70, 850), title[0], 190, VIOLET, 16)
        w = ImageFont.truetype(FONT, 190).getlength(title[0] + ' ')
        text(im, (70 + w, 850), title[1], 190, GOLD, 16)
    if line:
        text(im, (78, 1000) if title else (960, 985), line, 76 if title else 92, (255, 255, 255), 11, 'lm' if title else 'mm')
    im.save(os.path.join(HERE, name + '.png'))


icon()
thumb('page_thumb_1', 'storm', (0, 60, 1595, 957), [((735, 355), 190, (255, 70, 90), .5)], ('POTION', 'GIANT'), 'He throws potions. You run.')
thumb('page_thumb_2', 'tornado', (0, 60, 1595, 957), [((938, 330), 150, (60, 240, 255), .4)], None, 'OUTRUN THE TORNADO')
thumb('page_thumb_3', 'flood', (206, 150, 1595, 931), [((642, 190), 160, (70, 150, 255), .4)], None, 'CLIMB BEFORE THE FLOOD!')
print('font', FONT)
for f in ('page_icon', 'page_thumb_1', 'page_thumb_2', 'page_thumb_3'):
    p = os.path.join(HERE, f + '.png')
    print(f, Image.open(p).size, '%.1f MB' % (os.path.getsize(p) / 1e6))
