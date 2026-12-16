"""Generates Assets/Game/Textures/Surface. Nothing is downloaded, everything is painted by these scripts.

  python make_textures.py                 all textures, full quality
  python make_textures.py grass cobble    only these
  python make_textures.py --quick         simple placeholders
  python make_textures.py --preview DIR   also write lit 2 x 2 previews to DIR
  python make_textures.py --jobs 4
"""
import argparse
import importlib
import os
import sys
import time
import traceback
from concurrent.futures import ProcessPoolExecutor

import numpy as np
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from artlib import *

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
OUT = os.path.join(ROOT, 'Assets', 'Game', 'Textures', 'Surface')

# name: (tile size in metres, module with the painter)
SURFACES = {
    'grass': (4, 'ground'), 'forest_floor': (4, 'ground'), 'heath': (4, 'ground'), 'dirt': (4, 'ground'),
    'mud': (4, 'ground'), 'sand': (4, 'ground'),
    'cobble': (3, 'stone'), 'cliff_rock': (8, 'stone'), 'pit_rock': (6, 'stone'), 'boulder_rock': (4, 'stone'),
    'stone_brick': (3, 'stone'), 'ruin_stone': (4, 'stone'),
    'plaster': (4, 'build'), 'wood_planks': (2, 'build'), 'wood_beam': (2, 'build'),
    'bark_broad': (1.5, 'bark'), 'bark_pine': (1.5, 'bark'), 'bark_dead': (1.5, 'bark'),
    'roof_tiles': (2, 'build'), 'slate': (2, 'build'),
    'robe_fabric': (4, 'giant'), 'hat_felt': (4, 'giant'), 'giant_skin': (4, 'giant'), 'beard_hair': (2, 'giant'),
    'gold': (2, 'giant'), 'leather': (2, 'giant'),
}
CARDS = ['leaf_cluster', 'leaf_cluster_b', 'pine_branch', 'grass_tuft', 'flower_white', 'flower_yellow',
         'flower_violet', 'fern', 'reed']


def write_surface(name, m, tile, preview=None):
    """m: albedo (sRGB), height 0..1, smooth, metal, relief (m); optional ao, normal, ao_k"""
    h = m['height'].astype(F)
    nrm = m.get('normal')
    if nrm is None:
        nrm = normal_from(h, m['relief'], tile)
    ao = m.get('ao')
    if ao is None:
        ao = occlusion(h, m['relief'], tile, m.get('ao_k', 1.0))
    ao = clamp(.12 + .88 * ao)
    mask = np.stack([m['metal'], ao, clamp(h), m['smooth']], -1)
    p = os.path.join(OUT, name)
    save_rgb(m['albedo'], p + '_albedo.png')
    save_rgb(nrm * .5 + .5, p + '_normal.png')
    save_rgb(mask, p + '_mask.png')
    if preview:
        n = h.shape[0]
        lit = light(m['albedo'], nrm, ao, m['smooth'], m['metal'])
        im = Image.fromarray((lit * 255).astype(np.uint8)).resize((1024, 1024), Image.LANCZOS)
        two = Image.new('RGB', (2048, 1024))
        half = im.resize((512, 512), Image.LANCZOS)
        for i in range(4):
            two.paste(half, ((i % 2) * 512, (i // 2) * 512))
        two.paste(im, (1024, 0))
        two.save(os.path.join(preview, name + '_lit.png'))
        flat = Image.fromarray((np.clip(m['albedo'], 0, 1) * 255).astype(np.uint8)).resize((1024, 1024), Image.LANCZOS)
        flat.save(os.path.join(preview, name + '_flat.png'))


def run(job):
    name, quick, preview = job
    t = time.time()
    try:
        if name in SURFACES:
            tile, mod = SURFACES[name]
            if quick:
                m = importlib.import_module('quick').surface(name)
            else:
                m = getattr(importlib.import_module('mat_' + mod), name)()
            write_surface(name, m, tile, preview)
            a = to_lin(m['albedo'])
            l = (a @ np.array([.2126, .7152, .0722], F)).mean()
            info = 'lin lum %.2f  h %.2f..%.2f' % (l, m['height'].min(), m['height'].max())
        else:
            cards = importlib.import_module('cards')
            info = cards.make(name, OUT, preview, quick)
        return '%-15s %5.1fs  %s' % (name, time.time() - t, info)
    except Exception:
        return '%-15s FAILED\n%s' % (name, traceback.format_exc())


if __name__ == '__main__':
    ap = argparse.ArgumentParser()
    ap.add_argument('names', nargs='*')
    ap.add_argument('--quick', action='store_true')
    ap.add_argument('--preview')
    ap.add_argument('--jobs', type=int, default=4)
    a = ap.parse_args()
    os.makedirs(OUT, exist_ok=True)
    if a.preview:
        os.makedirs(a.preview, exist_ok=True)
    names = a.names or list(SURFACES) + CARDS
    jobs = [(x, a.quick, a.preview) for x in names]
    if a.jobs < 2 or len(jobs) < 2:
        for j in jobs:
            print(run(j), flush=True)
    else:
        with ProcessPoolExecutor(min(a.jobs, len(jobs))) as ex:
            for s in ex.map(run, jobs):
                print(s, flush=True)
