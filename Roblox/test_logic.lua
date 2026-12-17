-- Runs the shared modules with small stand-ins for the Roblox types, then simulates thousands of throws and whole runs with
-- a player who does what the HUD tells him (reacts after 1.2 s, runs at 12 studs/s).
local mt = {}
mt.__index = function(v, k)
	if k == "Magnitude" then return math.sqrt(v.X ^ 2 + v.Y ^ 2 + v.Z ^ 2) end
	if k == "Unit" then local m = v.Magnitude return Vector3.new(v.X / m, v.Y / m, v.Z / m) end
end
Vector3 = {new = function(x, y, z) return setmetatable({X = x or 0, Y = y or 0, Z = z or 0}, mt) end}
mt.__add = function(a, b) return Vector3.new(a.X + b.X, a.Y + b.Y, a.Z + b.Z) end
mt.__sub = function(a, b) return Vector3.new(a.X - b.X, a.Y - b.Y, a.Z - b.Z) end
mt.__mul = function(a, k) return Vector3.new(a.X * k, a.Y * k, a.Z * k) end
Vector3.zero = Vector3.new()
Color3 = {fromRGB = function() return {} end, new = function() return {} end}
math.clamp = function(v, a, b) return math.max(a, math.min(b, v)) end
local DIR = "@SHARED@/"
local cache, real = {}, require
script = {Parent = {Config = "Config", Map = "Map", MapData = "MapData", Planner = "Planner"}}
require = function(n)
	if not cache[n] then cache[n] = assert(loadfile(DIR .. n .. ".lua"))() end
	return cache[n]
end
local Config, Map, P = require("Config"), require("Map"), require("Planner")
print(string.format("heights: road %.1f  village %.1f  plateau %.1f  pit %.1f  sea floor %.1f", Map.Height(0, 80), Map.Height(0, -210), Map.Point("Cliffs", 360).Y, Map.Height(0, 0), Map.Height(520, 0)))
assert(math.abs(Map.Height(0, 80) - 15) < 1.5 and Map.Point("Cliffs", 360).Y > 54 and Map.Height(0, 0) < -20)
for _, r in ipairs(Map.Regions) do assert(Map.RegionAt(Map.Point(r, 250)) == r, r) end
local kinds = {}
for _, r in ipairs(Map.Refuges) do
	kinds[r.kind] = (kinds[r.kind] or 0) + 1
	assert(Map.RegionAt(r.pos) == r.region, r.kind .. " " .. r.region)
	if r.kind == "Lookout" then assert(r.pos.Y > 40, "low lookout") end
	if r.kind == "Shelter" or r.kind == "Circle" then assert(math.abs(Map.Height(r.pos.X, r.pos.Z) - r.pos.Y) < 2.6, "floor gap at " .. r.region .. " " .. r.kind .. " " .. Map.Height(r.pos.X, r.pos.Z) - r.pos.Y) end
end
print("refuges", kinds.Lookout, kinds.Shelter, kinds.Circle, kinds.HighGround)

-- Every spot of the island, every potion, on its own: is there always a fair throw?
local spots, worst = 0, 0
for a = 0, 355, 6 do
	for r = 96, 440, 24 do
		local pos = Map.Ground(math.cos(math.rad(a)) * r, math.sin(math.rad(a)) * r)
		if pos.Y > -2.5 then
			local s = {pos = pos, vel = Vector3.zero, yaw = a, intensity = 1, cold = 1, flood = 1, threats = {}}
			for _, k in ipairs(Config.Order) do
				local fair, tell = P.Evaluate(k, P.Aim(s, false, 0, 0.5), P.MAX_TELL_ALONE, s)
				if not fair then worst = worst + 1 end
				spots = spots + 1
			end
		end
	end
end
print(string.format("single throws: %d of %d need another potion", worst, spots))
assert(worst / spots < 0.12, "too many unfair single throws")

-- Whole runs.
math.randomseed(7)
local thrown, deaths, stuck, most, tells = 0, 0, 0, 0, 0
for run = 1, 60 do
	local pos, vel, goal, react = Map.Ground(0, -150), Vector3.zero, nil, 0
	for wave = 1, 14 do
		local threats, outside = {}, {}
		local n, atOnce, gap, tell0 = Config.PotionsInWave(wave), Config.PotionsAtOnce(wave), Config.Gap(wave), Config.Tell(wave)
		local done, nextAt, t, telling, used = 0, 0.6, 0, 0, {}
		local roam = Map.Point(Map.Regions[math.random(5)], math.random(110, 420), math.random(-28, 28))
		while done < n or #threats > 0 do
			local dt = 0.1
			t = t + dt
			assert(t < 900, "wave never ends")
			for i = #threats, 1, -1 do
				local a = threats[i]
				a.landsIn, a.endsIn = a.landsIn - dt, a.endsIn - dt
				if a.endsIn <= 0 then table.remove(threats, i) outside[a.type] = nil end
			end
			local s = {pos = pos, vel = vel, yaw = 0, intensity = Config.Intensity(wave), cold = 1, flood = 1, threats = threats}
			if done < n and t >= nextAt and t >= telling and #threats < atOnce then
				local order = {}
				for i, k in ipairs(Config.Order) do table.insert(order, math.random(1, i), k) end
				local plan = P.Choose(order, used, math.random() < 0.3, math.random(-40, 40), math.random(), tell0, s, {})
				if plan then
					local _, _, r = P.Evaluate(plan.type, plan.target, plan.tell + 0.01, s)
					goal, react = r, 1.2
					threats[#threats + 1] = {type = plan.type, landsIn = plan.tell + 2.5, endsIn = plan.tell + 2.5 + Config.Potions[plan.type].duration, target = plan.target}
					used[plan.type], done, thrown, tells = true, done + 1, thrown + 1, tells + plan.tell
					telling, nextAt = t + plan.tell, t + plan.tell + gap
					most = math.max(most, #threats)
				else
					nextAt, stuck = t + 0.5, stuck + 1
				end
			end
			react = react - dt
			local to = #threats == 0 and roam or goal and goal.pos or pos
			local hold = false
			for _, a in ipairs(threats) do
				if goal and a ~= threats[#threats] and not P.Survives(goal, a.type) then hold = true end
			end
			local from = pos
			if react <= 0 and not hold then
				local d = Map.Flat(pos, to)
				if d > 1.2 then
					local x, z = pos.X + (to.X - pos.X) / d * 1.2, pos.Z + (to.Z - pos.Z) / d * 1.2
					pos = Map.Ground(x, z)
				elseif goal and #threats > 0 then pos = goal.pos end
			end
			vel = (pos - from) * 10
			for _, a in ipairs(threats) do
				if a.landsIn < 0 then
					local safe = P.SafeHere(a.type, pos)
					for _, r in ipairs(Map.Refuges) do if P.Survives(r, a.type) and Map.Flat(r.pos, pos) < 12 then safe = true end end
					if safe then outside[a.type] = nil else outside[a.type] = (outside[a.type] or 0) + dt end
					local limit = math.max(P.Grace(a.type, s, a.target, goal or Map.Refuges[1]), a.type == "Blue" and 6 or 8)
					if (outside[a.type] or 0) > limit + 2.5 then
						deaths = deaths + 1
						outside[a.type] = -999
					end
				end
			end
		end
	end
end
print(string.format("runs: %d potions thrown, %d caught him on the way (%.1f%%), up to %d at once, average tell %.1f s, planner waited %d times", thrown, deaths, deaths / thrown * 100, most, tells / thrown, stuck))
assert(deaths / thrown < 0.02, "unfair")
