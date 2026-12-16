"""Simple placeholder versions of every texture, so that the rest of the team has files within a minute."""
import numpy as np
from artlib import *

BASE = dict(grass='7a9c46', forest_floor='76663f', heath='8f9350', dirt='a98d62', mud='6b5a41', sand='dcc694',
            cobble='a39a8a', cliff_rock='998f84', pit_rock='6f6874', boulder_rock='9a9a94', stone_brick='a8a195',
            ruin_stone='b3a98f', plaster='e6dcc4', wood_planks='a87c50', wood_beam='8f6740', bark_broad='806650',
            bark_pine='96664a', bark_dead='a39a8c', roof_tiles='c4704e', slate='7f8894', robe_fabric='8a62b4',
            hat_felt='6f4f98', giant_skin='aecb96', beard_hair='e4e1d6', gold='e6b84c', leather='8d5c3a')


def surface(name, n=512):
    X, Y = grid(n)
    i = sorted(BASE).index(name)
    if name in ('cobble', 'cliff_rock', 'pit_rock', 'stone_brick', 'ruin_stone', 'slate', 'roof_tiles', 'wood_planks'):
        pts = jitter_points(8, 8, .6, i)
        ident, e, *_ = cells(X, Y, pts, 1.0, .004)
        h = step(0, .03, e) * .8 + cloud(n, .05, i, 3) * .05
        t = np.random.default_rng(i).normal(0, .06, 64).astype(F)[ident]
    else:
        h = .5 + cloud(n, .06, i, 4) * .12
        t = cloud(n, .2, i + 1, 3) * .04
    h = clamp(h)
    c = np.broadcast_to(rgb(BASE[name]), (n, n, 3)) * (1 + t + (h - .6) * .5)[..., None]
    return dict(albedo=clamp(c), height=h, smooth=np.full((n, n), .75 if name == 'gold' else .2, F),
                metal=np.full((n, n), 1.0 if name == 'gold' else 0.0, F), relief=.04)
