"""Makes a copy of the place that plays by itself and prints speed numbers. Never publish the copy.

    python Roblox/bench/make.py            # every disaster  -> bench/out/all.rbxlx
    python Roblox/bench/make.py quake      # five earthquakes, one per region, same order every time -> bench/out/quake.rbxlx
    python Roblox/bench/make.py quake old.rbxlx      # the same for another copy of the place, to compare

Open the copy in Studio, press Play, keep Studio in front (it drops to 15 fps behind another window), wait about 3 minutes
for [BENCH] done, then: python Roblox/bench/show.py
"""
import os
import sys

here = os.path.dirname(os.path.abspath(__file__))
kind = sys.argv[1] if len(sys.argv) > 1 else 'all'
src = sys.argv[2] if len(sys.argv) > 2 else os.path.join(here, '..', 'PotionGiant.rbxlx')
place = open(src, encoding='utf-8').read()
if kind == 'quake':
    old = 'local region = Map.RegionAt(impact)\n\tstate:SetAttribute("Quake", region)'
    assert place.count(old) == 1, 'Start.Purple in Disasters.lua changed: update this line'
    place = place.replace(old, 'benchN = (benchN or 0) + 1\n\tlocal region = Map.Regions[(benchN - 1) % #Map.Regions + 1]\n\tstate:SetAttribute("Quake", region)')
code = open(os.path.join(here, kind + '.lua'), encoding='utf-8').read()
script = ('<Item class="LocalScript" referent="RBENCH"><Properties><string name="Name">Bench</string>'
          '<ProtectedString name="Source"><![CDATA[%s]]></ProtectedString></Properties></Item>\n' % code)
at = place.index('<Item class="LocalScript"')
os.makedirs(os.path.join(here, 'out'), exist_ok=True)
out = os.path.join(here, 'out', kind + ('_' + os.path.splitext(os.path.basename(src))[0] if len(sys.argv) > 2 else '') + '.rbxlx')
open(out, 'w', encoding='utf-8', newline='\n').write(place[:at] + script + place[at:])
print(out)
