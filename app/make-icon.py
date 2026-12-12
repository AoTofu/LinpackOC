# Draws Assets/app.png and Assets/app.ico (needs Pillow):  python make-icon.py Assets
import sys, math
from PIL import Image, ImageDraw

out, S = sys.argv[1], 1024
a, b = (58, 150, 245), (0, 72, 160)
fill = Image.new('RGBA', (S, S))
px = fill.load()
for y in range(S):
    for x in range(S):
        t = (x + y) / (2 * S)
        px[x, y] = tuple(int(a[i] * (1 - t) + b[i] * t) for i in range(3)) + (255,)
mask = Image.new('L', (S, S), 0)
ImageDraw.Draw(mask).rounded_rectangle((32, 32, S - 32, S - 32), 220, fill=255)
im = Image.new('RGBA', (S, S), (0, 0, 0, 0))
im.paste(fill, (0, 0), mask)

over = Image.new('RGBA', (S, S), (0, 0, 0, 0))
d = ImageDraw.Draw(over)
c, r, w, cy = S / 2, 300, 84, S / 2 + 50

def arc(f0, f1, col):
    for k in range(700):
        th = math.radians(140 + 260 * (f0 + (f1 - f0) * k / 699))
        x, y = c + r * math.cos(th), cy + r * math.sin(th)
        d.ellipse((x - w / 2, y - w / 2, x + w / 2, y + w / 2), fill=col)

arc(0, 1, (255, 255, 255, 80))
arc(0, .72, (255, 255, 255, 255))
d.line([(c - 112, cy + 6), (c - 28, cy + 88), (c + 128, cy - 84)], fill=(255, 255, 255, 255), width=72, joint='curve')
for x, y in [(c - 112, cy + 6), (c + 128, cy - 84)]:
    d.ellipse((x - 36, y - 36, x + 36, y + 36), fill=(255, 255, 255, 255))
im = Image.alpha_composite(im, over).resize((256, 256), Image.LANCZOS)
im.save(out + '/app.png')
im.save(out + '/app.ico', sizes=[(s, s) for s in (16, 20, 24, 32, 40, 48, 64, 128, 256)])
