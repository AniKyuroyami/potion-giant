-- What the eight potions do. The server decides who gets hurt and what breaks; clients only draw (see client/Effects).
-- Each disaster: Start[type](impact, intensity) -> {step = function(dt, age), stop = function()}
local Debris = game:GetService("Debris")
local Collection = game:GetService("CollectionService")
local Shared = game:GetService("ReplicatedStorage").Shared
local Config = require(Shared.Config)
local Map = require(Shared.Map)
local Weather = require(script.Parent.Weather)

local D = {}
local S = 3
local rng = Random.new()
local state, fx, api            -- api: {Targets = fn -> list of {player, root, humanoid, head, feet, perks}, Hurt = fn(t, amount, kind)}
local running = {}              -- [type] = the running disaster
local burning = {}              -- [model] = {ends, level, info}
local patches = {}              -- burning ground: {pos, radius, ends, part}
local info = {}                 -- [model] = {pos, radius, top, tags}
local floodMul = 1

function D.Init(stateFolder, fxEvent, callbacks) state, fx, api = stateFolder, fxEvent, callbacks end
function D.Broken(model) return info[model] == nil or info[model].gone or info[model].burnt or false end
function D.IsRunning(kind) return running[kind] ~= nil end
D.Water, D.Acid, D.AcidRadius = 0, -30, 0

-- ---------------------------------------------------------------- the island's objects
function D.Scan(island)
	info, burning = {}, {}
	for _, p in ipairs(patches) do p.part:Destroy() end
	patches = {}
	for _, region in ipairs(island:GetChildren()) do
		for _, model in ipairs(region:GetChildren()) do
			if model:IsA("Model") then
				local cf, size = model:GetBoundingBox()
				info[model] = {pos = cf.Position, radius = math.min(size.X, size.Z) / 2, top = cf.Position.Y + size.Y / 2, region = region.Name,
					burn = model:HasTag("Burnable"), fall = model:HasTag("Collapsible"), tall = model:HasTag("Tall"), tree = model:HasTag("Tree"), boulder = model:HasTag("Boulder")}
			end
		end
	end
	-- Braziers keep burning all the time.
	for _, part in ipairs(island:GetDescendants()) do
		if part.Name == "Coals" and not part:FindFirstChildOfClass("Fire") then
			local f = Instance.new("Fire")
			f.Size, f.Heat, f.Parent = 7, 9, part
			local l = Instance.new("PointLight")
			l.Color, l.Range, l.Brightness, l.Parent = Color3.fromRGB(255, 150, 60), 36, 1.6, part
		end
	end
end

-- Falling pieces hit the ground and people, not each other: a collapsing street stays cheap.
pcall(function()
	local Physics = game:GetService("PhysicsService")
	Physics:RegisterCollisionGroup("Rubble")
	Physics:CollisionGroupSetCollidable("Rubble", "Rubble", false)
end)

local roofParams = RaycastParams.new()
roofParams.FilterType = Enum.RaycastFilterType.Include
-- Something solid overhead? Also tells whether it is stone (trees never count as a roof).
function D.Roof(position)
	local island = workspace:FindFirstChild("Island")
	if not island then return false end
	roofParams.FilterDescendantsInstances = {island}
	roofParams.RespectCanCollide = true
	local hit = workspace:Raycast(position, Vector3.new(0, 24, 0), roofParams)
	if not hit then return false end
	local model = hit.Instance:FindFirstAncestorOfClass("Model")
	return not (model and info[model] and info[model].tree)
end

local function near(list, p, r)
	for _, b in ipairs(list) do if Map.Flat(b.pos, p) < r then return true end end
	return false
end

-- ---------------------------------------------------------------- breaking things
local function dust(pos, size) fx:FireAllClients("Dust", pos, size) end

function D.Collapse(model, push)
	local i = info[model]
	if not i or i.gone then return end
	i.gone = true
	burning[model] = nil
	dust(i.pos, i.radius + 4)
	local pieces = {}
	for _, part in ipairs(model:GetDescendants()) do if part:IsA("BasePart") then pieces[#pieces + 1] = part end end
	table.sort(pieces, function(a, b) return a.Size.Magnitude > b.Size.Magnitude end)
	for n, part in ipairs(pieces) do
		-- Small trim just disappears; the biggest pieces tumble and sink away.
		if part.Size.Magnitude < 7 or n > 16 then
			part:Destroy()
		else
			part.CanCollide, part.CastShadow, part.CollisionGroup = true, false, "Rubble"
			part.Anchored = false
			local out = part.Position - i.pos
			part.AssemblyLinearVelocity = Vector3.new(out.X, 0, out.Z) * 0.9 + (push or Vector3.zero) + Vector3.new(0, rng:NextNumber(-4, 8), 0)
			part.AssemblyAngularVelocity = Vector3.new(rng:NextNumber(-2, 2), rng:NextNumber(-2, 2), rng:NextNumber(-2, 2))
			Debris:AddItem(part, rng:NextNumber(4, 7))
		end
	end
	-- Rubble marks the spot for the rest of the run.
	for _ = 1, 4 do
		local a, d = rng:NextNumber(0, 6.28), rng:NextNumber(0, i.radius)
		local rock = Instance.new("Part")
		rock.Anchored, rock.Material, rock.Color = true, Enum.Material.Rock, Color3.fromRGB(120, 114, 104)
		rock.Size = Vector3.new(rng:NextNumber(3, 7), rng:NextNumber(1.5, 3.5), rng:NextNumber(3, 6))
		local p = Map.Ground(i.pos.X + math.cos(a) * d, i.pos.Z + math.sin(a) * d)
		rock.CFrame = CFrame.new(p) * CFrame.Angles(rng:NextNumber(-0.5, 0.5), rng:NextNumber(0, 6), rng:NextNumber(-0.5, 0.5))
		rock.Parent = model
	end
end

local function char(model)
	local i = info[model]
	if not i or i.gone then return end
	i.burnt = true
	for _, part in ipairs(model:GetDescendants()) do
		if part:IsA("BasePart") then
			if part.Name == "Leaf" or (part.Material == Enum.Material.Neon) then
				part:Destroy()
			else
				part.Color = part.Color:Lerp(Color3.fromRGB(24, 20, 18), 0.82)
				if part.Material ~= Enum.Material.Brick and part.Material ~= Enum.Material.Cobblestone then part.Material = Enum.Material.Wood end
			end
		end
	end
end

local function flamePart(pos, size, life, plain)       -- plain: no light and smoke of its own
	local p = Instance.new("Part")
	p.Name, p.Anchored, p.CanCollide, p.CanQuery, p.CanTouch, p.Transparency = "Flames", true, false, false, false, 1
	p.Size, p.Position = Vector3.new(1, 1, 1), pos
	local f = Instance.new("Fire")
	f.Size, f.Heat, f.Parent = math.clamp(size, 4, 30), 18, p
	f.Color, f.SecondaryColor = Color3.fromRGB(255, 140, 40), Color3.fromRGB(190, 40, 20)
	if not plain then
		local s = Instance.new("Smoke")
		s.Size, s.Opacity, s.RiseVelocity, s.Color, s.Parent = math.clamp(size * 0.5, 2, 12), 0.22, 9, Color3.fromRGB(50, 46, 44), p
		local l = Instance.new("PointLight")
		l.Color, l.Range, l.Brightness, l.Parent = Color3.fromRGB(255, 130, 50), 36, 1.8, p
	end
	p.Parent = workspace
	Debris:AddItem(p, life)
	return p
end

function D.Ignite(model, level)
	local i = info[model]
	if not i or not i.burn or i.burnt or i.gone or burning[model] or running.White then return false end
	if i.pos.Y < D.Water then return false end
	local count = 0
	for _ in pairs(burning) do count = count + 1 end
	if count >= 45 then return false end
	local life = 12 * Weather.Rules().burn
	local b = {ends = os.clock() + life, level = level or 1, flames = {}}
	local ground = Map.Height(i.pos.X, i.pos.Z)
	if i.tree then
		b.flames[1] = flamePart(Vector3.new(i.pos.X, ground + 5, i.pos.Z), 16, life)
		b.flames[2] = flamePart(Vector3.new(i.pos.X, math.min(i.top - 5, ground + 18), i.pos.Z), 20, life, true)
	else
		for _, o in ipairs({{-0.5, -0.5}, {0.5, 0.5}, {0, 0}}) do
			b.flames[#b.flames + 1] = flamePart(Vector3.new(i.pos.X + o[1] * i.radius, (o[1] == 0) and i.top - 7 or ground + 5, i.pos.Z + o[2] * i.radius), 22, life, o[1] ~= 0)
		end
	end
	burning[model] = b
	return true
end

local function douse(model)
	local b = burning[model]
	if not b then return end
	for _, f in ipairs(b.flames) do f:Destroy() end
	burning[model] = nil
	fx:FireAllClients("Steam", info[model].pos)
end

function D.IgniteAround(pos, reach, level, limit)
	local n = 0
	for model, i in pairs(info) do
		if i.burn and Map.Flat(i.pos, pos) < reach + i.radius * 0.5 and D.Ignite(model, level) then
			n = n + 1
			if limit and n >= limit then break end
		end
	end
	return n
end

local function groundFire(pos, radius, seconds)
	local part = flamePart(pos + Vector3.new(0, 1, 0), radius * 1.3, seconds)
	patches[#patches + 1] = {pos = pos, radius = radius, ends = os.clock() + seconds, part = part}
end

-- Standing close to any fire or brazier?
function D.NearFire(p, reach)
	for model in pairs(burning) do if Map.Flat(info[model].pos, p) < info[model].radius + reach then return true end end
	for _, f in ipairs(patches) do if Map.Flat(f.pos, p) < f.radius + reach then return true end end
	return false
end

function D.NearBrazier(p)
	for _, r in ipairs(Map.Refuges) do
		if r.kind == "Circle" and Map.Flat(r.pos, p) < 24 then return true end
	end
	return false
end

-- Fires go on after their potion is over until they burn out, so this runs all the time.
local fireTick = 0
function D.StepFires(dt, intensity)
	local now = os.clock()
	for model, b in pairs(burning) do
		if now > b.ends then
			burning[model] = nil
			char(model)
		elseif info[model].pos.Y - 3 < D.Water then
			douse(model)
		end
	end
	for n = #patches, 1, -1 do
		if now > patches[n].ends or patches[n].pos.Y < D.Water then
			patches[n].part:Destroy()
			table.remove(patches, n)
		end
	end
	fireTick = fireTick + dt
	if fireTick < 0.25 then return end
	local step = fireTick
	fireTick = 0
	if next(burning) == nil and #patches == 0 then return end
	for _, t in ipairs(api.Targets()) do
		local p, hot = t.feet, false
		for model in pairs(burning) do
			local i = info[model]
			if Map.Flat(i.pos, p) < i.radius + 7 and p.Y < i.top then hot = true break end
		end
		if not hot then for _, f in ipairs(patches) do if Map.Flat(f.pos, p) < f.radius + 2 and p.Y - f.pos.Y < 14 then hot = true break end end end
		if hot then api.Hurt(t, 15 * intensity * step, "Red") end
	end
end

function D.HasFires() return next(burning) ~= nil end

-- ---------------------------------------------------------------- the disasters
local Start = {}

function Start.Red(impact, k)
	local n = D.IgniteAround(impact, 36, k, 9)
	if n == 0 then n = D.IgniteAround(impact, 90, k, 2) end
	groundFire(impact, n == 0 and 24 or 11, n == 0 and 12 or 6)
	local timer = 0
	return {
		step = function(dt)
			timer = timer + dt
			if timer < 2 * Weather.Rules().spread then return end
			timer = 0
			local sources = {}
			for model in pairs(burning) do sources[#sources + 1] = model end
			for _, model in ipairs(sources) do D.IgniteAround(info[model].pos, 24, k, math.floor(1 + k)) end
		end,
	}
end

function Start.Blue(_, k)
	local x, level, pub = 0, 0, 1
	floodMul = Weather.Rules().flood
	return {
		step = function(dt, age)
			local mul = floodMul * (running.Purple and 2 or 1)
			if age < 30 then
				x = math.min(1, x + dt / 20 * mul)
				level = Map.FLOOD_TOP * x * x * (3 - 2 * x)
			else
				local d = math.clamp((age - 30) / 10, 0, 1)
				level = Map.FLOOD_TOP * x * x * (3 - 2 * x) * (1 - d * d * (3 - 2 * d))
			end
			D.Water = level
			pub = pub + dt
			if pub > 0.07 then
				pub = 0
				state:SetAttribute("Water", level)
			end
			if running.Green then
				for _, t in ipairs(api.Targets()) do
					if t.feet.Y + 1 < level then api.Hurt(t, 6 * k * dt, "Green") end
				end
			end
		end,
		stop = function()
			D.Water = 0
			state:SetAttribute("Water", 0)
		end,
	}
end

-- ---- lightning: one second of warning, then the bolt
function D.Strike(pos, k)
	fx:FireAllClients("Strike", pos, 1)
	task.delay(1, function()
		local wet = D.Water > pos.Y + 1 or (pos.Y < 0.5 and Map.Height(pos.X, pos.Z) < 0)
		for _, t in ipairs(api.Targets()) do
			local d = Map.Flat(t.feet, pos)
			if d < 12 and t.feet.Y < pos.Y + 30 and not D.Roof(t.head.Position) then
				api.Hurt(t, 60 * k, "Yellow")
			elseif wet and d < 75 and t.feet.Y + 1 < math.max(D.Water, 0) and not t.perks.RubberBoots then
				api.Hurt(t, 30 * k, "Yellow")
			end
		end
		if rng:NextNumber() < 0.35 then D.IgniteAround(pos, 8, k, 1) end
	end)
end

local tallList
local function tallSpots()
	tallList = {}
	for _, i in pairs(info) do if i.tall and not i.gone and not i.burnt then tallList[#tallList + 1] = i end end
	return tallList
end

function Start.Yellow(impact, k)
	D.Strike(impact, k)
	local timer = 0.6
	tallSpots()
	return {
		step = function(dt)
			timer = timer - dt
			if timer > 0 then return end
			timer = math.max(0.28, 1.2 / (k * Weather.Rules().lightning))
			local open = {}
			for _, t in ipairs(api.Targets()) do
				-- The decks are spared while a flood leaves nowhere else to go.
				if not D.Roof(t.head.Position) and not (running.Blue and t.feet.Y > Map.FLOOD_TOP) then open[#open + 1] = t end
			end
			if #open > 0 and rng:NextNumber() < 0.5 then
				local t = open[rng:NextInteger(1, #open)]
				local high = t.head.Position.Y > 36 or near(tallList, t.feet, 14)
				local spread = high and 5 or 26
				local v = t.root.AssemblyLinearVelocity * 0.7
				local x, z = t.feet.X + v.X + rng:NextNumber(-spread, spread), t.feet.Z + v.Z + rng:NextNumber(-spread, spread)
				D.Strike(Vector3.new(x, math.max(Map.Height(x, z), t.feet.Y, D.Water), z), k)
			elseif #tallList > 0 then
				local i = tallList[rng:NextInteger(1, #tallList)]
				D.Strike(Vector3.new(i.pos.X, i.top, i.pos.Z), k)
			end
		end,
	}
end

function Start.Green(impact, k)
	local x0, z0 = impact.X, impact.Z
	state:SetAttribute("AcidCentre", Vector3.new(x0, 0, z0))
	local start, pub = math.min(1, impact.Y), 1
	return {
		step = function(dt, age)
			D.AcidRadius = math.min(1200, 30 + 1170 * (age / 8) ^ 1.5)
			D.Acid = age < 31 and start + (Map.ACID_TOP - start) * math.clamp(age / 25, 0, 1) or Map.ACID_TOP - (Map.ACID_TOP + 5) * (age - 31) / 4
			pub = pub + dt
			if pub > 0.05 then
				pub = 0
				state:SetAttribute("Acid", D.Acid)
				state:SetAttribute("AcidRadius", D.AcidRadius)
			end
			for _, t in ipairs(api.Targets()) do
				local dx, dz = t.feet.X - x0, t.feet.Z - z0
				if t.head.Position.Y < D.Acid and dx * dx + dz * dz < D.AcidRadius * D.AcidRadius then
					api.Hurt(t, 12 * k * dt * (t.perks.GasMask and 0.5 or 1), "Green")
				end
			end
		end,
		stop = function()
			D.Acid, D.AcidRadius = -30, 0
			state:SetAttribute("Acid", -30)
			state:SetAttribute("AcidRadius", 0)
		end,
	}
end

function Start.White(_, k)
	local hadFire = next(burning) ~= nil
	for model in pairs(burning) do douse(model) end
	for _, p in ipairs(patches) do p.ends = 0 end
	if hadFire then fx:FireAllClients("Whiteout", 10) end
	state:SetAttribute("Blizzard", true)
	local chill = {}
	return {
		step = function(dt)
			for _, t in ipairs(api.Targets()) do
				local warm = D.Roof(t.head.Position) or D.NearBrazier(t.feet) or t.feet.Y < Map.POOL - 20
				local cold = chill[t.player] or 0
				if warm then
					cold = math.max(0, cold - dt / 2)
				else
					cold = math.min(1, cold + dt / 6 * Weather.Rules().cold * (t.perks.WarmCoat and 0.5 or 1))
					if cold >= 1 then api.Hurt(t, 10 * k * dt, "White") end
				end
				chill[t.player] = cold
				local shown = math.ceil(cold * 40) / 40
				if t.player:GetAttribute("Cold") ~= shown then t.player:SetAttribute("Cold", shown) end
			end
		end,
		stop = function()
			state:SetAttribute("Blizzard", false)
			for _, p in ipairs(game:GetService("Players"):GetPlayers()) do p:SetAttribute("Cold", 0) end
		end,
	}
end

-- ---- a ring on the ground that hurts when it closes
function D.Burst(pos, radius, warn, damage, kind, effect)
	fx:FireAllClients(effect, pos, radius, warn)
	task.delay(warn, function()
		for _, t in ipairs(api.Targets()) do
			if Map.Flat(t.feet, pos) < radius and t.feet.Y < pos.Y + 24 then api.Hurt(t, damage, kind) end
		end
	end)
end

function Start.Purple(impact, k)
	local region = Map.RegionAt(impact)
	state:SetAttribute("Quake", region)
	local falling, boulders = {}, {}
	for model, i in pairs(info) do
		if i.fall and not i.gone and i.region == region then falling[#falling + 1] = model end
		if i.boulder and not i.gone and i.region == region then boulders[#boulders + 1] = model end
	end
	for n = #falling, 2, -1 do
		local m = rng:NextInteger(1, n)
		falling[n], falling[m] = falling[m], falling[n]
	end
	local built = #falling
	local nextFall, fissure, rolled = 1, 1, false
	return {
		step = function(dt, age)
			nextFall = nextFall - dt
			if nextFall <= 0 and #falling > 0 and age < 17 then
				nextFall = 15 / math.max(1, built) / k
				local model = table.remove(falling)
				local i = info[model]
				D.Burst(Map.Ground(i.pos.X, i.pos.Z), i.radius + 6, 1.2, 50 * k, "Purple", "Danger")
				task.delay(1.2, function() D.Collapse(model) end)
			end
			fissure = fissure - dt
			if fissure <= 0 and age < 18 then
				fissure = (built < 6 and 1.5 or 3.5) / k
				for _, t in ipairs(api.Targets()) do
					if Map.RegionAt(t.feet) == region then
						local aimed = rng:NextNumber() < 0.4
						local a, d = rng:NextNumber(0, 6.28), aimed and 0 or rng:NextNumber(30, 90)
						local v = aimed and t.root.AssemblyLinearVelocity * 1.2 or Vector3.zero
						local x, z = t.feet.X + v.X + math.cos(a) * d, t.feet.Z + v.Z + math.sin(a) * d
						if not D.NearBrazier(Vector3.new(x, 0, z)) then          -- stone circles stay whole
							D.Burst(Map.Ground(x, z), 9, 1.2, 25 * k, "Purple", "Fissure")
						end
					end
				end
			end
			if not rolled and age > 1.5 then
				rolled = true
				for n, model in ipairs(boulders) do
					if n <= 14 then
						task.delay(rng:NextNumber(0, 5), function()
							local i = info[model]
							local main = model:FindFirstChildWhichIsA("BasePart")
							if not main or i.gone then return end
							i.gone = true
							for _, p in ipairs(model:GetChildren()) do
								if p:IsA("BasePart") then
									if p ~= main then
										local w = Instance.new("WeldConstraint")
										w.Part0, w.Part1, w.Parent = main, p, main
									end
									p.Anchored = false
								end
							end
							main.CanTouch = true
							main.AssemblyLinearVelocity = (Vector3.new(i.pos.X, 0, i.pos.Z).Unit * -1) * 34 + Vector3.new(0, 12, 0)     -- downhill, towards the road
							local last = {}
							main.Touched:Connect(function(hit)
								if main.AssemblyLinearVelocity.Magnitude < 12 then return end
								for _, t in ipairs(api.Targets()) do
									if hit:IsDescendantOf(t.player.Character) and os.clock() - (last[t.player] or 0) > 1 then
										last[t.player] = os.clock()
										api.Hurt(t, 30 * k, "Purple")
									end
								end
							end)
						end)
					end
				end
			end
		end,
		stop = function() state:SetAttribute("Quake", "") end,
	}
end

function Start.Orange(impact, k)
	local region = Map.RegionAt(impact)
	local timer, n = 0.7, 0
	local function drop(p)
		local fire = running.Red ~= nil
		local fall = 1.6
		fx:FireAllClients("Meteor", p, 15, fall)
		task.delay(fall, function()
			for _, t in ipairs(api.Targets()) do
				local d = Map.Flat(t.feet, p)
				if d < 15 and t.feet.Y < p.Y + 24 and not D.Roof(t.head.Position) then
					api.Hurt(t, 45 * k * (1 - 0.8 * d / 15), "Orange")
					fx:FireClient(t.player, "Push", (Vector3.new(t.feet.X - p.X, 0.1, t.feet.Z - p.Z).Unit) * 27 + Vector3.new(0, 18, 0))
				end
			end
			if fire or rng:NextNumber() < 0.2 then D.IgniteAround(p, fire and 24 or 9, k, 2) end
		end)
	end
	return {
		step = function(dt, age)
			timer = timer - dt
			if timer > 0 or age > 23 then return end
			timer = 1 / (1.4 * k)
			n = n + 1
			local p
			local targets = api.Targets()
			if n % 3 == 0 and #targets > 0 then
				local t = targets[rng:NextInteger(1, #targets)]
				if Map.RegionAt(t.feet) == region or Map.Flat(t.feet, impact) < 200 then
					local a, d = rng:NextNumber(0, 6.28), n % 9 == 0 and 0 or rng:NextNumber(18, 54)
					local v = d == 0 and t.root.AssemblyLinearVelocity * 1.4 or Vector3.zero
					p = Map.Ground(t.feet.X + v.X + math.cos(a) * d, t.feet.Z + v.Z + math.sin(a) * d)
				end
			end
			p = p or Map.RandomPoint(region, rng, 105, 440, 32)
			drop(Vector3.new(p.X, math.max(p.Y, D.Water), p.Z))
		end,
	}
end

function Start.Teal(impact, k)
	local region = Map.RegionAt(impact)
	local pos = impact
	local heading = rng:NextNumber(0, 360)
	local speed = math.min(21 * math.sqrt(k), k > 2 and 99 or 18)
	local caught = {}
	local pub = 0
	fx:FireAllClients("TornadoWarn", impact, 2.5)
	return {
		step = function(dt, age)
			if age < 2.5 then return end
			-- Steer: wander, towards the nearest player some of the time, and back inside the region at its edges.
			local want = heading + (math.noise(age * 0.4, 7.3) * 260) * dt
			local best, bd
			for _, t in ipairs(api.Targets()) do
				local d = Map.Flat(t.feet, pos)
				if d < 270 and (not bd or d < bd) then best, bd = t, d end
			end
			if best and math.noise(age * 0.25, 2.1) > -0.12 then want = math.deg(math.atan2(best.feet.X - pos.X, best.feet.Z - pos.Z)) end
			local r, off = Map.Radius(pos), Map.Turn(Map.Angle(pos), Map.Centre[region])
			if r < 105 or r > 445 or math.abs(off) > 31 then
				local c = Map.Point(region, 270)
				want = math.deg(math.atan2(c.X - pos.X, c.Z - pos.Z))
			end
			heading = heading + math.clamp(Map.Turn(want, heading), -70 * dt, 70 * dt)
			local a = math.rad(heading)
			local x, z = pos.X + math.sin(a) * speed * dt, pos.Z + math.cos(a) * speed * dt
			pos = Vector3.new(x, math.max(Map.Height(x, z), D.Water), z)
			pub = pub + dt
			if pub > 0.09 then
				pub = 0
				state:SetAttribute("Tornado", pos)
			end
			if age < 4 then return end
			for _, t in ipairs(api.Targets()) do
				if Map.Flat(t.feet, pos) < 18 and t.feet.Y < pos.Y + 135 and not D.Roof(t.head.Position) and os.clock() > (caught[t.player] or 0) then
					caught[t.player] = os.clock() + 2.5
					api.Hurt(t, 35 * k, "Teal")
					fx:FireClient(t.player, "Push", (Vector3.new(t.feet.X - pos.X, 0.01, t.feet.Z - pos.Z).Unit) * 45 + Vector3.new(0, 62, 0))
				end
			end
			for model, i in pairs(info) do
				if not i.gone and (i.tree or i.boulder) and Map.Flat(i.pos, pos) < 17 then
					D.Collapse(model, Vector3.new(rng:NextNumber(-30, 30), 45, rng:NextNumber(-30, 30)))
				end
			end
		end,
		stop = function() state:SetAttribute("Tornado", nil) end,
	}
end

-- ---------------------------------------------------------------- running them
function D.Begin(kind, impact, intensity)
	if running[kind] then D.End(kind) end
	local d = Start[kind](impact, intensity)
	d.age, d.duration = 0, Config.Potions[kind].duration
	running[kind] = d
	return d
end

function D.End(kind)
	local d = running[kind]
	running[kind] = nil
	if d and d.stop then d.stop() end
end

function D.StopAll()
	for kind in pairs(running) do D.End(kind) end
end

function D.Step(dt)
	for kind, d in pairs(running) do
		d.age = d.age + dt
		local ok, err = pcall(d.step, dt, d.age)
		if not ok then warn("[PG] " .. kind .. ": " .. tostring(err)) end
		if d.age >= d.duration then D.End(kind) end
	end
end

-- Storms throw a stray bolt near somebody every 20 seconds.
local stray = 8
function D.StepStorm(dt, intensity)
	if not Weather.Rules().stray then stray = 8 return end
	stray = stray - dt
	if stray > 0 then return end
	stray = 20
	local targets = api.Targets()
	if #targets == 0 then return end
	local t = targets[rng:NextInteger(1, #targets)]
	local a, d = rng:NextNumber(0, 6.28), rng:NextNumber(45, 120)
	D.Strike(Map.Ground(t.feet.X + math.cos(a) * d, t.feet.Z + math.sin(a) * d), intensity)
end

return D
