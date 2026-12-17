-- Builds the island's terrain from the height map. Runs once when a server starts (about a second), or by hand from the
-- command bar to see it while editing:  require(game.ServerScriptService.Main.Ground).Build(true)
local Map = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("Map"))
local Ground = {}

local V = 4
local M = Enum.Material
local LOW, HIGH = -8, 19             -- voxel rows: -32 .. 76 studs
local SIDE = 136                     -- voxels from the centre to the edge: 544 studs

local function hash(i, j)
	local n = math.sin(i * 127.1 + j * 311.7) * 43758.5453
	return n - math.floor(n)
end

local function materialAt(x, z, h, slope, i, j)
	local r = math.sqrt(x * x + z * z)
	if r < Map.PIT + 3 then return M.Basalt end
	if r < Map.ROAD then return M.Cobblestone end
	local patch = math.noise(x * 0.018, z * 0.018, 3.7)
	local region = Map.RegionAt(Vector3.new(x, 0, z))
	if r > Map.OUTER + 10 or (h < 3.4 and r > Map.OUTER - 24) then
		return region == "Cliffs" and h > 8 and M.Rock or M.Sand
	end
	-- A path from the ring road out to the coast in every region.
	local off = Map.Turn(Map.Angle(Vector3.new(x, 0, z)), Map.Centre[region])
	local side = math.abs(math.sin(math.rad(off)) * r + math.sin(r * 0.022) * 20)
	if region ~= "Swamp" and side < (region == "Village" and 11 or 7) and r < Map.OUTER - 20 then
		return region == "Village" and M.Cobblestone or M.Ground
	end
	if region == "Village" then return patch > 0.28 and M.Ground or M.Grass end
	if region == "Forest" then return patch > 0.18 and M.Ground or M.LeafyGrass end
	if region == "Swamp" then return (h < 0.6 or patch > 0.22) and M.Mud or M.Grass end
	if region == "Ruins" then return patch > 0.12 and M.Sandstone or (patch < -0.2 and M.Pavement or M.Grass) end
	if slope > 0.75 then return M.Rock end
	return patch > 0.05 and M.Slate or (h > 45 and M.Grass or M.Ground)
end

function Ground.Build(force)
	local terrain = workspace.Terrain
	if terrain:GetAttribute("Island") and not force then return end
	terrain:Clear()
	local block = 34                  -- voxels per side of one write
	local height, surface = {}, {}
	for i = -SIDE, SIDE do
		height[i] = {}
		for j = -SIDE, SIDE do height[i][j] = Map.Height((i + 0.5) * V, (j + 0.5) * V) end
	end
	for i = -SIDE, SIDE - 1 do
		surface[i] = {}
		for j = -SIDE, SIDE - 1 do
			local h = height[i][j]
			local slope = math.max(math.abs(height[i + 1][j] - h), math.abs(height[i][j + 1] - h)) / V
			surface[i][j] = materialAt((i + 0.5) * V, (j + 0.5) * V, h, slope, i, j)
		end
	end
	local rows = HIGH - LOW
	local air, water, rock = M.Air, M.Water, M.Rock
	for bi = -SIDE, SIDE - 1, block do
		for bj = -SIDE, SIDE - 1, block do
			local mats, occs = {}, {}
			for a = 1, block do
				local mx, ox = {}, {}
				for k = 1, rows do mx[k] = {}; ox[k] = {} end
				for b = 1, block do
					local i, j = bi + a - 1, bj + b - 1
					local h, top = height[i][j], surface[i][j]
					for k = 1, rows do
						local y0 = (LOW + k - 1) * V
						local fill = (h - y0) / V
						if fill >= 0.04 then
							mx[k][b] = (h - y0 > 10 and top ~= M.Sand) and rock or top
							ox[k][b] = math.min(1, fill)
						elseif y0 < 0 and h < 0 and (i * i + j * j) * 16 > Map.ROAD * Map.ROAD then
							mx[k][b] = water
							ox[k][b] = 1
						else
							mx[k][b] = air
							ox[k][b] = 0
						end
					end
				end
				mats[a], occs[a] = mx, ox
			end
			local corner = Vector3.new(bi * V, LOW * V, bj * V)
			terrain:WriteVoxels(Region3.new(corner, corner + Vector3.new(block * V, rows * V, block * V)), V, mats, occs)
		end
		if bi % (block * 2) == 0 then task.wait() end
	end
	-- Open sea around the island, as far as anybody can see.
	local edge, far = SIDE * V, 1500
	local mid, w = (edge + far) / 2, far - edge
	for _, b in ipairs({{mid, 0, w, far * 2}, {-mid, 0, w, far * 2}, {0, mid, edge * 2, w}, {0, -mid, edge * 2, w}}) do
		terrain:FillBlock(CFrame.new(b[1], -14, b[2]), Vector3.new(b[3], 4, b[4]), M.Sand)
		terrain:FillBlock(CFrame.new(b[1], -6, b[2]), Vector3.new(b[3], 12, b[4]), M.Water)
		task.wait()
	end
	terrain.WaterColor = Color3.fromRGB(28, 112, 150)
	terrain.WaterTransparency = 0.45
	terrain.WaterWaveSize = 0.18
	terrain.WaterWaveSpeed = 9
	terrain.WaterReflectance = 0.6
	local ok = pcall(function()
		terrain:SetMaterialColor(M.Grass, Color3.fromRGB(96, 140, 58))
		terrain:SetMaterialColor(M.LeafyGrass, Color3.fromRGB(78, 118, 50))
		terrain:SetMaterialColor(M.Mud, Color3.fromRGB(74, 66, 48))
		terrain:SetMaterialColor(M.Sand, Color3.fromRGB(222, 200, 148))
	end)
	if not ok then warn("[PG] terrain colours not set") end
	terrain:SetAttribute("Island", true)
end

return Ground
