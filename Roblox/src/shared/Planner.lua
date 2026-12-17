-- Decides where a potion lands and whether it may be thrown at all. Port of ThrowPlanner.cs.
-- Fairness: a potion is only thrown when the player can reach ONE place that survives it and everything else that is out,
-- before the first of them can really hurt him:  reaction + running time <= tell + flight + the disaster's grace time.
local Config = require(script.Parent.Config)
local Map = require(script.Parent.Map)

local P = {}
local S = 3
local SPEED = 15               -- studs per second, between walking and sprinting
local PATH = 1.25              -- real ways are longer than straight lines
local REACT = 1.5
local REROUTE = 1.75           -- spare seconds when another disaster is already after him
P.MAX_TELL = 6
P.MAX_TELL_ALONE = 9
local EYE = 1.65 * S
local FLAT = Map.Flat
local DRY = Map.FLOOD_TOP + 1.5
local ABOVE_ACID = Map.ACID_TOP + 1 - EYE

-- Hexed spots (see Camp): {pos, startAt, liveAt, endAt}. Without startAt the giant has only noticed the spot: it still
-- protects from what is out already, but nothing new may count on it.
P.HEX = 28
P.Hexes = {}
function P.HexAt(pos)
	for _, h in ipairs(P.Hexes) do if FLAT(h.pos, pos) < P.HEX then return h end end
	return nil
end
function P.Closed(r)
	for _, h in ipairs(P.Hexes) do if FLAT(h.pos, r.pos) < P.HEX + 8 then return true end end
	return false
end

-- A threat: {type, landsIn, endsIn, target}. A situation: {pos, vel, yaw, intensity, cold, flood, threats}

function P.Protects(kind, potion) return Config.Potions[potion].refuge[kind] == true end

function P.Survives(r, potion)
	if P.Protects(r.kind, potion) then return true end
	if potion == "Red" or potion == "Purple" then return r.kind == "Lookout" or r.kind == "Shelter" end
	if potion == "Blue" then return r.pos.Y >= DRY end
	if potion == "Green" then return r.pos.Y >= ABOVE_ACID end
	return false
end

function P.SafeHere(potion, pos)
	local feet = math.max(pos.Y, Map.Height(pos.X, pos.Z))
	if potion == "Blue" then return feet >= DRY end
	if potion == "Green" then return feet >= ABOVE_ACID end
	return false
end

function P.Travel(from, r)
	local d = FLAT(from, r.pos)
	if d <= 10 and math.abs(from.Y - r.pos.Y) < 9 then return 0 end
	local t = d * PATH / SPEED
	local above = from.Y - Map.Height(from.X, from.Z)
	if above > 9 then t = t + above / 6.3 end
	if r.kind == "Lookout" then t = t + 4.5 end       -- the switchback ramp
	return t
end

local function lowest(a, b)
	local low = math.huge
	for i = 0, 6 do
		local u = i / 6
		local x, z = a.X + (b.X - a.X) * u, a.Z + (b.Z - a.Z) * u
		if x * x + z * z >= (Map.PIT + 6) * (Map.PIT + 6) then low = math.min(low, Map.Height(x, z)) end
	end
	return low < math.huge and low or 5 * S
end

-- Seconds until an undisturbed flood reaches a level (inverse of a smoothstep over 20 s).
function P.FloodSeconds(level, mul)
	if level <= 0 then return 0 end
	local y = level / Map.FLOOD_TOP
	if y >= 1 then return 999 end
	return (0.5 - math.sin(math.asin(1 - 2 * y) / 3)) * 20 / math.max(0.05, mul)
end

local function detour(player, impact, refuge)
	local ax, az, bx, bz = impact.X - player.X, impact.Z - player.Z, refuge.X - player.X, refuge.Z - player.Z
	local a, b = math.sqrt(ax * ax + az * az), math.sqrt(bx * bx + bz * bz)
	if a < 1.5 or b < a then return 0 end
	return (ax * bx + az * bz) / (a * b) > 0.7 and 2 or 0
end

-- Seconds after landing until the disaster can really hurt somebody on his way to this refuge.
function P.Grace(potion, s, impact, r)
	local hits = math.max(1, s.intensity)
	if potion == "Red" then
		return 3 + math.max(0, FLAT(impact, r.pos) - 36) / 12 - detour(s.pos, impact, r.pos)
	elseif potion == "Blue" then
		local low = math.max(0, lowest(s.pos, r.pos))
		if low >= DRY then return 999 end
		local wade = P.FloodSeconds(low + 3.6, s.flood)
		local under = P.FloodSeconds(low + EYE, s.flood) + 2.5
		return wade + 0.5 * (under - wade)
	elseif potion == "Green" then
		local eye = math.max(0, lowest(s.pos, r.pos)) + EYE
		if eye >= Map.ACID_TOP + 0.6 then return 999 end
		return math.clamp((eye - 1) / (Map.ACID_TOP - 1), 0, 1) * 25 + 1.5 / hits
	elseif potion == "Yellow" then
		return Map.Height(s.pos.X, s.pos.Z) + EYE > 36 and (hits < 1.6 and 6 or 4.5) or 7
	elseif potion == "White" then
		return 6 / math.max(0.25, s.cold) + 2 / hits
	elseif potion == "Purple" then
		return hits < 2 and 6 or 5
	elseif potion == "Orange" then
		return hits < 2 and 6.5 or 5
	end
	return 4.5 + (hits < 2 and 4 or 2.5) - detour(s.pos, impact, r.pos)
end

-- How long somebody can be on the move while this disaster is already running.
local function exposure(potion, s, r)
	if potion == "White" then return 6 / math.max(0.25, s.cold) + 2 / math.max(1, s.intensity) end
	if potion == "Blue" then return lowest(s.pos, r.pos) >= DRY and 999 or 0 end
	if potion == "Green" then return lowest(s.pos, r.pos) >= ABOVE_ACID and 999 or 2 end
	if potion == "Teal" or potion == "Orange" then return 6 end
	return 8
end

function P.InRefuge(s, potion)
	local hex = P.HexAt(s.pos)
	if hex and hex.startAt then return false end
	if P.SafeHere(potion, s.pos) then return true end
	for _, r in ipairs(Map.Refuges) do
		if P.Survives(r, potion) and P.Travel(s.pos, r) <= 0 then return true end
	end
	return false
end

-- What the screen tells a player, by the same rules: the refuge to run to and the seconds to sit still before he goes.
-- s: a situation, with .goal = the refuge he is already running to; safe(type): is he out of its reach where he stands? Returns nil when he can just stay.
function P.Guide(s, safe)
	local pos, threats = s.pos, s.threats
	local here, out, hex = nil, {}, P.HexAt(pos)
	local leave = hex ~= nil and hex.startAt ~= nil
	local fine = not leave
	for _, r in ipairs(Map.Refuges) do if not leave and P.Travel(pos, r) <= 0 then here = r end end
	for i, t in ipairs(threats) do
		out[i] = leave or not (safe(t.type) or (here ~= nil and P.Survives(here, t.type)))
		if out[i] then fine = false end
	end
	if fine then return nil, 0 end
	local best, cost, wait = nil, nil, 0
	for _, r in ipairs(Map.Refuges) do
		local travel, sit, through, deadline, helps = P.Travel(pos, r), 0, 0, 999, leave
		local c = travel
		for i, t in ipairs(threats) do
			if P.Survives(r, t.type) then
				if out[i] then
					helps = true
					if not P.Protects(r.kind, t.type) then c = c + 3 end
					-- Too far to make it before this one hurts? Then rather another one.
					local limit = t.landsIn + P.Grace(t.type, s, t.target, r)
					if t.landsIn <= 0 then limit = math.max(limit, exposure(t.type, s, r)) end
					if travel > limit then c = c + 25 + travel - limit end
					deadline = math.min(deadline, limit)
				elseif t.landsIn <= 0 and travel > exposure(t.type, s, r) then
					through = math.max(through, t.endsIn)    -- the way there leads through it
				end
			elseif out[i] then
				c = c + 60
			else
				sit = math.max(sit, t.endsIn)                -- he is safe from it here: let it pass first
			end
		end
		-- Let that one pass first, unless what is coming here is quicker.
		if through + travel + REACT <= deadline then sit = math.max(sit, through) elseif through > sit then c = c + 10 end
		c = c + sit - (r == s.goal and 8 or 0)            -- no changing his mind half way
		if helps and not P.Closed(r) and (not cost or c < cost) then best, cost, wait = r, c, sit end
	end
	return best, wait
end

-- How long it takes to notice the warning and get out of a hexed spot (down the ramp of a tower, for example).
function P.LeaveTime(pos)
	local above = pos.Y - Map.Height(pos.X, pos.Z)
	return REACT + 1 + (above > 9 and above / 6.3 or 0) + P.HEX * PATH / SPEED
end

-- Can somebody who has to leave his spot now still get away from everything that is out?
function P.CanMove(s, warn)
	if #s.threats == 0 then return true end
	for _, r in ipairs(Map.Refuges) do
		if not P.Closed(r) then
			local travel, fine = P.Travel(s.pos, r), true
			for _, a in ipairs(s.threats) do
				if a.endsIn > 0.5 then
					local limit = a.landsIn + P.Grace(a.type, s, a.target, r)
					if a.landsIn <= 0 then limit = math.max(limit, exposure(a.type, s, r)) end
					if not P.Survives(r, a.type) or travel + REACT + REROUTE > limit then fine = false break end
				end
			end
			if fine then return true end
		end
	end
	return false
end

-- The tell that makes this potion fair with this refuge, or nil when none does.
local function tellNeeded(potion, impact, s, r)
	local travel, wait = P.Travel(s.pos, r), 0
	for _, a in ipairs(s.threats) do
		if a.endsIn > 0.5 then
			if P.Survives(r, a.type) then
				if travel > 0 then
					local limit = a.landsIn + P.Grace(a.type, s, a.target, r)
					if a.landsIn <= 0 then
						local e = exposure(a.type, s, r)
						if not P.InRefuge(s, a.type) then e = e + a.landsIn end
						limit = math.max(limit, e)
					end
					if travel + REACT + REROUTE > limit then return nil end
				end
			else
				-- Only possible when he can sit that one out first, and he has to be safe from it already.
				if #s.threats > 1 or not P.InRefuge(s, a.type) then return nil end
				wait = a.endsIn
			end
		end
	end
	return wait + travel + REACT - Config.FLIGHT - P.Grace(potion, s, impact, r)
end

-- Returns fair, tell needed, refuge (nil = stay where you are).
function P.Evaluate(potion, impact, maxTell, s)
	if P.SafeHere(potion, s.pos) and not P.HexAt(s.pos) then
		local fine = true
		for _, a in ipairs(s.threats) do fine = fine and P.SafeHere(a.type, s.pos) end
		if fine then return true, 0, nil end
	end
	local best, bestR
	for _, r in ipairs(Map.Refuges) do
		if not P.Closed(r) and (P.Protects(r.kind, potion) or (#s.threats > 0 and P.Survives(r, potion))) then
			local t = tellNeeded(potion, impact, s, r)
			if t and (not best or t < best) then best, bestR = t, r end
		end
	end
	return best ~= nil and best <= maxTell, best or 999, bestR
end

-- ---------------------------------------------------------------- aim
local FAN = {0, 25, -25, 50, -50, 80, -80, 115, -115, 150, -150, 180}

function P.Landable(x, z)
	local r = math.sqrt(x * x + z * z)
	return r >= Map.ROAD + 6 and r <= Map.OUTER - 12 and Map.Height(x, z) >= -2.7
end

local function onRefuge(x, z)
	for _, r in ipairs(Map.Refuges) do
		local keep = r.kind == "Circle" and 30 or 21
		local dx, dz = r.pos.X - x, r.pos.Z - z
		if dx * dx + dz * dz < keep * keep then return true end
	end
	return false
end

-- 15-36 studs from the player, where he will be when it lands; "ahead" throws it further along his way.
function P.Aim(s, ahead, bearingOffset, d01)
	local p, v = s.pos, s.vel
	local speed = math.sqrt(v.X * v.X + v.Z * v.Z)
	local lo, hi = ahead and 36 or 15, ahead and 66 or 36
	local bearing, dist
	if speed > 3 then
		bearing = math.deg(math.atan2(v.X, v.Z)) + bearingOffset
		dist = speed * Config.FLIGHT + (ahead and 24 or 0) - 6 * d01
	else
		bearing = s.yaw + bearingOffset * 1.5
		dist = lo + (hi - lo) * d01
	end
	dist = math.clamp(dist, lo, hi)
	local home = Map.RegionAt(p)
	for relax = 0, 1 do
		for _, d in ipairs({dist, (lo + hi) / 2, lo, hi}) do
			for _, a in ipairs(FAN) do
				local th = math.rad(bearing + a)
				local x, z = p.X + math.sin(th) * d, p.Z + math.cos(th) * d
				if P.Landable(x, z) and Map.RegionAt(Vector3.new(x, 0, z)) == home and (relax == 1 or not onRefuge(x, z)) then
					return Map.Ground(x, z)
				end
			end
		end
	end
	-- He is on the beach or the inner road: the nearest landable ground on his own spoke.
	local r = math.max(1, Map.Radius(p))
	local want = math.clamp(r, Map.ROAD + 8, Map.OUTER - 14)
	return Map.Ground(p.X / r * want, p.Z / r * want)
end

-- Picks a fair potion for the player in `s`. order: shuffled potion names, used: names this wave already threw.
-- others: situations of the other living players, which must find it fair too (dropped when nothing fits).
function P.Choose(order, used, ahead, bearingOffset, d01, waveTell, s, others)
	local maxTell = #s.threats == 0 and P.MAX_TELL_ALONE or P.MAX_TELL
	local active = {}
	for _, a in ipairs(s.threats) do active[a.type] = true end
	local impact = P.Aim(s, ahead, bearingOffset, d01)
	for pass = 1, 4 do
		local allowUsed, all = pass == 2 or pass == 4, pass <= 2
		for _, potion in ipairs(order) do
			if not active[potion] and (allowUsed or not used[potion]) and (pass > 2 or not P.SafeHere(potion, s.pos)) then
				local fair, tell = P.Evaluate(potion, impact, maxTell, s)
				if fair and all then
					for _, o in ipairs(others) do
						local f, t = P.Evaluate(potion, impact, maxTell, o)
						fair = fair and f
						tell = math.max(tell, t)
					end
				end
				if fair then return {type = potion, target = impact, tell = math.max(waveTell, tell)} end
			end
		end
	end
	return nil
end

return P
