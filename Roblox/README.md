# Potion Giant for Roblox

The Unity game rebuilt in Luau. `PotionGiant.rbxlx` is the whole place: open it in Roblox Studio and press Play (F5).
Nothing has to be uploaded first. The island, the giant, the effects and the screens are native parts, terrain and code.

**Publish:** it is already an experience called Potion Giant on the account aaron_oommgg. To update it: Studio, signed in to
that account > open the rebuilt place > File > Publish As > Potion Giant. The published game saves coins and records by itself;
to test saving inside Studio, turn on Experience Settings > Security > Enable Studio Access to API Services.

**Passes and coin packs:** names, prices and ids are in `src/shared/Config.lua` (`C.Passes`, `C.CoinPacks`). An id of 0 shows
SOON in the shop. The price a player sees is always the one set on Roblox. Icons: `store/`, drawn by `store/make_icons.py`. The page's icon and
thumbnails: `store/make_page_art.py`, from the in-game shots in `store/shots`.
The owner of the experience has every pass. The admin panel opens with P; its potions still have to be survivable for everybody,
and its own powers (god mode, flying, speed, heal, teleport) switch off coins and records until the next run.

**No camping:** stay in one spot for 20 seconds (`C.CAMP`) while nothing threatens you and the giant hexes it: a warning, then
purple ground that hurts for 45 seconds. He waits until everybody in it can leave safely. After a death you have to press Run
Again, so standing still earns nothing. Rules: `src/shared/Camp.lua`.

**Tutorial:** somebody's first run is a lesson in seven cards (walk, run, watch the giant, reach the refuge, wait, bank, do not
camp), learned by doing it in the real game. They cannot die until they have seen one wave through, and while only beginners are
in the server the giant waits for them (`C.LESSON...`). It comes once (`taught` in the save); the ? button and HOW TO PLAY on
the title screen open the rules and can start it again. What the cards say and when: `src/client/Coach.lua`.

**Controls:** Ctrl runs, not Shift, because Roblox's Shift Lock uses Shift. Touch has a Run button, gamepads use X or L3. On touch
the Run button is placed left of Jump and the health bar goes under the coins, so neither is under a thumb.

**Change something:** edit the Lua files in `src/` (numbers are in `src/shared/Config.lua`), then

    python Roblox/build_place.py        # writes PotionGiant.rbxlx
    python Roblox/check.py              # compiles every script and simulates hundreds of runs: fair for players who move, deadly for AFK ones

Potions and weather unlock by level. `Config.UNLOCK_ALL = true` gives all of them from the first wave, for testing.

**Test keys, in Studio only:** 1-8 throw fire, flood, lightning, acid, blizzard, quake, meteors, tornado. H the giant waits,
G nothing hurts, R jump to the marked refuge, N next weather, K skip a pause, J clear everything, L 1000 coins.

| Folder | What |
|---|---|
| `src/shared` | rules both sides use: Config, Map (heights, regions, refuges), Planner (fair throws, the refuge marker), Camp (no camping) |
| `src/server` | Main (waves, coins, perks, admin), Disasters, Weather, Ground (terrain), Passes (passes, coin packs), Save |
| `src/client` | Main (controls), Coach (the tutorial), Giant (animation), Effects, Sky, Hud |
| `data/layout.json` | the island's layout, written by `dump_layout.py` from `Tools/blender/make_map.py` |

Different from Unity: several players share the same waves; banking coins keeps you in the run; no crouch and no Daily Run;
sounds are the few that ship with Roblox.
