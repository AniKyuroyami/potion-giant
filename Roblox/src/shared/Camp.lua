-- Nobody hides in one place for ever. Whoever stays in one spot gets noticed, and the giant hexes that spot: first a warning,
-- then cursed ground for a while. Fair like the potions: the warning only starts when everybody in there can get to another
-- safe place, and Planner never counts on a refuge that is hexed or about to be.
local Config = require(script.Parent.Config)
local Map = require(script.Parent.Map)
local P = require(script.Parent.Planner)

local Camp = {}

-- spots: [player] = {pos, time}. hexes: {pos, startAt, liveAt, endAt}; without startAt it is only noticed so far.
function Camp.New() return {spots = {}, hexes = {}} end

-- Is somebody near this spot still on the run from a potion? He may be counting on it: the giant waits.
local function needed(people, centre)
	for _, p in ipairs(people) do
		if Map.Flat(p.situation.pos, centre) < 220 then
			for _, a in ipairs(p.situation.threats) do
				if a.endsIn > 0.5 and not P.InRefuge(p.situation, a.type) then return true end
			end
		end
	end
	return false
end

function Camp.Clear(self)
	self.spots = {}
	for n = #self.hexes, 1, -1 do table.remove(self.hexes, n) end
end

-- people: list of {id, situation}; active: only waves count, the calm is for breathing. Returns the ids noticed just now.
function Camp.Step(self, dt, now, people, active)
	local hexes, noticed = self.hexes, {}
	P.Hexes = hexes
	for n = #hexes, 1, -1 do
		local h, used = hexes[n], false
		for _, p in ipairs(people) do if Map.Flat(h.pos, p.situation.pos) < P.HEX then used = true end end
		if h.endAt and now > h.endAt or not h.startAt and not used then table.remove(hexes, n) end
	end
	if not active then return noticed end
	for _, p in ipairs(people) do
		local pos, spot = p.situation.pos, self.spots[p.id]
		if not spot or Map.Flat(spot.pos, pos) > P.HEX + 4 then
			spot = {pos = pos, time = 0}
			self.spots[p.id] = spot
		end
		spot.time = spot.time + dt
		if spot.time > Config.CAMP and not P.HexAt(pos) then
			local centre = pos
			for _, r in ipairs(Map.Refuges) do if Map.Flat(r.pos, pos) < 22 then centre = r.pos end end
			if not needed(people, centre) then
				hexes[#hexes + 1] = {pos = centre}
				noticed[#noticed + 1] = p.id
			end
		end
	end
	for _, h in ipairs(hexes) do
		if not h.startAt then
			local free, warn = true, 8
			for _, p in ipairs(people) do
				if Map.Flat(h.pos, p.situation.pos) < P.HEX then
					local need = P.LeaveTime(p.situation.pos)
					warn = math.max(warn, need)
					free = free and P.CanMove(p.situation, need)
				end
			end
			if free then h.startAt, h.liveAt, h.endAt = now, now + warn, now + warn + Config.HEX_LASTS end
		end
	end
	return noticed
end

function Camp.Forget(self, id) self.spots[id] = nil end

return Camp
