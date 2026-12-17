# Potion Giant for Roblox

The Unity game rebuilt in Luau. `PotionGiant.rbxlx` is the whole place: open it in Roblox Studio and press Play (F5).
Nothing has to be uploaded first. The island, the giant, the effects and the screens are native parts, terrain and code.

**Publish:** Studio, signed in to the right account > File > Publish to Roblox > Create new experience. Afterwards, to keep
coins and records between visits: Home > Game Settings > Security > Enable Studio Access to API Services (only needed to
test saving inside Studio; the published game saves by itself). Set the access to Public when it should be playable.

**Change something:** edit the Lua files in `src/` (numbers are in `src/shared/Config.lua`), then

    python Roblox/build_place.py        # writes PotionGiant.rbxlx
    python Roblox/check.py              # compiles every script and simulates 60 runs for fairness

`Config.UNLOCK_ALL = true` gives every potion from the first wave. Set it to `false` to unlock them by level.

**Test keys, in Studio only:** 1-8 throw fire, flood, lightning, acid, blizzard, quake, meteors, tornado. H the giant waits,
G nothing hurts, R jump to the marked refuge, N next weather, K skip a pause, J clear everything, L 1000 coins.

| Folder | What |
|---|---|
| `src/shared` | rules both sides use: Config, Map (heights, regions, refuges), Planner (fair throws) |
| `src/server` | Main (waves, coins, perks), Disasters, Weather, Ground (terrain), Save |
| `src/client` | Main (controls), Giant (animation), Effects, Sky, Hud |
| `data/layout.json` | the island's layout, written by `dump_layout.py` from `Tools/blender/make_map.py` |

Different from Unity: several players share the same waves; banking coins keeps you in the run; no crouch and no Daily Run;
sounds are the few that ship with Roblox.
