-- All the numbers of the game in one place. Distances are in studs: 3 studs = 1 metre of the Unity version.
local C = {}

C.S = 3
C.UNLOCK_ALL = false         -- testing: true gives every potion and weather from the first wave instead of unlocking them by level.

-- ---------------------------------------------------------------- player
C.WALK = 14
C.SPRINT = 22
C.STAMINA = 7                -- seconds of sprint
C.STAMINA_REFILL = 5
C.CAMP = 20                  -- seconds in one spot until the giant notices (see Camp)
C.HEX_LASTS = 45             -- seconds a hexed spot stays cursed
C.HEX_DPS = 12
C.CALM_REGEN = 5             -- HP per second between waves
C.BREATH = 3                 -- seconds with the head under water
C.DROWN_DPS = 20

-- The first lesson (client/Coach): how long a beginner cannot die, how long the giant waits for him to learn the controls,
-- and how much longer his first break is. A server only waits while everybody in it is a beginner.
C.LESSON = 150
C.LESSON_WAIT = 40
C.LESSON_CALM = 11
C.LESSON_HP = 15             -- nothing takes a beginner below this

-- ---------------------------------------------------------------- potions
C.Order = {"Red", "Blue", "Yellow", "Green", "White", "Purple", "Orange", "Teal"}
C.Potions = {
	Red = {name = "FIRE", color = Color3.fromRGB(230, 40, 30), duration = 30, level = 1, refuge = {Circle = true},
		advice = "Get to a stone circle, away from anything wooden", tip = "Fire spreads through wood. Run for rock, water or a stone circle."},
	Blue = {name = "FLOOD", color = Color3.fromRGB(35, 100, 245), duration = 40, level = 1, refuge = {Lookout = true, HighGround = true},
		advice = "Climb a lookout tower or the cliff plateau", tip = "The flood stops below the lookout decks. Climb a tower or the cliff plateau."},
	Yellow = {name = "LIGHTNING", color = Color3.fromRGB(250, 210, 35), duration = 25, level = 2, refuge = {Shelter = true},
		advice = "Get under a roof: shelter, tunnel or house", tip = "Lightning hits the highest point. Get under a roof and off the towers."},
	Green = {name = "ACID FOG", color = Color3.fromRGB(60, 205, 45), duration = 35, level = 3, refuge = {Lookout = true, HighGround = true},
		advice = "Get high: lookout tower or the cliffs", tip = "Acid fog fills the low ground. Keep your head above it."},
	White = {name = "BLIZZARD", color = Color3.fromRGB(230, 242, 255), duration = 30, level = 4, refuge = {Shelter = true, Circle = true},
		advice = "Get indoors or stand by a brazier", tip = "The cold kills in the open. Get under a roof or stand by a fire."},
	Purple = {name = "QUAKE", color = Color3.fromRGB(155, 45, 220), duration = 20, level = 5, refuge = {Circle = true},
		advice = "Get into the open: a stone circle, away from walls", tip = "Buildings collapse in a quake. Stand in the open."},
	Orange = {name = "METEORS", color = Color3.fromRGB(255, 130, 30), duration = 25, level = 6, refuge = {Shelter = true},
		advice = "Get under a stone roof: shelter or tunnel", tip = "Meteors hit the marked circles. Watch the ground and get under a stone roof."},
	Teal = {name = "TORNADO", color = Color3.fromRGB(30, 205, 190), duration = 28, level = 7, refuge = {Shelter = true},
		advice = "Get inside a stone shelter or tunnel", tip = "The tornado throws whatever it catches. Get inside a shelter."},
}
C.RefugeNames = {Lookout = "LOOKOUT TOWER", Shelter = "STONE SHELTER", Circle = "STONE CIRCLE", HighGround = "HIGH GROUND"}

-- ---------------------------------------------------------------- waves
C.COUNTDOWN = 6
C.FLIGHT = 2.5
C.ARC = 105
C.RAGE_EVERY = 5

function C.IsRage(wave) return wave > 0 and wave % C.RAGE_EVERY == 0 end

function C.PotionsInWave(wave)
	local n = wave <= 1 and 1 or wave <= 3 and 2 or wave <= 7 and 3 or 4
	if C.IsRage(wave) then n = n + 1 end
	return math.min(n, 5)
end

function C.PotionsAtOnce(wave)
	if wave <= 1 then return 1 end
	if wave >= 8 or C.IsRage(wave) then return 4 end
	return wave <= 3 and 2 or 3
end

function C.Tell(wave)
	local t = 3 - 0.18 * (math.max(1, wave) - 1)
	if C.IsRage(wave) then t = t * 0.8 end
	return math.max(1.4, t)
end

function C.Gap(wave)
	local g = 7 - 0.5 * (math.max(1, wave) - 1)
	if C.IsRage(wave) then g = g * 0.67 end
	return math.max(3, g)
end

function C.Intensity(wave) return 1 + 0.12 * (math.max(1, wave) - 1) end
function C.Calm(wave) return math.max(7, 9 - 0.2 * (math.max(1, wave) - 1)) end

-- ---------------------------------------------------------------- coins, levels, perks
C.MULT_STEP = 0.25
C.MULT_MAX = 5
C.LevelXp = {0, 2, 6, 12, 20, 30, 42, 56, 72, 90}

function C.Level(xp)
	local l = 1
	for i = 2, #C.LevelXp do if xp >= C.LevelXp[i] then l = i end end
	return l
end

C.PerkOrder = {"DoubleJump", "GasMask", "WarmCoat", "RubberBoots", "LuckyCharm", "SecondWind"}
C.Perks = {
	DoubleJump = {name = "Double jump", text = "Jump a second time in the air", price = 300},
	GasMask = {name = "Gas mask", text = "Acid fog hurts half as much", price = 250},
	WarmCoat = {name = "Warm coat", text = "You freeze half as fast", price = 250},
	RubberBoots = {name = "Rubber boots", text = "Electrified water cannot hurt you", price = 200},
	LuckyCharm = {name = "Lucky charm", text = "20% more coins", price = 400},
	SecondWind = {name = "Second wind", text = "Survive one deadly hit per run", price = 500},
}
C.MAX_EQUIPPED = 2           -- 3 with the Third perk pass

-- Trails: only for looks, bought with coins.
C.TrailOrder = {"Ember", "Frost", "Toxic", "Storm", "Royal", "Rainbow"}
C.Trails = {
	Ember = {name = "Ember", price = 400, colors = {Color3.fromRGB(255, 190, 60), Color3.fromRGB(230, 40, 30)}},
	Frost = {name = "Frost", price = 600, colors = {Color3.fromRGB(240, 250, 255), Color3.fromRGB(90, 190, 255)}},
	Toxic = {name = "Toxic", price = 900, colors = {Color3.fromRGB(200, 255, 90), Color3.fromRGB(40, 160, 50)}},
	Storm = {name = "Storm", price = 1300, colors = {Color3.fromRGB(255, 240, 120), Color3.fromRGB(90, 80, 220)}},
	Royal = {name = "Royal", price = 2000, colors = {Color3.fromRGB(255, 215, 90), Color3.fromRGB(150, 50, 220)}},
	Rainbow = {name = "Rainbow", price = 3300, colors = {Color3.fromRGB(255, 60, 60), Color3.fromRGB(255, 210, 60), Color3.fromRGB(70, 220, 90), Color3.fromRGB(60, 150, 255), Color3.fromRGB(190, 80, 255)}},
}

-- ---------------------------------------------------------------- sold for Robux
-- The ids come from create.roblox.com (Monetization). While an id is 0 the shop shows SOON. The shop reads the real price
-- from Roblox; the price here is only what it shows until that answer arrives.
C.PassOrder = {"VIP", "DoubleCoins", "ThirdPerk", "Admin"}
C.Passes = {
	VIP = {id = 2128988335, price = 99, name = "VIP", text = "Gold name and chat tag, 25% more coins"},
	DoubleCoins = {id = 2129924308, price = 149, name = "2x Coins", text = "Every potion you survive pays double"},
	ThirdPerk = {id = 2129380322, price = 79, name = "Third perk slot", text = "Wear three perks instead of two"},
	Admin = {id = 2132108250, price = 299, name = "Admin panel", text = "Throw potions, set the weather, fly, heal"},
}
C.CoinPacks = {
	{id = 3747272846, price = 25, coins = 1000, name = "1,000 coins", text = "A pouch from the giant's shelf"},
	{id = 3747273018, price = 59, coins = 3000, name = "3,000 coins", text = "A whole cauldron"},
	{id = 3747273139, price = 129, coins = 8000, name = "8,000 coins", text = "The giant's own savings"},
}

function C.CoinRate(perks, vip, double)
	return (perks.LuckyCharm and 1.2 or 1) * (vip and 1.25 or 1) * (double and 2 or 1)
end

-- Admin panel. Seconds to wait between uses; the owner of the game never waits.
C.Admin = {Throw = 12, Weather = 20, Heal = 15, Refuge = 10, Clear = 60, Skip = 20, God = 1, Fly = 1, Speed = 1}
C.ADMIN_SPEED = 1.6
C.FLY = 55

C.Objectives = {
	{id = "healthy", text = "Finish the wave above 50 HP"},
	{id = "close", text = "Be within 30 m of the giant when a potion lands"},
	{id = "travel", text = "Visit two regions this wave"},
	{id = "unhurt", text = "Take no damage this wave"},
}

-- ---------------------------------------------------------------- weather
C.WeatherOrder = {"Clear", "Overcast", "Rain", "Fog", "Storm", "Snow"}
local function weather(t)
	t.spread = t.spread or 1; t.burn = t.burn or 1; t.flood = t.flood or 1
	t.lightning = t.lightning or 1; t.cold = t.cold or 1; t.wind = t.wind or 0
	t.rain = t.rain or 0; t.snow = t.snow or 0; t.cover = t.cover or 0.5
	return t
end
C.Weather = {
	Clear = weather{view = 1500, fog = Color3.fromRGB(175, 208, 240), ambient = Color3.fromRGB(128, 141, 164), light = 2.6, tint = Color3.fromRGB(255, 246, 225), cover = 0.5, haze = 1.0, density = 0.22},
	Overcast = weather{view = 900, fog = Color3.fromRGB(178, 190, 206), ambient = Color3.fromRGB(130, 140, 155), light = 1.7, tint = Color3.fromRGB(224, 230, 240), cover = 0.85, haze = 2, density = 0.32},
	Rain = weather{view = 560, fog = Color3.fromRGB(122, 140, 160), ambient = Color3.fromRGB(105, 118, 138), light = 1.1, tint = Color3.fromRGB(190, 204, 230), cover = 0.95, haze = 2.4, density = 0.38, rain = 0.6, spread = 2, burn = 0.7, flood = 1.25},
	Fog = weather{view = 170, fog = Color3.fromRGB(204, 211, 211), ambient = Color3.fromRGB(145, 152, 152), light = 1.3, tint = Color3.fromRGB(235, 235, 225), cover = 0.8, haze = 6, density = 0.5, hideColour = 180},
	Storm = weather{view = 430, fog = Color3.fromRGB(64, 72, 92), ambient = Color3.fromRGB(80, 88, 112), light = 0.7, tint = Color3.fromRGB(160, 174, 225), cover = 1, haze = 2.6, density = 0.42, rain = 1, wind = 4.5, lightning = 1.5, stray = true, spread = 2, burn = 0.7, flood = 1.25},
	Snow = weather{view = 380, fog = Color3.fromRGB(218, 228, 241), ambient = Color3.fromRGB(160, 172, 196), light = 1.8, tint = Color3.fromRGB(236, 244, 255), cover = 0.9, haze = 3, density = 0.4, snow = 1, cold = 1.5, frozen = true, burn = 0.8},
}
C.WeatherNext = {
	Clear = {{"Overcast", 1}},
	Overcast = {{"Clear", 0.25}, {"Rain", 0.35}, {"Fog", 0.2}, {"Snow", 0.2}},
	Rain = {{"Overcast", 0.55}, {"Storm", 0.45}},
	Fog = {{"Overcast", 1}},
	Storm = {{"Rain", 1}},
	Snow = {{"Overcast", 1}},
}

-- ---------------------------------------------------------------- sounds (all of these ship with Roblox, nothing is uploaded)
C.Sounds = {
	boom = "rbxasset://sounds/impact_explosion_03.mp3",
	water = "rbxasset://sounds/impact_water.mp3",
	land = "rbxasset://sounds/action_jump_land.mp3",
	jump = "rbxasset://sounds/action_jump.mp3",
	fall = "rbxasset://sounds/action_falling.ogg",
	tick = "rbxasset://sounds/volume_slider.ogg",
	swim = "rbxasset://sounds/action_swim.mp3",
}

-- ---------------------------------------------------------------- the giant's voice
C.Lines = {
	first = {"One potion and you're still breathing? Beginner's luck.", "That was just me clearing my throat.", "Good, you can run. You'll need that."},
	wave = {"Still standing? Try THIS.", "Hold still. This next one is my favourite.", "I brewed that all morning and you just WALKED away?", "Fine. Bigger bottle.",
		"Run, little thing. It makes the island look busy.", "That was the mild one.", "My shelf is long and my aim is getting better.",
		"You're ruining a perfectly good catastrophe.", "Lucky. Luck is not a refuge.", "Keep those coins warm. I'll collect them later.", "Don't look so pleased. I have cupboards of these."},
	camp = {"I can SMELL you in there.", "Comfortable? Let me fix that.", "Found you. That spot is mine now.", "Hiding is cheating, little thing."},
	low = {"You look terrible. One more sip should do it.", "Limping already? I've barely opened the cupboard.", "Careful. You're leaking."},
	start = {"A visitor! Let's see how you take your potions.", "Back again? I kept your potions warm.", "Welcome to my island. Mind the weather."},
	rage = {"ENOUGH! The whole shelf, then!", "Now you've made me ANGRY!"},
	over = {"And that is why nobody visits.", "Mop that up, somebody.", "Same time tomorrow?"},
}

return C
