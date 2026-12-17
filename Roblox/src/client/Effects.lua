-- Everything the disasters look and sound like. Only parts, lights and the effects built into Roblox: nothing to upload.
local TweenService = game:GetService("TweenService")
local SoundService = game:GetService("SoundService")
local Debris = game:GetService("Debris")
local Shared = game:GetService("ReplicatedStorage").Shared
local Config = require(Shared.Config)
local Map = require(Shared.Map)

local Fx = {}
local folder = Instance.new("Folder")
folder.Name, folder.Parent = "Effects", workspace
local rng = Random.new()
local camera = workspace.CurrentCamera
local M = Enum.Material
local state, Giant, Sky
Fx.Shake = 0
Fx.Quality = 1           -- 1 on a fast device, down to 0.3 on one that struggles (see Fx.StepQuality)

-- ---------------------------------------------------------------- helpers
local function part(size, cf, colour, material, t, shape)
	local p = Instance.new("Part")
	p.Anchored, p.CanCollide, p.CanQuery, p.CanTouch, p.CastShadow = true, false, false, false, false
	p.TopSurface, p.BottomSurface = Enum.SurfaceType.Smooth, Enum.SurfaceType.Smooth
	p.Size, p.Color, p.Material, p.Transparency = size, colour, material or M.Neon, t or 0
	if shape then p.Shape = shape end
	p.CFrame = cf
	p.Parent = folder
	return p
end
Fx.Part = part

local UP = CFrame.Angles(0, 0, math.rad(90))            -- stands a cylinder up
local function disc(pos, radius, height, colour, t, material)
	return part(Vector3.new(height, radius * 2, radius * 2), CFrame.new(pos) * UP, colour, material, t, Enum.PartType.Cylinder)
end

local function tween(p, seconds, goal, style, direction)
	local tw = TweenService:Create(p, TweenInfo.new(seconds, style or Enum.EasingStyle.Quad, direction or Enum.EasingDirection.Out), goal)
	tw:Play()
	return tw
end

local function fade(p, seconds, goal)
	goal.Transparency = 1
	tween(p, seconds, goal)
	Debris:AddItem(p, seconds + 0.05)
end

-- Puffs and ring pieces live for a second and come by the hundred, so they are lent out and taken back, never destroyed.
local BALL, BLOCK = Enum.PartType.Ball, Enum.PartType.Block
local spare, AWAY = {[BALL] = {}, [BLOCK] = {}}, CFrame.new(0, -600, 0)
local function borrow(size, cf, colour, material, t, shape)
	local p = table.remove(spare[shape])
	if not p then return part(size, cf, colour, material, t, shape) end
	p.Size, p.Color, p.Material, p.Transparency, p.CFrame = size, colour, material, t, cf
	return p
end
local function giveBack(p, shape)
	p.Transparency, p.CFrame = 1, AWAY
	local list = spare[shape]
	list[#list + 1] = p
end

function Fx.Sound(name, volume, pitch, pos, reach)
	local s = Instance.new("Sound")
	s.SoundId, s.Volume, s.PlaybackSpeed = Config.Sounds[name], volume or 0.6, pitch or 1
	if pos then
		local holder = part(Vector3.new(1, 1, 1), CFrame.new(pos), Color3.new(), nil, 1)
		s.RollOffMaxDistance, s.RollOffMinDistance, s.Parent = reach or 500, 40, holder
		Debris:AddItem(holder, 8)
	else
		s.Parent = SoundService
		Debris:AddItem(s, 8)
	end
	s:Play()
end

function Fx.AddShake(amount, pos, reach)
	if pos then amount = amount * math.clamp(1 - (camera.CFrame.Position - pos).Magnitude / (reach or 250), 0, 1) end
	Fx.Shake = math.min(1.6, math.max(Fx.Shake, amount))
end

-- Round toon puffs that swell and fade.
local puffs = 0
function Fx.Puff(pos, count, size, colour, life, spread)
	local far = (camera.CFrame.Position - pos).Magnitude
	if far > 1000 then return end
	count = math.max(1, math.floor(count * Fx.Quality * (far > 350 and 0.6 or 1) + 0.5))
	for _ = 1, math.min(count, math.floor(170 * Fx.Quality) - puffs) do
		local s = size * rng:NextNumber(0.6, 1.2)
		local a, d = rng:NextNumber(0, 6.283), (spread or size) * rng:NextNumber(0.1, 1)
		local p = borrow(Vector3.new(s, s, s) * 0.35, CFrame.new(pos + Vector3.new(math.cos(a) * d * 0.4, s * 0.2, math.sin(a) * d * 0.4)), colour:Lerp(Color3.new(1, 1, 1), rng:NextNumber(0, 0.18)), M.SmoothPlastic, 0.25, Enum.PartType.Ball)
		local seconds = life * rng:NextNumber(0.7, 1.1)
		puffs = puffs + 1
		tween(p, seconds, {Transparency = 1, Size = Vector3.new(s, s, s), CFrame = CFrame.new(pos + Vector3.new(math.cos(a) * d, s * 0.5 + rng:NextNumber(0.5, 1.4) * size * 0.5, math.sin(a) * d))})
		task.delay(seconds + 0.05, function()
			puffs = puffs - 1
			giveBack(p, BALL)
		end)
	end
end

-- A danger circle on the ground that fills up while the warning runs.
function Fx.Ring(pos, radius, seconds, colour)
	local rim = {}
	local n = math.clamp(math.floor(radius * 1.2 * Fx.Quality), 12, 30)
	for i = 1, n do
		local a = i / n * 6.283
		local x, z = pos.X + math.cos(a) * radius, pos.Z + math.sin(a) * radius
		local y = math.max(Map.Height(x, z), pos.Y - 6)
		if pos.Y - y > 5 or y - pos.Y > 5 then y = pos.Y end
		rim[i] = borrow(Vector3.new(radius * 6.283 / n * 0.72, 0.5, 0.8), CFrame.new(x, y + 0.5, z) * CFrame.Angles(0, -a + math.pi / 2, 0), colour, M.Neon, 0.05, BLOCK)
	end
	task.delay(seconds, function() for _, p in ipairs(rim) do giveBack(p, BLOCK) end end)
	local fill = disc(pos + Vector3.new(0, 0.6, 0), 0.5, 0.5, colour, 0.55)
	tween(fill, seconds, {Size = Vector3.new(0.5, radius * 2, radius * 2)}, Enum.EasingStyle.Linear)
	Debris:AddItem(fill, seconds)
end

local function explosion(pos, radius)
	local e = Instance.new("Explosion")
	e.BlastPressure, e.BlastRadius, e.DestroyJointRadiusPercent, e.ExplosionType = 0, radius, 0, Enum.ExplosionType.NoCraters
	e.Position, e.Parent = pos, workspace
end

-- ---------------------------------------------------------------- one-shot events from the server
local On = {}
Fx.On = On

function On.Strike(pos, warn)
	Fx.Ring(pos, 12, warn, Color3.fromRGB(255, 225, 70))
	task.wait(warn)
	local from = pos + Vector3.new(rng:NextNumber(-50, 50), 300, rng:NextNumber(-50, 50))
	local n, last = 11, from
	for i = 1, n do
		local u = i / n
		local jag = i == n and Vector3.zero or Vector3.new(rng:NextNumber(-1, 1), 0, rng:NextNumber(-1, 1)) * 17 * (1 - u * 0.5)
		local p = from:Lerp(pos, u) + jag
		local len = (p - last).Magnitude
		for layer = 1, 2 do
			local w = layer == 1 and 1.1 or 3
			local b = part(Vector3.new(w, w, len + 1), CFrame.lookAt((p + last) / 2, p), layer == 1 and Color3.new(1, 1, 1) or Color3.fromRGB(255, 226, 110), M.Neon, layer == 1 and 0 or 0.6)
			fade(b, layer == 1 and 0.34 or 0.24, {})
		end
		last = p
	end
	local glow = part(Vector3.new(4, 4, 4), CFrame.new(pos + Vector3.new(0, 3, 0)), Color3.fromRGB(255, 240, 170), M.Neon, 0.1, Enum.PartType.Ball)
	local light = Instance.new("PointLight")
	light.Range, light.Brightness, light.Color, light.Parent = 60, 8, Color3.fromRGB(255, 240, 180), glow
	fade(glow, 0.4, {Size = Vector3.new(22, 22, 22)})
	local d = (camera.CFrame.Position - pos).Magnitude
	if d < 600 then Sky.Flash(math.clamp(1.2 - d / 600, 0.2, 1)) end
	Fx.AddShake(0.9, pos, 220)
	Fx.Puff(pos, 5, 7, Color3.fromRGB(120, 112, 100), 1.2)
	task.wait(math.min(1, d / 900))
	Fx.Sound("boom", 1, rng:NextNumber(1.25, 1.5), pos, 900)
end

function On.Meteor(pos, radius, seconds)
	Fx.Ring(pos, radius, seconds, Color3.fromRGB(255, 120, 30))
	local from = pos + Vector3.new(rng:NextNumber(-130, 130), 320, rng:NextNumber(-130, 130))
	local rock = part(Vector3.new(8, 8, 8), CFrame.new(from), Color3.fromRGB(255, 110, 40), M.CrackedLava, 0, Enum.PartType.Ball)
	local f = Instance.new("Fire")
	f.Size, f.Heat, f.Parent = 26, 25, rock
	local light = Instance.new("PointLight")
	light.Range, light.Brightness, light.Color, light.Parent = 50, 3, Color3.fromRGB(255, 140, 50), rock
	local a0, a1 = Instance.new("Attachment", rock), Instance.new("Attachment", rock)
	a0.Position, a1.Position = Vector3.new(0, 3.4, 0), Vector3.new(0, -3.4, 0)
	local trail = Instance.new("Trail")
	trail.Attachment0, trail.Attachment1, trail.Lifetime, trail.LightEmission = a0, a1, 0.55, 1
	trail.Color = ColorSequence.new(Color3.fromRGB(255, 230, 140), Color3.fromRGB(255, 70, 20))
	trail.Transparency = NumberSequence.new(0.1, 1)
	trail.Parent = rock
	tween(rock, seconds, {CFrame = CFrame.new(pos) * CFrame.Angles(4, 3, 2)}, Enum.EasingStyle.Quad, Enum.EasingDirection.In)
	task.wait(seconds)
	rock:Destroy()
	explosion(pos, 14)
	Fx.Puff(pos, 7, 11, Color3.fromRGB(96, 78, 66), 1.6, 14)
	for _ = 1, 7 do
		local s = rng:NextNumber(0.8, 2)
		local p = part(Vector3.new(s, s, s), CFrame.new(pos + Vector3.new(0, 2, 0)), Color3.fromRGB(255, 130, 40), M.CrackedLava, 0)
		p.Anchored, p.AssemblyLinearVelocity = false, Vector3.new(rng:NextNumber(-45, 45), rng:NextNumber(30, 65), rng:NextNumber(-45, 45))
		Debris:AddItem(p, 1.6)
	end
	local scorch = disc(pos + Vector3.new(0, 0.15, 0), 10, 0.3, Color3.fromRGB(26, 20, 18), 0.25, M.Slate)
	task.delay(9, fade, scorch, 3, {})
	Fx.AddShake(1.1, pos, 240)
	Fx.Sound("boom", 0.9, rng:NextNumber(0.8, 1.05), pos, 700)
end

function On.Danger(pos, radius, seconds) Fx.Ring(pos, radius, seconds, Color3.fromRGB(255, 60, 50)) end

function On.Fissure(pos, radius, seconds)
	Fx.Ring(pos, radius, seconds, Color3.fromRGB(190, 80, 255))
	task.wait(seconds)
	local turn = rng:NextNumber(0, 6.28)
	for i = -2, 2 do
		local p = part(Vector3.new(rng:NextNumber(1.2, 2.6), 0.5, radius * 0.55), CFrame.new(pos) * CFrame.Angles(0, turn + i * 0.12, 0) * CFrame.new((i % 2) * 0.8, 0.2, i * radius * 0.42), Color3.fromRGB(28, 14, 34), M.Basalt, 0)
		task.delay(7, fade, p, 2, {})
		local glow = part(Vector3.new(0.5, 0.6, radius * 0.5), p.CFrame, Color3.fromRGB(200, 90, 255), M.Neon, 0.1)
		fade(glow, 2.5, {})
	end
	Fx.Puff(pos, 4, 7, Color3.fromRGB(150, 130, 110), 1.2, radius)
	Fx.AddShake(0.7, pos, 120)
	Fx.Sound("boom", 0.55, 0.7, pos, 300)
end

function On.Dust(pos, size)
	Fx.Puff(Vector3.new(pos.X, Map.Height(pos.X, pos.Z) + 2, pos.Z), 9, math.clamp(size, 6, 16), Color3.fromRGB(176, 160, 136), 2.2, size)
	Fx.AddShake(0.8, pos, 220)
	Fx.Sound("boom", 0.8, 0.6, pos, 500)
end

function On.Steam(pos) Fx.Puff(pos, 6, 10, Color3.fromRGB(225, 232, 238), 2.4, 8) end
function On.Whiteout(seconds) Sky.Whiteout = seconds end

function On.TornadoWarn(pos, seconds)
	for i = 0, 2 do task.delay(i * seconds / 3, Fx.Ring, pos, 18 + i * 12, seconds / 3, Color3.fromRGB(40, 235, 215)) end
	Fx.Sound("fall", 0.8, 0.5)
end

function On.Rage()
	Fx.AddShake(1.4)
	for i = 0, 2 do
		task.delay(i * 0.55, function()
			Giant.Stomp()
			Fx.Sound("boom", 1, 0.45)
			Fx.AddShake(1.2)
			Fx.Puff(Vector3.new(0, 16, 0), 8, 22, Color3.fromRGB(170, 120, 190), 1.8, 62)
		end)
	end
end

-- ---------------------------------------------------------------- potions: ring, flight, splash
local views = {}

local function ballBottle(colour)
	local glass = part(Vector3.new(15, 15, 15), CFrame.new(0, -500, 0), colour, M.Glass, 0.2, Enum.PartType.Ball)
	local liquid = part(Vector3.new(12.5, 12.5, 12.5), CFrame.new(0, -500, 0), colour, M.Neon, 0.15, Enum.PartType.Ball)
	local neck = part(Vector3.new(8, 5, 5), CFrame.new(0, -500, 0), colour, M.Glass, 0.2, Enum.PartType.Cylinder)
	local a0, a1 = Instance.new("Attachment", glass), Instance.new("Attachment", glass)
	a0.Position, a1.Position = Vector3.new(0, 5, 0), Vector3.new(0, -5, 0)
	local trail = Instance.new("Trail")
	trail.Attachment0, trail.Attachment1, trail.Lifetime, trail.LightEmission = a0, a1, 0.6, 0.8
	trail.Color, trail.Transparency, trail.Parent = ColorSequence.new(colour), NumberSequence.new(0.2, 1), glass
	local light = Instance.new("PointLight")
	light.Color, light.Range, light.Brightness, light.Parent = colour, 60, 4, glass
	return {glass = glass, liquid = liquid, neck = neck}
end

local function splash(kind, pos, colour)
	local ring = disc(pos + Vector3.new(0, 1, 0), 4, 1.5, colour, 0.2)
	fade(ring, 0.7, {Size = Vector3.new(0.4, 90, 90)})
	Fx.Puff(pos, 10, 13, colour, 1.7, 22)
	for _ = 1, 12 do
		local s = rng:NextNumber(0.8, 2)
		local p = part(Vector3.new(s, s, s * 0.4), CFrame.new(pos + Vector3.new(0, 3, 0)), colour, M.Glass, 0.2)
		p.Anchored, p.AssemblyLinearVelocity = false, Vector3.new(rng:NextNumber(-55, 55), rng:NextNumber(35, 80), rng:NextNumber(-55, 55))
		Debris:AddItem(p, 1.8)
	end
	Fx.AddShake(1.2, pos, 420)
	Fx.Sound("boom", 1, 0.75, pos, 1200)
	if kind == "Blue" then Fx.Sound("water", 1, 0.6) end
	if kind == "Purple" then Fx.Sound("boom", 1, 0.35) end
end

local function view(node)
	local v = views[node]
	if v then return v end
	local kind = node:GetAttribute("Type")
	local colour = Config.Potions[kind].color
	v = {kind = kind, colour = colour}
	v.pillar = disc(Vector3.new(0, -500, 0), 1.2, 160, colour, 0.75)
	v.spot = disc(Vector3.new(0, -500, 0), 12, 0.8, colour, 0.6)
	views[node] = v
	return v
end

function Fx.StepPotions(now)
	local telling, tellAmount
	for node, v in pairs(views) do
		if node.Parent == nil then
			for _, p in ipairs({v.pillar, v.spot}) do p:Destroy() end
			if v.bottle then for _, p in pairs(v.bottle) do p:Destroy() end end
			views[node] = nil
		end
	end
	for _, node in ipairs(state.Potions:GetChildren()) do
		local target, release, land = node:GetAttribute("Target"), node:GetAttribute("ReleaseAt"), node:GetAttribute("LandAt")
		if target and release and land then
			local v = view(node)
			if now < land then
				local y = math.max(target.Y, state:GetAttribute("Water") or 0)
				local pulse = 1 + 0.12 * math.sin(now * 9)
				v.pillar.CFrame = CFrame.new(target.X, y + 80, target.Z) * UP
				v.spot.CFrame = CFrame.new(target.X, y + 0.7, target.Z) * UP
				v.spot.Size = Vector3.new(0.8, 24 * pulse, 24 * pulse)
			end
			if now < release then
				telling, tellAmount = node, 1 - (release - now) / math.max(0.1, release - (node:GetAttribute("StartAt") or release - 3))
			elseif now < land then
				if not v.bottle then
					v.bottle = ballBottle(v.colour)
					v.from = Giant.BottlePosition()
					Giant.Throw()
					Giant.Hold(false)
					Fx.Sound("fall", 0.5, 0.9, v.from, 900)
				end
				local u = math.clamp((now - release) / (land - release), 0, 1)
				local p = v.from:Lerp(target, u) + Vector3.new(0, Config.ARC * 4 * u * (1 - u) * 0.6, 0)
				local spin = CFrame.new(p) * CFrame.Angles(now * 7, now * 2, 0)
				v.bottle.glass.CFrame, v.bottle.liquid.CFrame, v.bottle.neck.CFrame = spin, spin, spin * CFrame.new(0, 9, 0) * UP
			elseif not v.done then
				v.done = true
				if v.bottle then for _, p in pairs(v.bottle) do p:Destroy() end v.bottle = nil end
				v.pillar.Transparency, v.spot.Transparency = 1, 1
				if now < land + 1.5 then splash(v.kind, target, v.colour) end
			end
		end
	end
	return telling, tellAmount
end

-- ---------------------------------------------------------------- water, acid, ice, tornado
local flood, floodSkin, acid, acidSkin, ice
local tornado = {parts = {}, info = {}, cfs = {}, pos = nil, power = 0}
local shown = {water = 0, acid = -30}

function Fx.Init(stateFolder, giant, sky)
	state, Giant, Sky = stateFolder, giant, sky
	local far = CFrame.new(0, -600, 0)
	flood = part(Vector3.new(2048, 2, 2048), far, Color3.fromRGB(26, 96, 140), M.SmoothPlastic, 0.28)
	flood.Reflectance = 0.12
	floodSkin = part(Vector3.new(2048, 0.2, 2048), far, Color3.fromRGB(150, 215, 235), M.Foil, 0.82)
	acid = disc(Vector3.new(0, -600, 0), 10, 1.5, Color3.fromRGB(110, 205, 40), 0.42, M.SmoothPlastic)
	acidSkin = disc(Vector3.new(0, -600, 0), 10, 0.4, Color3.fromRGB(190, 255, 90), 0.72, M.Neon)
	ice = part(Vector3.new(2048, 1, 2048), far, Color3.fromRGB(190, 225, 245), M.Ice, 0.12)
	ice.CustomPhysicalProperties = PhysicalProperties.new(0.9, 0.02, 0.1)
	for i = 1, 84 do
		local layer = (i - 1) % 14
		local u = layer / 13
		local s = 7 + 22 * u + rng:NextNumber(-2, 2)
		local g = rng:NextNumber(0.62, 0.86)
		local p = part(Vector3.new(s, s, s), far, Color3.new(g, g * 0.97, g * 0.92), M.SmoothPlastic, 1, Enum.PartType.Ball)
		tornado.parts[i], tornado.cfs[i] = p, far
		tornado.info[i] = {u = u, r = 5 + 34 * u ^ 1.7, a = i / 84 * 6.283 * 6.3, speed = 7.5 - 3.8 * u, bob = rng:NextNumber(0, 6)}
	end
	for i = 85, 112 do
		local p = part(Vector3.new(rng:NextNumber(1, 3), 0.6, rng:NextNumber(2, 6)), far, Color3.fromRGB(110, 80, 52), M.WoodPlanks, 1)
		tornado.parts[i], tornado.cfs[i] = p, far
		tornado.info[i] = {debris = true, u = rng:NextNumber(0.05, 0.75), r = rng:NextNumber(18, 34), a = rng:NextNumber(0, 6.28), speed = rng:NextNumber(3, 6), bob = rng:NextNumber(0, 6)}
	end
end

function Fx.WaterLevel() return shown.water end
function Fx.AcidLevel() return shown.acid end
function Fx.TornadoPos() return tornado.power > 0.3 and tornado.pos or nil end

-- Watches the frame rate. Below 40 a second there are fewer puffs, drops and glows; they come back when there is room again.
local mean, waited, calm, patience, warmup = 1 / 60, 0, 0, 20, 12
function Fx.StepQuality(dt)
	warmup = warmup - dt
	if warmup > 0 then return end
	mean = mean + (dt - mean) * math.min(1, dt * 1.5)
	waited = waited + dt
	if waited < 2.5 then return end
	calm = mean < 1 / 54 and calm + waited or 0
	waited = 0
	if mean > 1 / 40 and Fx.Quality > 0.3 then
		Fx.Quality = math.max(0.3, Fx.Quality - 0.25)
	elseif calm > patience and Fx.Quality < 1 then
		Fx.Quality, calm, patience = math.min(1, Fx.Quality + 0.25), 0, math.min(240, patience * 2)      -- no flickering between two levels
	end
end

local function smooth(a, b, rate, dt) return a + (b - a) * (1 - math.exp(-rate * dt)) end

-- Hexed hiding places: a circle fills up while the warning runs, then a purple column stands there and smokes.
local HEX, hexes = Color3.fromRGB(190, 50, 230), {}
local function stepHexes(dt, now)
	for node, h in pairs(hexes) do
		if node.Parent == nil then
			fade(h.column, 1, {Size = Vector3.new(130, 4, 4)})
			h.floor:Destroy()
			hexes[node] = nil
		end
	end
	for _, node in ipairs(state.Hexes:GetChildren()) do
		local live = node:GetAttribute("StartAt") and node:GetAttribute("LiveAt")
		local pos = node:GetAttribute("Pos")
		if live and pos then
			local h = hexes[node]
			if not h then
				local ground = Map.Ground(pos.X, pos.Z)
				h = {ground = ground, pos = pos}
				h.column = disc(ground + Vector3.new(0, 55, 0), 28, 130, HEX, 0.93)
				h.floor = disc(pos + Vector3.new(0, 0.5, 0), 28, 0.6, Color3.fromRGB(105, 30, 150), 1, M.SmoothPlastic)
				hexes[node] = h
				if live > now then
					Fx.Ring(ground, 28, live - now, HEX)
					Fx.Sound("fall", 0.5, 0.6, pos, 260)
				end
			end
			local on = now >= live
			if on and not h.on then
				h.on = true
				Fx.Puff(h.ground + Vector3.new(0, 4, 0), 14, 12, HEX, 1.4, 28)
				Fx.Sound("boom", 0.5, 1.5, pos, 320)
			end
			h.column.Transparency = on and 0.78 + math.sin(now * 3) * 0.04 or 0.93 - 0.06 * (math.sin(now * 8) + 1)
			h.floor.Transparency = on and 0.4 + math.sin(now * 3) * 0.08 or 0.85 + math.sin(now * 8) * 0.1
			if on and rng:NextNumber() < dt * 7 then
				local a, d = rng:NextNumber(0, 6.283), rng:NextNumber(4, 26)
				local base = rng:NextNumber() < 0.5 and pos or h.ground
				Fx.Puff(base + Vector3.new(math.cos(a) * d, 1, math.sin(a) * d), 1, rng:NextNumber(4, 8), HEX, 1.5)
			end
		end
	end
end

function Fx.StepWorld(dt, now)
	stepHexes(dt, now)
	local water = state:GetAttribute("Water") or 0
	shown.water = smooth(shown.water, water, 8, dt)
	if shown.water > 0.08 then
		local y = shown.water + math.sin(now * 1.1) * 0.12
		local turn = CFrame.new(math.sin(now * 0.13) * 14, y, math.cos(now * 0.11) * 14)
		flood.CFrame, floodSkin.CFrame = CFrame.new(0, y - 1, 0), turn * CFrame.Angles(0, now * 0.004, 0)
		floodSkin.Transparency = 0.82 + math.sin(now * 1.7) * 0.05
	elseif flood.Position.Y > -500 then
		flood.CFrame, floodSkin.CFrame = CFrame.new(0, -600, 0), CFrame.new(0, -600, 0)
	end

	local level, radius = state:GetAttribute("Acid") or -30, state:GetAttribute("AcidRadius") or 0
	shown.acid = level < -20 and -30 or (shown.acid < -20 and level or smooth(shown.acid, level, 6, dt))
	if shown.acid > -20 then
		local c = state:GetAttribute("AcidCentre") or Vector3.zero
		local r = math.clamp(radius, 2, 1020)
		acid.Size, acidSkin.Size = Vector3.new(1.5, r * 2, r * 2), Vector3.new(0.3, r * 1.98, r * 1.98)
		acid.CFrame = CFrame.new(c.X, shown.acid - 0.75, c.Z) * UP
		acidSkin.CFrame = CFrame.new(c.X, shown.acid + math.sin(now * 1.5) * 0.25, c.Z) * UP
		if rng:NextNumber() < dt * 9 then
			local p = camera.CFrame.Position + Vector3.new(rng:NextNumber(-70, 70), 0, rng:NextNumber(-70, 70))
			if Map.Flat(p, c) < r and Map.Height(p.X, p.Z) < shown.acid then
				Fx.Puff(Vector3.new(p.X, shown.acid, p.Z), 1, rng:NextNumber(3, 7), Color3.fromRGB(150, 225, 60), 1.6)
			end
		end
	elseif acid.Position.Y > -500 then
		-- Parked flat and small: a disc on its side would stand up out of the ground like a wall.
		acid.Size, acidSkin.Size = Vector3.new(1, 2, 2), Vector3.new(1, 2, 2)
		acid.CFrame, acidSkin.CFrame = CFrame.new(0, -600, 0) * UP, CFrame.new(0, -600, 0) * UP
	end

	-- Ponds and the sea freeze in snow and blizzards (never while a flood is up).
	local w = Config.Weather[state:GetAttribute("Weather")]
	local frozen = water < 0.5 and (state:GetAttribute("Blizzard") or (w and w.frozen)) or false
	if frozen ~= ice.CanCollide then
		ice.CanCollide = frozen
		ice.CFrame = frozen and CFrame.new(0, -0.25, 0) or CFrame.new(0, -600, 0)
	end

	local at = state:GetAttribute("Tornado")
	tornado.power = math.clamp(tornado.power + (at and dt / 1.6 or -dt / 1.2), 0, 1)
	if at then tornado.pos = tornado.pos and tornado.power > 0.02 and tornado.pos:Lerp(at, 1 - math.exp(-7 * dt)) or at end
	if tornado.power > 0 and tornado.pos then
		local k, base = tornado.power, tornado.pos
		for i, e in ipairs(tornado.info) do
			local a = e.a + now * e.speed
			local y = e.u * 140 * k
			local sway = Vector3.new(math.sin(now * 1.3 + e.u * 3), 0, math.cos(now * 1.1 + e.u * 2.4)) * e.u * 16
			local r = e.r * (0.5 + 0.5 * k) * (1 + 0.1 * math.sin(now * 3 + e.bob))
			tornado.cfs[i] = CFrame.new(base + sway + Vector3.new(math.cos(a) * r, y + 3, math.sin(a) * r)) * (e.debris and CFrame.Angles(now * 4 + e.bob, now * 3, 0) or CFrame.new())
			tornado.parts[i].Transparency = 1 - k * (e.debris and 1 or 0.86)
		end
		workspace:BulkMoveTo(tornado.parts, tornado.cfs, Enum.BulkMoveMode.FireCFrameChanged)
		Fx.AddShake(0.5 * k, base, 170)
		if rng:NextNumber() < dt * 10 then Fx.Puff(base, 1, 12, Color3.fromRGB(190, 172, 144), 1.1, 26) end
	elseif tornado.pos then
		for i in ipairs(tornado.cfs) do tornado.cfs[i] = CFrame.new(0, -600, 0) end
		workspace:BulkMoveTo(tornado.parts, tornado.cfs, Enum.BulkMoveMode.FireCFrameChanged)
		tornado.pos = nil
	end

	local quake = state:GetAttribute("Quake")
	if quake and quake ~= "" then Fx.Shake = math.max(Fx.Shake, Map.RegionAt(camera.CFrame.Position) == quake and 0.75 or 0.28) end
	Fx.Shake = math.max(0, Fx.Shake - dt * 1.7)
end

return Fx
