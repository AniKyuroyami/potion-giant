"""Draws the 512x512 icons of the passes and coin packs (Roblox crops them to a circle). Run: python Roblox/store/make_icons.py"""
import math, os
from PIL import Image, ImageDraw, ImageFilter, ImageFont
HERE = os.path.dirname(os.path.abspath(__file__))
K = 2
N = 512 * K
def font(size):
    for f in ('arialbd.ttf', 'segoeuib.ttf'):
        try: return ImageFont.truetype(f, size * K)
        except OSError: pass
    return ImageFont.load_default()
def base(inner, outer):
    im = Image.new('RGB', (N, N))
    px = Image.new('L', (N, N))
    d = ImageDraw.Draw(px)
    for r in range(N, 0, -6):
        d.ellipse([N/2-r*.75, N/2-r*.75, N/2+r*.75, N/2+r*.75], fill=int(255*(1-r/N)))
    im = Image.composite(Image.new('RGB', (N, N), inner), Image.new('RGB', (N, N), outer), px)
    d = ImageDraw.Draw(im, 'RGBA')
    for i in range(12):
        a = i*math.pi/6
        d.polygon([(N/2, N/2), (N/2+N*math.cos(a), N/2+N*math.sin(a)), (N/2+N*math.cos(a+.24), N/2+N*math.sin(a+.24))], fill=(255, 255, 255, 16))
    d.ellipse([10*K, 10*K, N-10*K, N-10*K], outline=(255, 214, 90, 255), width=12*K)
    return im, d
def P(*v): return [x*K for x in v]
def text(d, xy, s, size, fill=(255, 255, 255)):
    d.text((xy[0]*K, xy[1]*K), s, font=font(size), fill=fill, anchor='mm', stroke_width=7*K, stroke_fill=(32, 16, 48))
def bottle(d, cx, cy, s, col):
    o = (32, 16, 48)
    def E(x0, y0, x1, y1, **k): d.ellipse([(cx+x0*s)*K, (cy+y0*s)*K, (cx+x1*s)*K, (cy+y1*s)*K], **k)
    def R(x0, y0, x1, y1, r, **k): d.rounded_rectangle([(cx+x0*s)*K, (cy+y0*s)*K, (cx+x1*s)*K, (cy+y1*s)*K], r*s*K, **k)
    w = int(9*s*K)
    R(-24, -112, 24, -20, 6, fill=(214, 234, 246), outline=o, width=w)
    E(-80, -60, 80, 100, fill=col, outline=o, width=w)
    R(-32, -128, 32, -106, 8, fill=(255, 214, 90), outline=o, width=w)
    R(-19, -160, 19, -124, 8, fill=(146, 92, 52), outline=o, width=w)
    E(-52, -34, -14, 12, fill=tuple(min(255, c+95) for c in col))
def coin(d, cx, cy, r):
    o = (110, 60, 10)
    d.ellipse(P(cx-r, cy-r, cx+r, cy+r), fill=(255, 196, 40), outline=o, width=int(6*K))
    d.ellipse(P(cx-r*.72, cy-r*.72, cx+r*.72, cy+r*.72), outline=(224, 144, 16), width=int(5*K))
    star = []
    for i in range(10):
        q = r*(.5 if i % 2 == 0 else .22); a = -math.pi/2+i*math.pi/5
        star += [(cx+q*math.cos(a))*K, (cy+q*math.sin(a))*K]
    d.polygon(star, fill=(255, 236, 150))
def save(im, name): im.resize((512, 512), Image.LANCZOS).save(os.path.join(HERE, name+'.png'))
# VIP: a crown
im, d = base((150, 80, 220), (58, 22, 104))
d.polygon(P(116, 290, 96, 140, 186, 214, 256, 100, 326, 214, 416, 140, 396, 290), fill=(255, 206, 60), outline=(32, 16, 48), width=9*K)
d.rounded_rectangle(P(112, 284, 400, 326), 10*K, fill=(240, 170, 30), outline=(32, 16, 48), width=9*K)
for x, y, c in ((96, 140, (80, 170, 255)), (256, 100, (255, 80, 100)), (416, 140, (90, 220, 120))): d.ellipse(P(x-20, y-20, x+20, y+20), fill=c, outline=(32, 16, 48), width=7*K)
text(d, (256, 388), 'VIP', 100, (255, 226, 110)); save(im, 'pass_vip')
# 2x coins
im, d = base((70, 170, 110), (14, 70, 58))
coin(d, 190, 200, 96); coin(d, 316, 220, 96); text(d, (256, 376), '2x', 132, (255, 226, 110)); save(im, 'pass_2x_coins')
# third perk: three bottles
im, d = base((90, 120, 230), (26, 34, 104))
bottle(d, 136, 262, .95, (60, 190, 90)); bottle(d, 376, 262, .95, (60, 130, 245)); bottle(d, 256, 238, 1.2, (225, 55, 60))
text(d, (256, 420), '+1 PERK', 66); save(im, 'pass_third_perk')
# admin: the giant's hat
im, d = base((214, 70, 96), (90, 14, 40))
d.polygon(P(150, 280, 232, 96, 330, 74, 300, 130, 362, 280), fill=(44, 62, 150), outline=(32, 16, 48), width=9*K)
d.ellipse(P(312, 56, 350, 94), fill=(255, 206, 60), outline=(32, 16, 48), width=7*K)
d.polygon(P(150, 280, 168, 238, 344, 238, 362, 280), fill=(255, 206, 60), outline=(32, 16, 48), width=7*K)
d.ellipse(P(82, 256, 430, 330), fill=(36, 50, 128), outline=(32, 16, 48), width=9*K)
text(d, (256, 392), 'ADMIN', 84, (255, 226, 110)); save(im, 'pass_admin')
# coin packs
for name, n, spots, big in (('coins_1000', '1,000', ((206, 236), (306, 236), (256, 170)), 62), ('coins_3000', '3,000', ((150, 256), (256, 256), (362, 256), (204, 190), (308, 190), (256, 124)), 58),
                       ('coins_8000', '8,000', ((110, 270), (208, 270), (306, 270), (404, 270), (158, 212), (256, 212), (354, 212), (208, 154), (306, 154), (256, 98)), 54)):
    im, d = base((250, 170, 70), (140, 60, 16))
    for x, y in spots: coin(d, x, y, big)
    text(d, (256, 388), n, 92); save(im, name)
names = ['pass_vip', 'pass_2x_coins', 'pass_third_perk', 'pass_admin', 'coins_1000', 'coins_3000', 'coins_8000']
sheet = Image.new('RGB', (4*260, 2*260), (30, 30, 36))
for i, n in enumerate(names): sheet.paste(Image.open(os.path.join(HERE, n+'.png')).resize((250, 250)), (5+i%4*260, 5+i//4*260))
import sys
if len(sys.argv) > 1: sheet.save(sys.argv[1])
