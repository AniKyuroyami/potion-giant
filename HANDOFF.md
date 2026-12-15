# HANDOFF: Potion Giant - single-player disaster survival (Unity 6)

Written 2026-12-15 for Claude Code, taking over from a Claude chat session. Read all of it before touching the project.

## 1. Goal

Aniket wants a complete, playable game in this Unity project, modelled on Roblox's Natural Disaster Survival with one twist: a very big NPC stands in the middle of the map and throws potions, and each potion causes a disaster where it lands. His requirements:

- Single-player, first person.
- Multiple disasters.
- A weather system.
- A hook that keeps the player in the game and motivates them to stay.
- A main menu "and all" (pause, end screen, settings).
- Optimised.
- Everything visible in Unity: real objects in the Hierarchy and saved scenes and prefabs, not a scene that is empty until Play.

He works fast, wants to see results in the editor, and prefers that you make sensible calls instead of asking. Raise real decisions; don't ask about defaults. Sections 4 to 7 are a design he has NOT reviewed line by line: the potion table and the map are agreed, the numbers, weather and hook are proposals. Build them, tune freely, and tell him what you changed.

## 2. State right now

Done:
- Map designed, modelled in Blender and exported to `Tools/blender/IslandMap.fbx` (1.2 MB, 186 mesh objects). It is NOT in `Assets/` yet.
- Blender generator scripts are in `Tools/blender/` (section 3).

Not done (all yours): everything in Unity. No scripts, scenes, prefabs or imports exist. `Assets/` is the untouched Universal 3D template; the only scene is `Scenes/SampleScene.unity`.

Project facts, checked 2026-12-15:
- Path: `C:\Users\anipi\game`. It is not a git repo. `git init` plus a Unity .gitignore before large changes is worth doing: it is the only undo you will have.
- Unity 6000.3.29f1. The editor is usually open on this project, so do not start a second Unity (batchmode) on it.
- URP 17.3.0 (`PC_RPAsset` and `Mobile_RPAsset` in `Assets/Settings`), linear colour space.
- Input System 1.20.1 with `activeInputHandler: 1`, meaning the new Input System ONLY. `UnityEngine.Input.*` throws at runtime. `Assets/InputSystem_Actions.inputactions` (template default) exists; check which actions it has before relying on it. The EventSystem needs `InputSystemUIInputModule`.
- uGUI 2.0.0 (TextMeshPro is included, but TMP Essentials are not imported). AI Navigation 2.0.16 and Test Framework 1.6.0 are installed.
- No audio, texture or icon assets exist. Placeholders are fine; say so when you report.
- Blender 5.0.1: `C:\Program Files\Blender Foundation\Blender 5.0\blender.exe`. A lone `blender.exe` (5.2) on the Desktop does not run; ignore it.

Working with the open editor:
- Unity only recompiles when the editor refreshes (window focus). After writing files, ask him to click the Unity window or bring it forward yourself, then read `%LOCALAPPDATA%\Unity\Editor\Editor.log` for `error CS`.
- You cannot see the Game view. Say plainly what you verified by log or test and what nobody has played yet.

## 3. The map

A round island about 200 m across. Blender is Z-up, 1 unit = 1 m. Five regions are 72-degree wedges around a central pit. Angles are in Blender coordinates, measured from +X counter-clockwise.

| Region | Centre angle | Ground height | Contents |
|---|---|---|---|
| Village | 90 | about 5 m, flat | 11 houses, clock tower at (0, 64) |
| Cliffs | 18 | ramps from 5 m at r=32 up to a 20 m plateau at r>=60 | 22 boulders, 6 pines |
| Swamp | -54 | around 0 m, ponds dip below sea level | 6 boardwalks, lily pads, dead trees |
| Ruins | -126 | about 4.6 m | 4 roofed tunnels, 4 arches, 8 walls, 12 pillars |
| Forest | 162 | about 5.3 m, low hills | 75 trees (4 leafy and 3 pine meshes, instanced) |

Radial layout:
- r < 22: the pit. Floor at -10 m, covered by the "Potion Pool" disc at 3 m. Falling in should kill.
- r 22 to 31: flat sand ring road at 5 m. Spawn here.
- r 31 to 92: the regions.
- r 92 to 101: coast, dropping to -4 m. The "Sea" disc is at 0 m, radius 230.

Things to know:
- Axis mapping after FBX import is not verified. Work it out from the Clock Tower (Blender (0, 64), on the village centre line) and the giant, who faces Blender -Y.
- The FBX hierarchy is flat: no parent per region. Group objects under region parents by name and position. Object names: Island Terrain, Sea, Potion Pool, Potion Giant, Clock Tower, House, Tree, Pine, Boardwalk, Lily Pad, Dead Tree, Ruin Tunnel, Ruin Arch, Ruin Wall, Ruin Pillar, Boulder (with .001 style suffixes).
- `terrain_h(x, y)` and `weights(x, y)` in `make_map.py` give ground height and region. Port them to C# for region lookup without raycasts.
- "Potion Giant" is ONE static mesh, not rigged. About 49 m to the hat tip, right arm raised with a red bottle at Blender (-15, -5, 46). For a throw, either move the whole body procedurally or split the arm and bottle into separate objects in `build_giant()` and re-export.
- Known export issue: Blender printed "Cannot register a valid material index" warnings for the instanced trees. Check tree materials after import.
- Materials are flat colours only. No textures.
- Size estimate (not measured): roughly 300k triangles, nearly all in the leafy trees at about 6k each.
- Regenerate with `blender.exe -b -P Tools\blender\export_map_fbx.py -- <out.fbx>`. The map is seeded and deterministic; edit `make_map.py` to change it. `make_trees.py` is an earlier standalone grove and is not needed.

## 4. Core loop and disasters

Core rule: every region is safe from some potions and deadly in others, so the player has to keep moving.

| Potion | Effect | Safe | Deadly |
|---|---|---|---|
| Red (fire) | Flames spread through anything wooden | Swamp, cliffs | Forest, village |
| Blue (flood) | Water rises from the lowest ground, tops out at 12 m | Cliff plateau | Swamp, ruin tunnels |
| Yellow (lightning) | Strikes the highest points | Ruin tunnels, indoors | Cliffs, treetops |
| Green (acid fog) | Heavy gas that pools on low ground | Cliffs, hilltops | Swamp, tunnels |
| White (blizzard) | Freezes anyone in the open; swamp water turns to ice | Houses, tunnels | Open cliffs |
| Purple (quake) | Buildings and walls collapse | Forest, open ground | Village, ruins |

Run structure (endless, in waves):
- Spawn on the ring road facing the giant. 8 s countdown.
- Wave n throws 1 potion for waves 1 to 3, 2 for waves 4 to 7 (6 s apart, different regions), 3 from wave 8.
- Per potion: tell (giant raises the bottle, colour readable) 3.0 s, shrinking 0.15 s per wave to a floor of 1.5 s -> flight 2.5 s on an arc, with a ring on the ground at the landing point -> disaster for about 30 s -> calm 8 s, shrinking to 4 s.
- Intensity multiplier: 1 + 0.12 x (wave - 1). Apply it to damage and spawn rates, not durations.
- Targeting: 60% the region the player is in, 40% another. Standing still must never be safe.
- The map degrades through a run: burnt and collapsed things stay that way until the next run.

Player: 100 HP; no regeneration during a disaster, 5 HP/s in calm. Walk 6 m/s, sprint 9 m/s on 5 s of stamina, jump 1.4 m. Slope limit about 50 degrees so the cliff ramp is walkable and the cliff sides are not.

Disasters:
- Fire (local, spreads). Ignites everything burnable within 12 m of impact. Every 2 s each burning object can ignite burnables within 8 m. An object burns 12 s, then stays charred. 15 HP/s within 3 m of flames. Burnable: trees, houses, boardwalks. Never spreads over water, rock or the ring road.
- Flood (island-wide). Water plane rises 0 -> 12 m over 20 s, holds 10 s, drains 10 s. Water deeper than 1.2 m halves speed. Camera under water: 3 s of breath, then 20 HP/s.
- Lightning (island-wide, 25 s). One strike every 1.2 s. Half the strikes go for the player if nothing is overhead AND they are above 12 m or within 4 m of a tree or tower; the rest hit random tall objects. 1 s warning circle (4 m radius), then 60 damage inside it.
- Acid fog (starts at impact, levels out). A flat fog surface rises to 6.2 m absolute over 25 s. 12 HP/s while the camera is below it. On 5 m ground it is knee-deep and survivable; in swamp, tunnels and forest dips it is over your head.
- Blizzard (island-wide, 30 s). A cold meter fills in 6 s while exposed (no roof within 6 m overhead), then 10 HP/s. Shelter or standing within 5 m of fire empties it. Swamp water becomes walkable, slippery ice. Visibility 25 m.
- Quake (one region, 20 s). Camera shake. Structures in the region collapse one by one in random order; 50 damage inside a footprint plus 2 m. In regions with no structures, telegraphed 3 m fissures for 25 damage. On the cliffs, boulders roll downhill.

Combos (from wave 4, when two potions overlap):
- Flood + lightning: a strike on water hurts anyone in water within 25 m.
- Fire + blizzard: steam, visibility 8 m for 10 s; the fire goes out.
- Acid + flood: the water itself does 6 HP/s on contact.
- Quake + flood: the water rises twice as fast.

## 5. Weather system

An ambient layer that runs all the time, separate from potions, and changes how each potion plays.

| State | Visibility | Effect on play |
|---|---|---|
| Clear | 400 m | None |
| Overcast | 250 m | None; signals a change |
| Rain | 150 m | Fire spreads half as often and burns 30% shorter; flood rises 25% faster |
| Fog | 40 m | Bottle colour unreadable beyond 60 m, HUD potion icon shows "?"; the landing ring still shows |
| Storm | 120 m | Wind pushes the player 1.5 m/s (3 m/s on the cliffs); lightning rate x1.5; one stray telegraphed strike every 20 s |
| Snow | 100 m | Cold meter fills 1.5x faster; swamp ponds frozen; fire burns 20% shorter |

- Changes every 45 to 90 s through a weighted chain: Clear <-> Overcast; Overcast -> Rain, Fog, Snow or Clear; Rain <-> Storm; Fog, Snow -> Overcast. Blend all values over 10 s.
- Forecast: the HUD shows the next state 15 s before it arrives, so the player can plan around it.
- Each run starts Clear or Overcast. Weather keeps running through calm phases.
- Build: a `WeatherState` ScriptableObject per state; a `WeatherSystem` that blends RenderSettings fog, light colour and intensity, ambient colour and wind, moves a rain/snow particle box with the camera, and exposes the modifiers above for disasters to read.

## 6. The hook

Natural Disaster Survival keeps people because other players are there. Single-player needs its own reasons: a decision with stakes every wave, something permanent gained every run, and a next goal that is always on screen.

1. Streak and cash-out. Each potion survived pays 10 x wave x multiplier coins. The multiplier starts at x1 and gains 0.25 per wave survived, capped at x5. In every calm phase a 5 s prompt offers "Bank N coins and leave". Dying loses half of the unbanked coins. This is the core decision of the game.
2. Levels unlock the game. XP = potions survived, always kept. Level 1 has only Red and Blue; then Yellow, Green, White, Purple, combos, Storm and Snow weather arrive one level at a time, and level 2 comes after the first run. Each early run should end with "new potion unlocked". Add a Settings toggle "Unlock everything (testing)" so he can see all six disasters straight away.
3. Shop. Perks bought with coins, two equipped at a time: Double jump; Gas mask (acid fog damage halved); Warm coat (cold meter 2x slower); Rubber boots (immune to electrified water); Lucky charm (+20% coins); Second wind (revive once at 30 HP).
4. Bonus objective per wave, optional, +50% coins for that wave. Examples: stay in the forest during the fire; be within 30 m of the giant when the potion lands; finish the wave above 50 HP.
5. Records and Daily Run. The menu shows best wave, total potions survived and deaths per potion. Daily Run uses the date as the seed (same potion order and weather for the whole day) and keeps today's best.
6. The end screen is the retention screen. Show what killed you with a one-line tip for that potion, coins kept and lost, and the XP bar with the next unlock and how far away it is. "Run again" is focused by default and restarts in under 2 s (reset in place, no scene reload).
7. The giant has a voice. Short taunts as subtitles when you survive a wave ("Still standing? Try THIS.").

Save as JSON in `Application.persistentDataPath`: coins, XP, level, owned and equipped perks, records, per-potion stats, daily best with its date, settings.

## 7. Screens

- Main menu (its own scene; camera slowly orbits the island with the giant idle): Play, Daily Run, Shop, Stats, Settings, Quit. Shows coins, level and best wave.
- Settings: mouse sensitivity, FOV 60 to 100, invert Y, master volume, quality Low/Medium/High, "Unlock everything (testing)".
- HUD: health, stamina, wave, unbanked coins with multiplier, current potion icon with a countdown ring, bonus objective, weather now and next, compass strip marking the five regions and the giant, damage direction. Breath and cold meters only while relevant.
- Pause (Esc): Resume, Settings, Quit to menu (loses unbanked coins; say so on the button).
- End screen: see hook item 6.

## 8. Suggested structure

Folders: `Assets/Game/Scripts`, `Scripts/Editor`, `Prefabs`, `ScriptableObjects`, `Materials`, `Scenes`; map in `Assets/Map`.

- `GameManager`: run state machine (Countdown, Wave, Calm, Dead), wave scaling, events.
- `GiantController`: picks the target, plays the tell, launches the potion, taunts.
- `PotionProjectile`, `PotionDefinition` (ScriptableObject: colour, icon, disaster prefab, unlock level).
- `Disaster` base with `FireDisaster`, `FloodDisaster`, `LightningDisaster`, `AcidFogDisaster`, `BlizzardDisaster`, `QuakeDisaster`; `ComboRules`.
- `Burnable`, `Collapsible`: components added to map objects by the scene builder, by object name.
- `RegionMap`: static region and ground-height lookup (port of `weights` and `terrain_h`).
- `WeatherSystem`, `WeatherState`.
- `PlayerController` (CharacterController + Input System), `PlayerHealth`, `PlayerStatus` (sheltered, in water, in fog, cold).
- `Progression` (coins, XP, levels, perks, objectives, daily seed), `SaveSystem`.
- UI: `MenuController`, `HudController`, `PauseMenu`, `EndScreen`, `ShopScreen`, `SettingsScreen`.
- `Editor/SceneBuilder`: menu command (Tools > Potion Giant > Build Scenes) that builds `MainMenu.unity` and `Game.unity` from the FBX, adds colliders and components, creates prefabs and registers both scenes in Build Settings. This is what makes everything visible in the editor, and it can be re-run after map changes.

`Game.unity` hierarchy: Environment (island grouped by region, flood water plane, acid fog plane), Actors (Player, Giant), Systems (GameManager, WeatherSystem, Progression, pools), UI (Canvas, EventSystem), Lighting (Directional Light, Global Volume).

## 9. Optimisation budget

- Target 60 fps at 1080p on a laptop GPU, with Low/Medium/High tiers.
- Mark the map static. Enable GPU instancing on shared materials (trees, pillars and boulders already share meshes). Add LODs or distance culling for tree foliage if the triangle count hurts.
- Colliders: MeshCollider on terrain, houses, ruins and boardwalks; capsules on tree trunks; none on foliage or lily pads.
- One directional light, shadow distance about 80 m, 2 cascades. No real-time point lights for fire: emissive material plus particles.
- Pool potions, strikes, flames and debris. Cap live particles at about 2000.
- No per-frame allocations or `Find`/`GetComponent` calls in Update. Fog through RenderSettings, not volumetrics. Far clip 500 m.

## 10. Build order

Keep the project compiling after every step.

1. Git, import the FBX, check axes, scale and materials, write `RegionMap` and check it against the Clock Tower.
2. `SceneBuilder`: Game scene with map, colliders, light and player. Walk around.
3. `GameManager`, giant, projectile, Fire and Flood, basic HUD.
4. The other four disasters, `Burnable`, `Collapsible`, combos.
5. Weather.
6. Progression, save, shop, objectives, daily run, end screen.
7. Main menu scene, settings, pause.
8. Optimisation pass with the profiler.

EditMode tests are cheap for `RegionMap`, wave scaling and the save round-trip.

## 11. Done means

- Opening `MainMenu` and pressing Play gives menu -> run -> end screen -> back to menu with no console errors.
- All six potions work and each region behaves as in the table.
- Weather changes during a run and changes how at least two potions play.
- Coins, level and perks persist between sessions, and the cash-out prompt works.
- Scenes, prefabs and scripts are saved under `Assets/` and visible when the editor is not in Play mode.

When you report back, say plainly what is finished, what is placeholder, and what has not been play-tested.