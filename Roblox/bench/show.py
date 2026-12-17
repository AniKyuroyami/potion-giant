"""Prints the [BENCH] lines of the newest Studio logs as a table: python Roblox/bench/show.py [how many logs]"""
import glob
import os
import re
import sys

logs = sorted(glob.glob(os.path.join(os.environ['LOCALAPPDATA'], 'Roblox', 'logs', '*Studio*')), key=os.path.getmtime)
for f in logs[-int(sys.argv[1] if len(sys.argv) > 1 else 1):]:
    lines = open(f, encoding='utf-8', errors='replace').read().split('\n')
    bench = [x.split('[BENCH] ')[1] for x in lines if '[BENCH] ' in x and 'fps=' in x]
    if not bench:
        continue
    place = [x for x in lines if '.rbxlx' in x]
    print(os.path.basename(f), re.findall(r'\w+\.rbxlx', place[-1])[-1:] if place else '')
    for x in [x[-260:] for x in lines if 'FLog::Output' in x and re.search(r'\[PG\]|Client\.|Server\S*:\d+|Stack|attempt', x)][-6:]:
        print('   ERROR', x)
    for x in bench:
        d = dict(re.findall(r'(\S+?)=([\d.]+)', x))
        g = lambda k: float(d.get(k, 0))
        print('%-16s fps %5s  worst %6s ms  lua %s ms  cpu %.2f ms  gpu %.2f ms  physics %.2f ms  draws %.0f  shadow triangles %.0fk' % (
            x.split()[0], d['fps'], d['worst1%'], d['lua'], g('RenderCPUFrameTime') * 1e3, g('RenderGPUFrameTime') * 1e3,
            g('PhysicsStepTime') * 1e3, g('SceneDrawcallCount'), g('ShadowsTriangleCount') / 1e3))
