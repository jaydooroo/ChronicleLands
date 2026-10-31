"""
Packs the hand-drawn Redraw V2 art (gpt-version/redraw-v2/sprites) into the game's HD sheets in godot/art.

Each sprite is matched to the generated sprite it replaces: scaled so it covers about the same area, and placed so
its foot (the bottom of its content) sits where the old one's did. Cells are DENSITY times the old cells, grown
where the art needs room, so the game draws an HD sheet with px / DENSITY and everything stays in place.

The art has the nation colour painted in. The flag, banner and sail colour of each race is cut out into the
greyscale cloth sheet, so the game can tint it like the generated art.

    python -I src/Chronicle.ArtGen/import_redraw.py [--preview out.png]
"""
import colorsys
import json
import re
import math
import os
import sys

from PIL import Image

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
SRC = os.path.join(ROOT, 'gpt-version', 'redraw-v2', 'sprites')
ART = os.path.join(ROOT, 'godot', 'art')
RACES = ['human', 'sylvan', 'stonekin', 'tusk']
DENSITY = 3      # HD pixels per old sprite pixel
GROW = 1.15      # the new art reads best a little larger than the old

# Each race's nation colour as painted in the art: hue range in degrees, least saturation, least brightness.
CLOTH_HUES = {
    'human': [(95, 165, 0.45, 0.25), (205, 235, 0.45, 0.25)],   # green flags, blue banners
    'sylvan': [(290, 345, 0.45, 0.25)],                         # pink-magenta banners
    'stonekin': [(205, 235, 0.45, 0.25)],                       # blue banners
    'tusk': [(350, 360, 0.5, 0.3), (0, 12, 0.5, 0.3),           # red banners
             (12, 32, 0.9, 0.55)],                              # pure orange flags, not the duller tents and wood
}
# People wear more of it: the sylvans' green hoods and tunics too, which on buildings would catch the leaves.
PEOPLE_HUES = {**CLOTH_HUES, 'sylvan': CLOTH_HUES['sylvan'] + [(62, 110, 0.3, 0.25)]}


def is_cloth(ranges, r, g, b):
    h, s, v = colorsys.rgb_to_hsv(r / 255, g / 255, b / 255)
    deg = h * 360
    return any(lo <= deg <= hi and s >= ms and v >= mv for lo, hi, ms, mv in ranges)


def split(race, im, hues):
    """The body without the nation colour, and the cloth as grey (its brightness)."""
    body = im.copy()
    grey = Image.new('RGBA', im.size, (0, 0, 0, 0))
    if not hues:
        return body, grey
    bp, gp = body.load(), grey.load()
    for y in range(im.height):
        for x in range(im.width):
            r, g, b, a = bp[x, y]
            if a and is_cloth(hues[race], r, g, b):
                v = min(255, int(max(r, g, b) * 1.15))
                gp[x, y] = (v, v, v, a)
                bp[x, y] = (0, 0, 0, 0)
    return body, grey


def content_box(*ims):
    boxes = [im.getbbox() for im in ims if im.getbbox()]
    if not boxes:
        return None
    return (min(b[0] for b in boxes), min(b[1] for b in boxes), max(b[2] for b in boxes), max(b[3] for b in boxes))


def resize(im, size):
    return im.convert('RGBa').resize(size, Image.LANCZOS).convert('RGBA')


class Sheet:
    """An old sheet and the HD sheet that replaces it, cell for cell."""

    def __init__(self, name, cols, rows, cw, ch, cloth=CLOTH_HUES):
        """cloth: the nation-colour hues to cut out per race, or None for art without any."""
        self.name, self.cols, self.rows, self.cw, self.ch, self.cloth = name, cols, rows, cw, ch, cloth
        self.old = Image.open(os.path.join(ART, name + '.png')).convert('RGBA')
        self.old_cloth = Image.open(os.path.join(ART, name + '_cloth.png')).convert('RGBA')
        self.items = []

    def put(self, col, row, race, file, old_row=None):
        """Places a sprite in the HD cell (col, row), matched to the old cell (col, old_row or row)."""
        orow = row if old_row is None else old_row
        box = (col * self.cw, orow * self.ch, (col + 1) * self.cw, (orow + 1) * self.ch)
        old = content_box(self.old.crop(box), self.old_cloth.crop(box)) or (0, 0, self.cw, self.ch)
        im = Image.open(os.path.join(SRC, file)).convert('RGBA')
        im = im.crop(im.getbbox())
        body, grey = split(race, im, self.cloth)

        ow, oh = old[2] - old[0], old[3] - old[1]
        scale = math.sqrt(ow * oh / (im.width * im.height)) * DENSITY * GROW
        w, h = max(1, round(im.width * scale)), max(1, round(im.height * scale))
        # The foot: content bottom where the old content's bottom was, centred where the old content was centred.
        left = ((old[0] + old[2]) / 2 - self.cw / 2) * DENSITY - w / 2   # from the cell's centre line
        up = (self.ch - old[3]) * DENSITY                                  # from the cell's bottom
        self.items.append((col, row, resize(body, (w, h)), resize(grey, (w, h)), left, up))

    def put_row(self, row, race, files):
        """
        Places an animation row, one file (or image) per column. The frames share one scale and stay where they are
        relative to each other, matched to the old row as a whole, so a figure doesn't jitter from frame to frame.
        """
        ims = [f if isinstance(f, Image.Image) else Image.open(os.path.join(SRC, f)).convert('RGBA') for f in files]
        union = content_box(*ims)
        ims = [im.crop(union) for im in ims]
        frames = len(files)
        # The old row's content box within one cell: the union over its frames.
        ox0, oy0, ox1, oy1 = self.cw, self.ch, 0, 0
        for c in range(frames):
            b = content_box(*[im.crop((c * self.cw, row * self.ch, (c + 1) * self.cw, (row + 1) * self.ch))
                              for im in (self.old, self.old_cloth)])
            if b:
                ox0, oy0, ox1, oy1 = min(ox0, b[0]), min(oy0, b[1]), max(ox1, b[2]), max(oy1, b[3])
        if ox1 <= ox0:
            ox0, oy0, ox1, oy1 = 0, 0, self.cw, self.ch
        uw, uh = ims[0].size
        scale = math.sqrt((ox1 - ox0) * (oy1 - oy0) / (uw * uh)) * DENSITY * GROW
        w, h = max(1, round(uw * scale)), max(1, round(uh * scale))
        left = ((ox0 + ox1) / 2 - self.cw / 2) * DENSITY - w / 2
        up = (self.ch - oy1) * DENSITY
        for c, im in enumerate(ims):
            body, grey = split(race, im, self.cloth)
            self.items.append((c, row, resize(body, (w, h)), resize(grey, (w, h)), left, up))

    def pack(self):
        """Cells as small as the old ones scaled up, grown where the new art needs more room."""
        self.hw = max([self.cw * DENSITY] + [2 * math.ceil(max(-l, l + it.width)) for _, _, it, _, l, _ in self.items])
        self.hh = max([self.ch * DENSITY] + [math.ceil(u + it.height) for _, _, it, _, _, u in self.items])
        self.body = Image.new('RGBA', (self.cols * self.hw, self.rows * self.hh), (0, 0, 0, 0))
        self.grey = Image.new('RGBA', self.body.size, (0, 0, 0, 0))
        for col, row, body, grey, left, up in self.items:
            x = int(round(col * self.hw + self.hw / 2 + left))
            y = int(round((row + 1) * self.hh - up - body.height))
            self.body.alpha_composite(body, (x, y))
            self.grey.alpha_composite(grey, (x, y))

    def save(self):
        self.pack()
        self.body.save(os.path.join(ART, self.name + '_hd.png'))
        self.grey.save(os.path.join(ART, self.name + '_hd_cloth.png'))
        return {'file': self.name + '_hd.png', 'cloth': self.name + '_hd_cloth.png',
                'cell': [self.hw, self.hh], 'density': DENSITY}


def animate(pose):
    """
    Walk, wind-up and strike frames from a single standing pose: the legs swing by shearing the lower body to and fro
    while the figure bobs; the wind-up leans back and the strike lunges forward, pivoting on the feet.
    """
    pose = pose.crop(pose.getbbox())
    pad, side = pose.height // 4, pose.height // 2  # room for the lean and the lunge
    base = Image.new('RGBA', (pose.width + 2 * side, pose.height + pad), (0, 0, 0, 0))
    base.alpha_composite(pose, (side, pad))
    w, h = base.size
    hip = pad + int(pose.height * 0.68)  # where the legs start
    step = max(1, pose.width // 14)
    bob = max(1, pose.height // 40)

    def walk(swing, lift):
        out = Image.new('RGBA', base.size, (0, 0, 0, 0))
        out.alpha_composite(base.crop((0, 0, w, hip)), (0, -lift))
        # Each leg row slides further the lower it is, so the feet swing while the hips stay put.
        for y in range(hip, h):
            dx = round(swing * (y - hip) / max(1, h - 1 - hip))
            out.alpha_composite(base.crop((0, y, w, y + 1)), (dx, y - lift))
        return out

    def lean(degrees, forward):
        foot = (w / 2, h - 1)
        out = base.rotate(degrees, resample=Image.BICUBIC, center=foot)
        moved = Image.new('RGBA', base.size, (0, 0, 0, 0))
        moved.alpha_composite(out, (forward, 0))
        return moved

    return [walk(step, 0), walk(0, bob), walk(-step, 0), walk(0, bob), lean(9, -step), lean(-13, 2 * step)]


def main():
    sheets = {}

    b = Sheet('buildings', 8, 4, 40, 36)
    for r, race in enumerate(RACES):
        for t, size in enumerate(['hamlet', 'town', 'city', 'capital']):
            b.put(t, r, race, f'buildings/{race}-{size}.png')
            b.put(t + 4, r, race, f'buildings/{race}-{size}-late.png')
    sheets['buildings'] = b

    s = Sheet('structures', 7, 4, 24, 24)
    for r, race in enumerate(RACES):
        for c, kind in enumerate(['tower', 'barracks', 'forge', 'library', 'market', 'mine', 'port']):
            s.put(c, r, race, f'structures/{race}-{kind}.png')
    sheets['structures'] = s

    h = Sheet('houses', 3, 4, 14, 14)
    for r, race in enumerate(RACES):
        for v, name in enumerate('abc'):
            h.put(v, r, race, f'settlement-props/{race}-house-{name}.png')
    sheets['houses'] = h

    ru = Sheet('ruins', 1, 4, 32, 20, cloth=None)
    for r, race in enumerate(RACES):
        ru.put(0, r, race, f'settlement-props/{race}-ruin.png')
    sheets['ruins'] = ru

    sh = Sheet('ships', 4, 4, 24, 16)
    for r, race in enumerate(RACES):
        for c, role in enumerate(['fishing', 'trade', 'war', 'late-war']):
            sh.put(c, r, race, f'ships/{race}-{role}.png')
    sheets['ships'] = sh

    # One cart per race, each matched to the single generated cart.
    ca = Sheet('cart', 1, 4, *Image.open(os.path.join(ART, 'cart.png')).size)
    for r, race in enumerate(RACES):
        ca.put(0, r, race, f'settlement-props/{race}-cart.png', old_row=0)
    sheets['cart'] = ca

    # People: rows are race × gear tier × role, columns walk0–3, wind-up, strike. The animated soldiers and generals
    # wear about the second tier's kit, so they serve the first two tiers. The later tiers' kit was drawn as single
    # standing poses, which animate() brings to life. Villagers look the same in every era.
    frames = ['walk0', 'walk1', 'walk2', 'walk3', 'windup', 'strike']
    pe = Sheet('people', 6, 48, 14, 15, cloth=PEOPLE_HUES)
    for r, race in enumerate(RACES):
        for tier in range(4):
            for k, role in enumerate(['villager', 'soldier', 'general']):
                if role != 'villager' and tier > 1:
                    pose = Image.open(os.path.join(SRC, f'gear/{race}-tier{tier}-{role}.png')).convert('RGBA')
                    pe.put_row((r * 4 + tier) * 3 + k, race, animate(pose))
                else:
                    pe.put_row((r * 4 + tier) * 3 + k, race, [f'{race}/{race}-{role}-{f}.png' for f in frames])
    sheets['people'] = pe

    atlas_path = os.path.join(ART, 'atlas.json')
    atlas = json.load(open(atlas_path, encoding='utf-8'))

    # Tool icons: one strip in the toolbar's order, each kept at its drawn 48 px; the game scales them to button size.
    tools = atlas['icons']['columns']
    icon = 48
    strip = Image.new('RGBA', (icon * len(tools), icon), (0, 0, 0, 0))
    for i, tool in enumerate(tools):
        kebab = re.sub(r'(?<!^)(?=[A-Z])', '-', tool).lower()
        im = Image.open(os.path.join(SRC, f'icons/{kebab}.png')).convert('RGBA')
        strip.alpha_composite(resize(im, (icon, icon)) if im.size != (icon, icon) else im, (i * icon, 0))
    strip.save(os.path.join(ART, 'icons_hd.png'))
    atlas['hd'] = {
        'note': 'Hand-drawn Redraw V2 art packed by src/Chronicle.ArtGen/import_redraw.py. Same rows and columns as the '
                'generated sheets (the cart has one row per race); the game draws them at 1/density of a pixel.',
        **{k: v.save() for k, v in sheets.items()},
        'icons': {'file': 'icons_hd.png', 'cell': [icon, icon], 'columns': tools},
    }
    with open(atlas_path, 'w', encoding='utf-8') as f:
        json.dump(atlas, f, indent=2, ensure_ascii=False)
        f.write('\n')

    if '--preview' in sys.argv:
        out = sys.argv[sys.argv.index('--preview') + 1]
        parts = []
        for k, sh_ in sheets.items():
            img = Image.new('RGBA', sh_.body.size, (60, 78, 56, 255))
            tint = Image.new('RGBA', sh_.body.size, (200, 60, 60, 255))
            tint.putalpha(sh_.grey.getchannel('A'))
            cloth = Image.composite(Image.blend(sh_.grey, tint, 0.6), Image.new('RGBA', sh_.body.size), sh_.grey.getchannel('A'))
            img.alpha_composite(cloth)
            img.alpha_composite(sh_.body)
            parts.append(img)
        W = max(p.width for p in parts)
        prev = Image.new('RGBA', (W, sum(p.height for p in parts)), (30, 30, 30, 255))
        y = 0
        for p in parts:
            prev.alpha_composite(p, (0, y))
            y += p.height
        prev.save(out)
    print('ok')


if __name__ == '__main__':
    main()
