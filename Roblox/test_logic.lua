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
script = {Parent = {Config = "Config", Map = "Map", MapData = "MapData", Planner = "Planner", Camp = "Camp"}}
require = function(n)
	if not cache[n] then cache[n] = assert(loadfile(DIR .. n .. ".lua"))() end
	return cache[n]
end
local Config, Map, P, Camp = require("Config"), require("Map"), require("Planner"), require("Camp")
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

-- Whole runs with somebody who does what the screen says. "roam" wanders about between potions, "lazy" only moves when he is
-- told to, "afk" runs to the first refuge and then never moves again: that one has to die soon.
math.randomseed(7)
local function play(style, runs, waves)
	local causes = {}
	local thrown, deaths, hexed, stuck, most, tells, hexes, ended = 0, 0, 0, 0, 0, 0, 0, 0
	for run = 1, runs do
		local pos, vel, goal, react, climb, clock, hp, arrived = Map.Ground(0, -150), Vector3.zero, nil, 0, 0, 0, 100, false
		local camp = Camp.New()
		P.Hexes = camp.hexes
		for wave = 1, waves do
			local threats, outside = {}, {}
			local n, atOnce, gap, tell0 = Config.PotionsInWave(wave), Config.PotionsAtOnce(wave), Config.Gap(wave), Config.Tell(wave)
			local done, nextAt, t, telling, used, idle = 0, 0.6, 0, 0, {}, 0
			local roam = Map.Point(Map.Regions[math.random(5)], math.random(110, 420), math.random(-28, 28))
			while (done < n or #threats > 0) and hp > 0 do
				local dt = 0.1
				t, clock = t + dt, clock + dt
				assert(t < 900, "wave never ends")
				for i = #threats, 1, -1 do
					local a = threats[i]
					a.landsIn, a.endsIn = a.landsIn - dt, a.endsIn - dt
					if a.endsIn <= 0 then table.remove(threats, i) outside[a.type] = nil end
				end
				local s = {pos = pos, vel = vel, yaw = 0, intensity = Config.Intensity(wave), cold = 1, flood = 1, threats = threats}
				hexes = hexes + #Camp.Step(camp, dt, clock, {{id = 1, situation = s}}, true)
				if done < n and t >= nextAt and t >= telling and #threats < atOnce then
					local order = {}
					for i, k in ipairs(Config.Order) do table.insert(order, math.random(1, i), k) end
					local plan = P.Choose(order, used, math.random() < 0.3, math.random(-40, 40), math.random(), tell0, s, {})
					if plan then
						react, idle = 1.2, 0
						threats[#threats + 1] = {type = plan.type, landsIn = plan.tell + 2.5, endsIn = plan.tell + 2.5 + Config.Potions[plan.type].duration, target = plan.target}
						used[plan.type], done, thrown, tells = true, done + 1, thrown + 1, tells + plan.tell
						telling, nextAt = t + plan.tell, t + plan.tell + gap
						most = math.max(most, #threats)
					else
						nextAt, stuck, idle = t + 0.5, stuck + 1, idle + 0.5
						if #threats == 0 and idle > 2 and not P.HexAt(pos) then Camp.Clear(camp) end
					end
				end
				react = react - dt
				-- He does what the screen says.
				local wait
				s.goal = goal
				goal, wait = P.Guide(s, function(kind) return P.SafeHere(kind, pos) end)
				if style == "afk" then
					if not goal and #threats > 0 then arrived = true end
					if arrived then goal, wait = nil, 0 end
				end
				local to = goal and goal.pos or style == "roam" and #threats == 0 and roam or pos
				local from = pos
				if react <= 0 and wait <= 0 then
					local d = Map.Flat(pos, to)
					local above = pos.Y - Map.Height(pos.X, pos.Z)
					if d > 1.2 and above > 9 and climb < above / 6.3 then climb = climb + dt       -- down the ramp first
					elseif d > 1.2 then
						local x, z = pos.X + (to.X - pos.X) / d * 1.2, pos.Z + (to.Z - pos.Z) / d * 1.2
						pos, climb = Map.Ground(x, z), 0
					elseif goal and pos.Y < goal.pos.Y - 9 and climb < 4.5 then climb = climb + dt     -- up the ramp
					elseif goal then pos, climb = goal.pos, 0 end
				end
				vel = (pos - from) * 10
				local hex = P.HexAt(pos)
				if hex and hex.liveAt and clock > hex.liveAt then hp = hp - Config.HEX_DPS * dt else hp = math.min(100, hp + dt) end
				if hp <= 0 then hexed = hexed + 1 end
				for _, a in ipairs(threats) do
					if a.landsIn < 0 then
						local safe = P.SafeHere(a.type, pos)
						for _, r in ipairs(Map.Refuges) do if P.Survives(r, a.type) and Map.Flat(r.pos, pos) < 12 then safe = true end end
						if safe then outside[a.type] = nil else outside[a.type] = (outside[a.type] or 0) + dt end
						local limit = math.max(P.Grace(a.type, s, a.target, goal or Map.Refuges[1]), a.type == "Blue" and 6 or 8)
						if (outside[a.type] or 0) > limit + 2.5 then
							deaths = deaths + 1
							local key = a.type .. (hex and (hex.liveAt and " leaving a hex" or " noticed") or "")
							causes[key] = (causes[key] or 0) + 1
							if DEBUG then
								local list = {}
								for _, x in ipairs(threats) do list[#list + 1] = string.format("%s lands %.1f ends %.1f", x.type, x.landsIn, x.endsIn) end
								print(style, run, wave, string.format("t %.1f  goal %s %s dist %.0f wait %.1f  y %.0f  |", t, goal and goal.kind or "-", goal and goal.region or "-", goal and Map.Flat(goal.pos, pos) or 0, wait, pos.Y), a.type, table.concat(list, "; "))
							end
							outside[a.type] = -999
							if style == "afk" then hp = 0 end
						end
					end
				end
			end
			if hp <= 0 then ended = ended + wave break end
			if wave == waves then ended = ended + wave end
		end
	end
	P.Hexes = {}
	for k, v in pairs(causes) do print("      caught by " .. k .. ": " .. v) end
	print(string.format("%-5s %d potions thrown, %d caught him on the way (%.1f%%), noticed %d times, killed by a hex %d times, up to %d at once, average tell %.1f s, planner waited %d times, average run %.1f waves",
		style, thrown, deaths, deaths / thrown * 100, hexes, hexed, most, tells / thrown, stuck, ended / runs))
	return deaths / thrown, hexed, ended / runs
end
local a, b = play("roam", 60, 14)
assert(a < 0.003 and b == 0, "unfair for somebody who moves")
a, b = play("lazy", 60, 14)
assert(a < 0.003 and b == 0, "unfair for somebody who follows the marker")
local _, _, waves = play("afk", 200, 14)
assert(waves < 3, "camping still works")
