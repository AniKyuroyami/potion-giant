-- Where things are: regions, ground height and refuges. No raycasts, works on server and client.
local Data = require(script.Parent.MapData)

local Map = {}
local S = 3

Map.PIT = 22 * S
Map.ROAD = 31 * S
Map.OUTER = 150 * S
Map.COAST = 162 * S
Map.SEA = 0
Map.POOL = 3 * S
Map.FLOOD_TOP = 12 * S
Map.ACID_TOP = 6.2 * S
Map.SPAWN = Vector3.new(0, 5 * S, -50 * S)
Map.Regions = {"Village", "Cliffs", "Swamp", "Ruins", "Forest"}
Map.Centre = {Village = 90, Cliffs = 18, Swamp = -54, Ruins = -126, Forest = 162}
Map.Tint = {
	Village = Color3.fromRGB(240, 208, 120), Cliffs = Color3.fromRGB(190, 196, 206), Swamp = Color3.fromRGB(110, 190, 140),
	Ruins = Color3.fromRGB(214, 164, 116), Forest = Color3.fromRGB(105, 200, 90),
}
Map.Refuges = Data.Refuges

-- ---------------------------------------------------------------- heights
local value = {}
for i = 1, #Data.ALPHABET do value[string.byte(Data.ALPHABET, i)] = i - 1 end
local N, HALF, CELL = Data.N, Data.HALF, Data.CELL
local grid = {}
for j = 1, N do
	local row, line = {}, Data.Rows[j]
	for i = 1, N do
		row[i] = (value[string.byte(line, i * 2 - 1)] * 90 + value[string.byte(line, i * 2)]) / Data.STEP - Data.BASE
	end
	grid[j] = row
end

function Map.Height(x, z)
	local fx = math.clamp((x + HALF) / CELL, 0, N - 1.001)
	local fz = math.clamp((z + HALF) / CELL, 0, N - 1.001)
	local i, j = math.floor(fx), math.floor(fz)
	local u, v = fx - i, fz - j
	local a, b = grid[j + 1], grid[j + 2]
	return (a[i + 1] * (1 - u) + a[i + 2] * u) * (1 - v) + (b[i + 1] * (1 - u) + b[i + 2] * u) * v
end

function Map.Ground(x, z) return Vector3.new(x, Map.Height(x, z), z) end

-- ---------------------------------------------------------------- regions (angles as in the Blender map: from +X towards -Z)
function Map.Radius(p) return math.sqrt(p.X * p.X + p.Z * p.Z) end

local function turn(a, b) return (a - b + 180) % 360 - 180 end
Map.Turn = turn

function Map.Angle(p) return math.deg(math.atan2(-p.Z, p.X)) end

function Map.RegionAt(p)
	local th, best, bestD = Map.Angle(p), "Village", 999
	for _, r in ipairs(Map.Regions) do
		local d = math.abs(turn(th, Map.Centre[r]))
		if d < bestD then best, bestD = r, d end
	end
	return best
end

function Map.Point(region, radius, offsetDeg)
	local a = math.rad(Map.Centre[region] + (offsetDeg or 0))
	return Map.Ground(math.cos(a) * radius, -math.sin(a) * radius)
end

function Map.RandomPoint(region, rng, rMin, rMax, half)
	local lo, hi = rMin or 40 * S, rMax or 140 * S
	local r = math.sqrt(lo * lo + (hi * hi - lo * lo) * rng:NextNumber())
	return Map.Point(region, r, (rng:NextNumber() * 2 - 1) * (half or 30))
end

function Map.Flat(a, b)
	local dx, dz = a.X - b.X, a.Z - b.Z
	return math.sqrt(dx * dx + dz * dz)
end

return Map
