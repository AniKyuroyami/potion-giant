-- Weather as everybody sees it: light, haze, clouds, rain, snow, thunder; plus the whiteout of a blizzard and the tint under
-- water or acid.
local Lighting = game:GetService("Lighting")
local Shared = game:GetService("ReplicatedStorage").Shared
local Config = require(Shared.Config)
local Sky = {}
local Fx                                   -- client/Effects, for sounds and shaking
local state, camera
local atmosphere, grade, clouds, blur
local cur = {}
local flash, nextThunder = 0, 8
Sky.Whiteout = 0                           -- seconds of steam left

local DROPS, FLAKES = 90, 130
local drops, flakes, dropCF, flakeCF, dropPos, flakePos = {}, {}, {}, {}, {}, {}
local HIDDEN = CFrame.new(0, -900, 0)
local rng = Random.new()

local function bit(size, colour, t, shape)
	local p = Instance.new("Part")
	p.Anchored, p.CanCollide, p.CanQuery, p.CanTouch, p.CastShadow = true, false, false, false, false
	p.Size, p.Color, p.Transparency, p.Material = size, colour, t, Enum.Material.SmoothPlastic
	if shape then p.Shape = shape end
	p.CFrame = HIDDEN
	return p
end

function Sky.Init(stateFolder, effects)
	state, Fx, camera = stateFolder, effects, workspace.CurrentCamera
	atmosphere = Lighting:FindFirstChildOfClass("Atmosphere") or Instance.new("Atmosphere", Lighting)
	grade = Instance.new("ColorCorrectionEffect", Lighting)
	blur = Instance.new("BlurEffect", Lighting)
	blur.Size = 0
	clouds = workspace.Terrain:FindFirstChildOfClass("Clouds") or Instance.new("Clouds", workspace.Terrain)
	clouds.Density, clouds.Color = 0.55, Color3.fromRGB(255, 255, 255)
	local folder = Instance.new("Folder")
	folder.Name, folder.Parent = "WeatherBits", workspace
	for i = 1, DROPS do
		drops[i] = bit(Vector3.new(0.07, 3.4, 0.07), Color3.fromRGB(190, 210, 235), 0.45)
		dropPos[i], dropCF[i], drops[i].Parent = Vector3.new(0, -900, 0), HIDDEN, folder
	end
	for i = 1, FLAKES do
		local s = rng:NextNumber(0.18, 0.42)
		flakes[i] = bit(Vector3.new(s, s, s), Color3.fromRGB(255, 255, 255), 0.1, Enum.PartType.Ball)
		flakePos[i], flakeCF[i], flakes[i].Parent = Vector3.new(0, -900, 0), HIDDEN, folder
	end
	local w = Config.Weather[state:GetAttribute("Weather")] or Config.Weather.Clear
	for k, v in pairs(w) do cur[k] = v end
	cur.white, cur.under, cur.acid = 0, 0, 0
end

-- Every write to the light, the air or the clouds makes Roblox draw the sky again, so tiny steps are skipped.
local written = {}
local function set(object, property, value)
	local mine = written[object]
	if not mine then mine = {} written[object] = mine end
	local old = mine[property]
	if old ~= nil then
		if typeof(value) == "Color3" then
			if math.abs(value.R - old.R) + math.abs(value.G - old.G) + math.abs(value.B - old.B) < 0.008 then return end
		elseif math.abs(value - old) < 0.004 then
			return
		end
	end
	mine[property] = value
	object[property] = value
end

local function mixTo(key, target, k)
	local v = cur[key]
	if typeof(v) == "Color3" then cur[key] = v:Lerp(target, k) else cur[key] = v + (target - v) * k end
	return cur[key]
end

-- Falling bits around the camera. amount 0..1; roofed: nothing close to the camera.
local shownDrops, shownFlakes = false, false
local function fall(parts, pos, cfs, amount, speed, wind, dt, roofed, wasShown)
	local n = #parts
	local on = math.floor(n * math.clamp(amount, 0, 1) * Fx.Quality + 0.5)
	if on == 0 and not wasShown then return false end
	local c = camera.CFrame.Position
	local fallV = Vector3.new(wind.X, -speed, wind.Z) * dt
	local tilt = CFrame.Angles(math.atan2(-wind.Z, speed), 0, math.atan2(wind.X, speed))
	for i = 1, n do
		if i > on then
			cfs[i] = HIDDEN
			pos[i] = Vector3.new(0, -900, 0)
		else
			local p = pos[i] + fallV
			if p.Y < c.Y - 22 or math.abs(p.X - c.X) > 60 or math.abs(p.Z - c.Z) > 60 then
				local a, r = rng:NextNumber(0, 6.283), (roofed and 26 or 4) + rng:NextNumber() * 46
				p = Vector3.new(c.X + math.cos(a) * r, c.Y + rng:NextNumber(p.Y < -500 and -20 or 22, 34), c.Z + math.sin(a) * r)
			end
			pos[i] = p
			cfs[i] = CFrame.new(p) * tilt
		end
	end
	workspace:BulkMoveTo(parts, cfs, Enum.BulkMoveMode.FireCFrameChanged)
	return on > 0
end

function Sky.Flash(power) flash = math.max(flash, power or 1) end

local MIXED = {"fog", "ambient", "light", "tint", "cover", "haze", "density", "rain", "snow"}
local sinceLight, bloom, rays = 1, Lighting:FindFirstChildOfClass("BloomEffect"), Lighting:FindFirstChildOfClass("SunRaysEffect")
-- env: {water = level at the camera, acid = is the camera in the fog, roof = something overhead, wind = Vector3}
function Sky.Step(dt, env)
	local w = Config.Weather[state:GetAttribute("Weather")] or Config.Weather.Clear
	local k = 1 - math.exp(-dt / 3)
	for _, key in ipairs(MIXED) do mixTo(key, w[key], k) end
	Sky.Whiteout = math.max(0, Sky.Whiteout - dt)
	local blizzard = state:GetAttribute("Blizzard")
	mixTo("white", (blizzard and 1 or 0) + (Sky.Whiteout > 0 and 1.2 or 0), 1 - math.exp(-dt / 1.2))
	mixTo("under", env.under and 1 or 0, 1 - math.exp(-dt * 7))
	mixTo("acid", env.acid and 1 or 0, 1 - math.exp(-dt * 5))
	local lit = flash > 0
	flash = math.max(0, flash - dt * 3.2)
	local white = math.min(1, cur.white)

	sinceLight = sinceLight + dt
	if lit or sinceLight > 0.07 then
		sinceLight = 0
		local air = cur.fog:Lerp(Color3.fromRGB(236, 242, 250), white):Lerp(Color3.fromRGB(130, 200, 60), cur.acid * 0.8):Lerp(Color3.fromRGB(20, 90, 130), cur.under)
		set(atmosphere, "Density", math.min(0.94, cur.density + white * 0.42 + cur.acid * 0.25 + cur.under * 0.4))
		set(atmosphere, "Haze", cur.haze + white * 7)
		set(atmosphere, "Color", air)
		set(atmosphere, "Decay", air)
		set(atmosphere, "Offset", 0.1 + white * 0.1)
		set(Lighting, "Brightness", cur.light * (1 - white * 0.35) + flash * 3)
		set(Lighting, "OutdoorAmbient", cur.ambient:Lerp(Color3.new(1, 1, 1), math.min(1, flash * 0.6)))
		set(Lighting, "Ambient", cur.ambient:Lerp(Color3.new(0.2, 0.2, 0.25), 0.35))
		set(Lighting, "ColorShift_Top", cur.tint:Lerp(Color3.new(0, 0, 0), 0.9))
		set(clouds, "Cover", math.clamp(cur.cover, 0, 1))
		set(clouds, "Density", 0.45 + cur.cover * 0.35)
		set(clouds, "Color", Color3.new(1, 1, 1):Lerp(cur.fog, math.clamp(cur.cover - 0.45, 0, 1)))
		if bloom then bloom.Enabled = Fx.Quality > 0.5 end
		if rays then rays.Enabled = Fx.Quality > 0.8 end
	end
	grade.TintColor = Color3.new(1, 1, 1):Lerp(Color3.fromRGB(110, 190, 230), cur.under * 0.75):Lerp(Color3.fromRGB(170, 235, 110), cur.acid * 0.7):Lerp(Color3.fromRGB(225, 238, 255), white * 0.4)
	grade.Brightness = flash * 0.12 - cur.under * 0.05
	grade.Saturation = -white * 0.2
	blur.Size = cur.under * 9 + cur.acid * 2
	blur.Enabled = blur.Size > 0.05

	shownDrops = fall(drops, dropPos, dropCF, cur.rain * (1 - white), 120, env.wind * 3, dt, env.roof, shownDrops)
	shownFlakes = fall(flakes, flakePos, flakeCF, math.max(cur.snow * 0.6, white), blizzard and 16 or 10, blizzard and Vector3.new(38, 0, 14) or env.wind, dt, env.roof, shownFlakes)

	if w.stray then
		nextThunder = nextThunder - dt
		if nextThunder <= 0 then
			nextThunder = rng:NextNumber(5, 12)
			Sky.Flash(0.8)
			task.delay(rng:NextNumber(0.4, 1.6), function() Fx.Sound("boom", 0.5, rng:NextNumber(0.38, 0.55)) end)
		end
	end
end

return Sky
