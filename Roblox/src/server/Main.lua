-- Potion Giant: the run. Countdown -> wave (the giant throws potions) -> calm (bank your coins or push on) -> next wave,
-- until nobody is left. Everybody on the server plays the same waves; coins, levels and perks are personal.
local Players = game:GetService("Players")
local RunService = game:GetService("RunService")
local ServerStorage = game:GetService("ServerStorage")
local Replicated = game:GetService("ReplicatedStorage")
local Shared = Replicated:WaitForChild("Shared")
local Config = require(Shared.Config)
local Map = require(Shared.Map)
local Planner = require(Shared.Planner)
local Camp = require(Shared.Camp)
local Save = require(script.Save)
local Passes = require(script.Passes)
local Weather = require(script.Weather)
local Disasters = require(script.Disasters)
local Ground = require(script.Ground)

local rng = Random.new()
local now = function() return workspace:GetServerTimeNow() end

-- ---------------------------------------------------------------- what clients see
local state = Instance.new("Folder")
state.Name = "State"
for k, v in pairs({Phase = "Loading", PhaseEnds = 0, Wave = 0, Water = 0, Acid = -30, AcidRadius = 0, Blizzard = false, Quake = "", AcidCentre = Vector3.zero}) do state:SetAttribute(k, v) end
local hexFolder = Instance.new("Folder")
hexFolder.Name, hexFolder.Parent = "Hexes", state
local potionsFolder = Instance.new("Folder")
potionsFolder.Name, potionsFolder.Parent = "Potions", state
local fx = Instance.new("RemoteEvent")
fx.Name, fx.Parent = "Fx", Replicated
local action = Instance.new("RemoteEvent")
action.Name, action.Parent = "Action", Replicated
state.Parent = Replicated

Players.CharacterAutoLoads = false

-- ---------------------------------------------------------------- players
local sessions = {}      -- [player] = session
local phase, wave, intensity = "Loading", 0, 1
local live = {}          -- living players in the run, rebuilt every frame

local function setPhase(name, seconds)
	phase = name
	state:SetAttribute("PhaseEnds", now() + (seconds or 0))
	state:SetAttribute("Wave", wave)
	state:SetAttribute("Phase", name)
end

local function publish(player)
	local s, d = sessions[player], Save.Get(player)
	if not s or not d then return end
	player:SetAttribute("Coins", d.coins)
	player:SetAttribute("XP", d.xp)
	player:SetAttribute("Level", Config.Level(d.xp))
	player:SetAttribute("Best", d.best)
	player:SetAttribute("Survived", d.survived)
	player:SetAttribute("Owned", table.concat(d.owned, ","))
	player:SetAttribute("Equipped", table.concat(d.equipped, ","))
	player:SetAttribute("Trails", table.concat(d.trails, ","))
	player:SetAttribute("Trail", d.trail)
	player:SetAttribute("Passes", Passes.List(player))
	player:SetAttribute("Unbanked", s.unbanked)
	player:SetAttribute("Mult", s.mult)
	player:SetAttribute("Alive", s.alive)
	player:SetAttribute("Taught", d.taught)
	local stats = player:FindFirstChild("leaderstats")
	if stats then
		stats.Coins.Value = d.coins
		stats["Best wave"].Value = d.best
	end
end

local forgetCamper = function() end

local function refreshLive()
	live = {}
	for player, s in pairs(sessions) do
		local c = player.Character
		if s.alive and c and c.Parent then
			local root, hum, head = c:FindFirstChild("HumanoidRootPart"), c:FindFirstChildOfClass("Humanoid"), c:FindFirstChild("Head")
			if root and hum and head and hum.Health > 0 then
				live[#live + 1] = {player = player, session = s, root = root, humanoid = hum, head = head, perks = s.perks,
					feet = root.Position - Vector3.new(0, hum.HipHeight + root.Size.Y / 2, 0)}
			end
		end
	end
	return live
end

-- The first lesson (see client/Coach). A beginner cannot die until he has seen one wave through, and a server with nobody
-- but beginners in it waits for them. s.lesson and s.controls are the os.clock() at which that ends.
local function endLesson(player)
	local s, d = sessions[player], Save.Get(player)
	if not s or not d then return end
	s.lesson, s.controls, d.taught = nil, nil, true
	player:SetAttribute("Lesson", false)
	publish(player)
end

local function onlyBeginners(field)
	for _, t in ipairs(live) do if (t.session[field] or 0) < os.clock() then return false end end
	return #live > 0
end

local function say(list, who)
	local line = list[rng:NextInteger(1, #list)]
	if who then fx:FireClient(who, "Say", line) else fx:FireAllClients("Say", line) end
end

local function hurt(t, amount, kind)
	local s = t.session
	if not s.alive or s.god or os.clock() < s.safeUntil or t.humanoid.Health <= 0 then return end
	s.lastHit, s.unhurt = kind, false
	if s.lesson then amount = math.min(amount, t.humanoid.Health - Config.LESSON_HP) end
	if amount <= 0 then return end
	if t.humanoid.Health - amount <= 0.5 then
		if s.perks.SecondWind and not s.windUsed then
			s.windUsed, s.safeUntil = true, os.clock() + 3
			t.humanoid.Health = 30
			fx:FireClient(t.player, "Toast", "SECOND WIND!", Color3.fromRGB(120, 255, 170))
			return
		end
		t.humanoid.Health = 0
	else
		t.humanoid.Health = t.humanoid.Health - amount
	end
	if amount >= 8 then fx:FireClient(t.player, "Hurt", amount, kind) end
end

Disasters.Init(state, fx, {Targets = function() return live end, Hurt = hurt})

local function died(player)
	local s, d = sessions[player], Save.Get(player)
	if not s or not s.alive then return end
	s.alive, s.ready = false, false         -- he has to ask for the next run himself: no earning while away
	if s.lesson then endLesson(player) end
	local kept = math.floor(s.unbanked / 2)
	local lost = s.unbanked - kept
	if d then
		d.coins = d.coins + kept
		d.runs = d.runs + 1
		local kind = s.lastHit or "Fall"
		d.deaths[kind] = (d.deaths[kind] or 0) + 1
	end
	s.unbanked, s.mult = 0, 1
	publish(player)
	local level = d and Config.Level(d.xp) or 1
	fx:FireClient(player, "Result", {wave = wave, kind = s.lastHit, kept = kept, lost = lost, potions = s.potions, best = d and d.best or 0, xp = d and d.xp or 0,
		level = level, nextXp = Config.LevelXp[level + 1], record = s.record})
	task.spawn(Save.Store, player)
end

local function slots(player) return Config.MAX_EQUIPPED + (Passes.Has(player, "ThirdPerk") and 1 or 0) end

local function perksOf(player)
	local p, d = {}, Save.Get(player)
	for n, id in ipairs(d and d.equipped or {}) do if n <= slots(player) then p[id] = true end end
	return p
end

-- What others see on a player: the trail he wears and the VIP tag.
local function dress(player)
	local c, d = player.Character, Save.Get(player)
	local root, head = c and c:FindFirstChild("HumanoidRootPart"), c and c:FindFirstChild("Head")
	if not root or not head or not d then return end
	for _, n in ipairs({"PGTrail", "PGTrailTop", "PGTrailLow"}) do
		local old = root:FindFirstChild(n)
		if old then old:Destroy() end
	end
	local look = Config.Trails[d.trail]
	if look then
		local top, low, trail = Instance.new("Attachment"), Instance.new("Attachment"), Instance.new("Trail")
		top.Name, top.Position, top.Parent = "PGTrailTop", Vector3.new(0, 0.9, 0.4), root
		low.Name, low.Position, low.Parent = "PGTrailLow", Vector3.new(0, -2.2, 0.4), root
		local keys = {}
		for n, colour in ipairs(look.colors) do keys[n] = ColorSequenceKeypoint.new((n - 1) / (#look.colors - 1), colour) end
		trail.Name, trail.Attachment0, trail.Attachment1 = "PGTrail", top, low
		trail.Color, trail.Transparency = ColorSequence.new(keys), NumberSequence.new(0.15, 1)
		trail.Lifetime, trail.LightEmission, trail.FaceCamera, trail.MinLength = 0.9, 0.5, true, 0.1
		trail.Parent = root
	end
	local tag = head:FindFirstChild("PGTag")
	if tag then tag:Destroy() end
	if Passes.Has(player, "VIP") then
		tag = Instance.new("BillboardGui")
		tag.Name, tag.Size, tag.StudsOffset, tag.MaxDistance = "PGTag", UDim2.new(0, 90, 0, 24), Vector3.new(0, 3.1, 0), 120
		local text = Instance.new("TextLabel")
		text.Size, text.BackgroundTransparency, text.Font, text.TextSize = UDim2.fromScale(1, 1), 1, Enum.Font.FredokaOne, 20
		text.Text, text.TextColor3, text.TextStrokeTransparency = "VIP", Color3.fromRGB(255, 210, 80), 0.3
		text.Parent = tag
		tag.Parent = head
	end
end

Passes.Init(function(player, bought)
	local s = sessions[player]
	if not s then return end
	s.perks = perksOf(player)
	publish(player)
	dress(player)
	if bought then fx:FireClient(player, "Toast", "Thank you! " .. Config.Passes[bought].name .. " is yours.", Color3.fromRGB(255, 215, 90)) end
end, function(player, coins)
	publish(player)
	fx:FireClient(player, "Toast", "+" .. coins .. " coins. Thank you!", Color3.fromRGB(255, 215, 90))
end)

local function toVillage(character)
	local p
	for try = 1, 12 do
		p = Map.Point("Village", 150 + rng:NextNumber(-8, 8) + try * 4, rng:NextNumber(-9, 9) * (1 + try / 6))
		if not Planner.HexAt(p) then break end
	end
	character:PivotTo(CFrame.lookAt(p + Vector3.new(0, 4, 0), Vector3.new(0, p.Y + 4, 0)))
end

local function spawnPlayer(player, newRun)
	local s = sessions[player]
	if not s or s.spawning then return end
	s.spawning = true
	local ok, err = pcall(function() player:LoadCharacter() end)
	local c = player.Character
	local hum = c and c:WaitForChild("Humanoid", 8)
	local root = c and c:WaitForChild("HumanoidRootPart", 8)
	s.spawning = false
	if not ok or not hum or not root or not sessions[player] then
		warn("[PG] could not spawn " .. player.Name .. ": " .. tostring(err))
		return
	end
	toVillage(c)
	hum.WalkSpeed, hum.UseJumpPower, hum.JumpHeight, hum.MaxSlopeAngle = Config.WALK, false, 7.5, 55
	s.perks = perksOf(player)
	s.god, s.assisted = false, false
	for _, n in ipairs({"AdminGod", "AdminFly", "AdminSpeed"}) do player:SetAttribute(n, false) end
	s.breath, s.safeUntil, s.lastHit, s.record = Config.BREATH, os.clock() + 2, nil, false
	if newRun or s.fresh then s.unbanked, s.mult, s.potions, s.windUsed, s.fresh = 0, 1, 0, false, false end
	s.alive = true
	local d = Save.Get(player)
	if d and not d.taught then s.lesson, s.controls = os.clock() + Config.LESSON, os.clock() + Config.LESSON_WAIT end
	player:SetAttribute("Lesson", s.lesson ~= nil)
	player:SetAttribute("Cold", 0)
	player:SetAttribute("Breath", 1)
	hum.Died:Connect(function() died(player) end)
	publish(player)
	dress(player)
	task.spawn(Passes.Refresh, player)
end

Players.PlayerAdded:Connect(function(player)
	local stats = Instance.new("Folder")
	stats.Name = "leaderstats"
	for _, n in ipairs({"Best wave", "Coins"}) do
		local v = Instance.new("IntValue")
		v.Name, v.Parent = n, stats
	end
	stats.Parent = player
	Save.Load(player)
	if not player.Parent then return end
	sessions[player] = {ready = false, alive = false, unbanked = 0, mult = 1, potions = 0, perks = {}, safeUntil = 0, breath = Config.BREATH, fresh = true}
	publish(player)
	player:SetAttribute("Loaded", true)
	if not Save.Safe(player) and not RunService:IsStudio() then
		fx:FireClient(player, "Toast", "Your save did not load. Rejoin to keep your progress.", Color3.fromRGB(255, 120, 90))
	end
	Passes.Refresh(player)
end)
Players.PlayerRemoving:Connect(function(player)
	local s, d = sessions[player], Save.Get(player)
	if s and d and s.alive then d.coins = d.coins + math.floor(s.unbanked / 2) end      -- leaving counts as dying
	if s then s.alive = false end
	sessions[player] = nil
	forgetCamper(player)
	Passes.Forget(player)
	Save.Forget(player)
end)
game:BindToClose(function()
	if RunService:IsStudio() then return end
	local open = 0
	for _, p in ipairs(Players:GetPlayers()) do
		open = open + 1
		task.spawn(function()
			Save.Store(p, true)
			open = open - 1
		end)
	end
	local t = os.clock()
	while open > 0 and os.clock() - t < 25 do task.wait(0.1) end
end)

-- ---------------------------------------------------------------- what clients may ask for
local last = {}
action.OnServerEvent:Connect(function(player, what, arg)
	local s, d = sessions[player], Save.Get(player)
	if not s or not d or type(what) ~= "string" then return end
	local t = os.clock()
	if t - (last[player] or 0) < 0.08 then return end
	last[player] = t
	if what == "Play" or what == "Again" then
		s.ready, s.again = true, true
		if not s.alive and (phase == "Calm" or phase == "Countdown") then spawnPlayer(player, true) end
	elseif what == "Bank" then
		if phase == "Calm" and s.alive and s.unbanked > 0 then
			d.coins = d.coins + s.unbanked
			fx:FireClient(player, "Toast", "Banked " .. s.unbanked .. " coins. Multiplier back to x1.", Color3.fromRGB(255, 215, 90))
			s.unbanked, s.mult = 0, 1
			publish(player)
			task.spawn(Save.Store, player)
		end
	elseif what == "Lesson" then
		if arg == "ready" then s.controls = nil elseif arg == "done" and not d.taught then endLesson(player) end
	elseif what == "Buy" and type(arg) == "string" and Config.Perks[arg] then
		if not table.find(d.owned, arg) and d.coins >= Config.Perks[arg].price then
			d.coins = d.coins - Config.Perks[arg].price
			table.insert(d.owned, arg)
			if #d.equipped < slots(player) then table.insert(d.equipped, arg) end
			s.perks = perksOf(player)
			publish(player)
			task.spawn(Save.Store, player)
		end
	elseif what == "Equip" and type(arg) == "string" and table.find(d.owned, arg) then
		local at = table.find(d.equipped, arg)
		if at then
			table.remove(d.equipped, at)
		else
			while #d.equipped >= slots(player) do table.remove(d.equipped, 1) end
			table.insert(d.equipped, arg)
		end
		s.perks = perksOf(player)
		publish(player)
	elseif what == "Trail" and type(arg) == "string" and Config.Trails[arg] then
		if table.find(d.trails, arg) then
			d.trail = d.trail == arg and "" or arg
		elseif d.coins >= Config.Trails[arg].price then
			d.coins = d.coins - Config.Trails[arg].price
			table.insert(d.trails, arg)
			d.trail = arg
			task.spawn(Save.Store, player)
		end
		publish(player)
		dress(player)
	end
end)

-- ---------------------------------------------------------------- the island: broken things come back for a new run
local template, ids = nil, {}
local function prepareIsland()
	local island = workspace:WaitForChild("Island")
	for _, region in ipairs(island:GetChildren()) do
		for n, model in ipairs(region:GetChildren()) do model:SetAttribute("Id", region.Name .. n) end
	end
	template = island:Clone()
	template.Name, template.Parent = "IslandTemplate", ServerStorage
	for _, region in ipairs(template:GetChildren()) do
		for _, model in ipairs(region:GetChildren()) do ids[model:GetAttribute("Id")] = model end
	end
	Disasters.Scan(island)
end

local function resetIsland()
	local island, n = workspace.Island, 0
	for _, region in ipairs(island:GetChildren()) do
		for _, model in ipairs(region:GetChildren()) do
			local original = ids[model:GetAttribute("Id")]
			if original and Disasters.Broken(model) then
				model:Destroy()
				original:Clone().Parent = region
				n = n + 1
				if n % 25 == 0 then task.wait() end
			end
		end
	end
	Disasters.Scan(island)
end

-- ---------------------------------------------------------------- throwing
local hold = false       -- test hook: the giant waits
local threats = {}       -- potions in the giant's hand, in the air or running: {type, landAt, endAt, target, node, owners}
local tellingUntil = 0

local function situation(t)
	local look = t.root.CFrame.LookVector
	local list = {}
	for _, p in ipairs(threats) do list[#list + 1] = {type = p.type, landsIn = p.landAt - now(), endsIn = p.endAt - now(), target = p.target} end
	return {pos = t.feet, vel = t.root.AssemblyLinearVelocity, yaw = math.deg(math.atan2(look.X, look.Z)), intensity = intensity,
		cold = Weather.Rules().cold, flood = Weather.Rules().flood, threats = list}
end

local function pool()
	local level = 1
	for player in pairs(sessions) do level = math.max(level, player:GetAttribute("Level") or 1) end
	local list = {}
	for _, k in ipairs(Config.Order) do
		if Config.UNLOCK_ALL or Config.Potions[k].level <= level then list[#list + 1] = k end
	end
	for n = #list, 2, -1 do
		local m = rng:NextInteger(1, n)
		list[n], list[m] = list[m], list[n]
	end
	return list
end

local function throw(kind, target, tell, focus, aim)
	local t0 = now()
	local node = Instance.new("Configuration")
	node.Name = kind
	local p = {type = kind, target = target, node = node, landAt = t0 + tell + Config.FLIGHT, endAt = t0 + tell + Config.FLIGHT + Config.Potions[kind].duration}
	node:SetAttribute("Type", kind)
	node:SetAttribute("StartAt", t0)
	node:SetAttribute("ReleaseAt", t0 + tell)
	node:SetAttribute("LandAt", p.landAt)
	node:SetAttribute("EndAt", p.endAt)
	node:SetAttribute("Target", target)
	node.Parent = potionsFolder
	threats[#threats + 1] = p
	tellingUntil = t0 + tell
	local k = intensity
	task.delay(tell, function()
		if p.cancelled then return end
		-- A last correction towards where he is now.
		if focus and focus.root.Parent and aim then
			local corrected = Planner.Aim({pos = focus.root.Position - Vector3.new(0, 3, 0), vel = focus.root.AssemblyLinearVelocity, yaw = 0}, aim[1], aim[2], aim[3])
			if Map.Flat(corrected, p.target) < 60 then
				p.target = corrected
				node:SetAttribute("Target", corrected)
			end
		end
		node:SetAttribute("Released", true)
		task.delay(Config.FLIGHT, function()
			if p.cancelled then return end
			node:SetAttribute("Landed", true)
			for _, t in ipairs(live) do if Map.Radius(t.feet) < 90 then t.session.close = true end end
			Disasters.Begin(kind, p.target, k)
		end)
	end)
	return p
end

local function pay(t)
	local s, d = t.session, Save.Get(t.player)
	if not d then return end
	s.potions = s.potions + 1
	if s.assisted then return end            -- admin powers: no coins, levels or records for the rest of this run
	local coins = math.floor(10 * wave * s.mult * (Config.IsRage(wave) and 2 or 1) * Config.CoinRate(s.perks, Passes.Has(t.player, "VIP"), Passes.Has(t.player, "DoubleCoins")) + 0.5)
	s.unbanked, s.waveCoins = s.unbanked + coins, (s.waveCoins or 0) + coins
	local before = Config.Level(d.xp)
	d.xp, d.survived = d.xp + 1, d.survived + 1
	local level = Config.Level(d.xp)
	if level > before then
		local text = "LEVEL " .. level
		for _, k in ipairs(Config.Order) do if Config.Potions[k].level == level then text = text .. ": " .. Config.Potions[k].name .. " unlocked" end end
		fx:FireClient(t.player, "Toast", text, Color3.fromRGB(190, 140, 255))
	end
	fx:FireClient(t.player, "Coins", coins)
	publish(t.player)
end

-- ---------------------------------------------------------------- hexed hiding places (see shared/Camp)
local camp, hexNodes = Camp.New(), {}
forgetCamper = function(player) Camp.Forget(camp, player) end
local function stepCamp(dt)
	local people = {}
	for _, t in ipairs(live) do
		if not t.session.god then people[#people + 1] = {id = t.player, situation = situation(t)} end
		if (t.session.controls or 0) > os.clock() then Camp.Forget(camp, t.player) end       -- still reading how to walk
	end
	for _, player in ipairs(Camp.Step(camp, dt, now(), people, phase == "Wave")) do say(Config.Lines.camp, player) end
	for hex, node in pairs(hexNodes) do
		if not table.find(camp.hexes, hex) then
			node:Destroy()
			hexNodes[hex] = nil
		end
	end
	for _, hex in ipairs(camp.hexes) do
		local node = hexNodes[hex]
		if not node then
			node = Instance.new("Configuration")
			node.Name = "Hex"
			node:SetAttribute("Pos", hex.pos)
			node.Parent = hexFolder
			hexNodes[hex] = node
		end
		if hex.startAt and not node:GetAttribute("StartAt") then
			node:SetAttribute("LiveAt", hex.liveAt)
			node:SetAttribute("EndAt", hex.endAt)
			node:SetAttribute("StartAt", hex.startAt)
		end
	end
	for _, t in ipairs(live) do
		local hex = Planner.HexAt(t.feet)
		if hex and hex.liveAt and now() > hex.liveAt then hurt(t, Config.HEX_DPS * dt, "Hex") end
	end
end

local function clearPotions()
	Camp.Clear(camp)
	for _, p in ipairs(threats) do
		p.cancelled = true
		p.node:Destroy()
	end
	threats, tellingUntil = {}, 0
	Disasters.StopAll()
end

local function runWave()
	intensity = Config.Intensity(wave)
	local count, atOnce, tell, gap = Config.PotionsInWave(wave), Config.PotionsAtOnce(wave), Config.Tell(wave), Config.Gap(wave)
	local used, thrown, nextAt, stuck = {}, 0, now() + 0.6, 0
	state:SetAttribute("PotionsLeft", count)
	if Config.IsRage(wave) then
		fx:FireAllClients("Rage")
		say(Config.Lines.rage)
		nextAt = nextAt + 2
	end
	while #live > 0 do
		for n = #threats, 1, -1 do
			local p = threats[n]
			if now() > p.endAt + 0.15 then
				table.remove(threats, n)
				p.node:Destroy()
				if not p.admin then for _, t in ipairs(live) do pay(t) end end
			end
		end
		if thrown >= count and #threats == 0 then return true end
		if not hold and not onlyBeginners("controls") and thrown < count and now() >= nextAt and now() >= tellingUntil and #threats < atOnce then
			local focus = live[rng:NextInteger(1, #live)]
			local s, others = situation(focus), {}
			for _, t in ipairs(live) do if t ~= focus and #others < 5 then others[#others + 1] = situation(t) end end
			local aim = {rng:NextNumber() < 0.3, rng:NextNumber(-40, 40), rng:NextNumber()}
			local plan = Planner.Choose(pool(), used, aim[1], aim[2], aim[3], tell, s, others)
			if not plan then
				stuck = stuck + 0.5
				-- Never short of refuges because of hexes. Somebody still standing in one has to walk out first.
				local inside = false
				for _, t in ipairs(live) do if Planner.HexAt(t.feet) then inside = true end end
				if inside then stuck = math.min(stuck, 2) elseif #threats == 0 and stuck > 2 then Camp.Clear(camp) end
				nextAt = now() + 0.5
				if #threats == 0 and stuck > 4 then plan = {type = pool()[1], target = Planner.Aim(s, false, 0, 1), tell = Planner.MAX_TELL_ALONE} end
			end
			if plan then
				throw(plan.type, plan.target, plan.tell, focus, aim)
				used[plan.type], thrown, stuck = true, thrown + 1, 0
				nextAt = now() + plan.tell + gap
				state:SetAttribute("PotionsLeft", count - thrown)
			end
		end
		task.wait(0.1)
	end
	return false
end

-- ---------------------------------------------------------------- objectives
local objective
local function newObjective()
	objective = Config.Objectives[rng:NextInteger(1, #Config.Objectives)]
	state:SetAttribute("Objective", objective.text)
	for _, t in ipairs(live) do
		local s = t.session
		s.close, s.unhurt, s.regions, s.waveCoins = false, true, {}, 0
		t.player:SetAttribute("ObjectiveDone", false)
	end
end

local function objectiveDone(t)
	local s = t.session
	if objective.id == "healthy" then return t.humanoid.Health > 50 end
	if objective.id == "close" then return s.close end
	if objective.id == "unhurt" then return s.unhurt end
	local n = 0
	for _ in pairs(s.regions or {}) do n = n + 1 end
	return n >= 2
end

local function waveSurvived()
	for _, t in ipairs(live) do
		local s, d = t.session, Save.Get(t.player)
		if d then
			s.mult = math.min(Config.MULT_MAX, s.mult + Config.MULT_STEP)
			if objectiveDone(t) and (s.waveCoins or 0) > 0 then
				local bonus = math.floor(s.waveCoins / 2)
				s.unbanked = s.unbanked + bonus
				t.player:SetAttribute("ObjectiveDone", true)
				fx:FireClient(t.player, "Toast", "Bonus objective: +" .. bonus .. " coins", Color3.fromRGB(255, 215, 90))
			end
			if wave > d.best and not s.assisted then d.best, s.record = wave, true end
			publish(t.player)
		end
		say(wave == 1 and Config.Lines.first or t.humanoid.Health < 35 and Config.Lines.low or Config.Lines.wave, t.player)
	end
end

-- ---------------------------------------------------------------- every frame: air, warmth, healing, the pit
local slow = 0
RunService.Heartbeat:Connect(function(dt)
	refreshLive()
	Disasters.Step(dt)
	Disasters.StepFires(dt, intensity)
	slow = slow + dt
	if slow < 0.1 then return end
	local step = slow
	slow = 0
	Weather.Step()
	if phase == "Wave" then Disasters.StepStorm(step, intensity) end
	stepCamp(step)
	for _, t in ipairs(live) do
		local s, p = t.session, t.feet
		local r = Map.Radius(p)
		if s.lesson and os.clock() > s.lesson then endLesson(t.player) end
		if (r < Map.PIT and p.Y < Map.POOL + 0.5) or p.Y < -70 then
			if s.god or s.lesson then
				toVillage(t.player.Character)
			else
				s.safeUntil, s.windUsed = 0, true
				hurt(t, 1000, "Pit")
			end
		else
			if s.regions and r > Map.ROAD then s.regions[Map.RegionAt(p)] = true end
			if t.head.Position.Y + 0.4 < math.max(Disasters.Water, 0) then
				s.breath = math.max(0, s.breath - step)
				if s.breath <= 0 then hurt(t, Config.DROWN_DPS * step, r > Map.OUTER and "Sea" or "Blue") end
			else
				s.breath = math.min(Config.BREATH, s.breath + step * 2)
			end
			local shown = math.floor(s.breath / Config.BREATH * 20 + 0.5) / 20
			if t.player:GetAttribute("Breath") ~= shown then t.player:SetAttribute("Breath", shown) end
			if (phase == "Calm" or phase == "Countdown") and t.humanoid.Health < 100 and os.clock() - (s.lastFire or 0) > 1 then
				t.humanoid.Health = math.min(100, t.humanoid.Health + Config.CALM_REGEN * step)
			end
		end
	end
end)

-- ---------------------------------------------------------------- the endless loop
local function anyReady()
	for _, s in pairs(sessions) do if s.ready then return true end end
	return false
end

local function spawnWaiting(newRun)
	for player, s in pairs(sessions) do
		if s.ready and not s.alive then task.spawn(spawnPlayer, player, newRun) end
	end
end

local function weatherAllowed(kind)
	if Config.UNLOCK_ALL then return true end
	local level = 1
	for player in pairs(sessions) do level = math.max(level, player:GetAttribute("Level") or 1) end
	if kind == "Storm" then return level >= 9 end
	if kind == "Snow" then return level >= 10 end
	return true
end

local skip = false
local function waitPhase(seconds, fn)
	local ends = now() + seconds
	while now() < ends and not skip do
		if fn and fn() then break end
		task.wait(0.1)
	end
	skip = false
end

prepareIsland()
Ground.Build()
Weather.Init(state, weatherAllowed)

-- ---------------------------------------------------------------- the admin panel (a pass; see Config.Admin)
local function adminThrow(kind, t)
	if phase ~= "Wave" then return "Wait for the next wave" end
	if now() < tellingUntil then return "The giant's hands are full" end
	if #threats >= 4 then return "Enough potions for now" end
	for _, p in ipairs(threats) do if p.type == kind then return Config.Potions[kind].name .. " is already out there" end end
	-- Fair for everybody, like every other throw: the giant holds the bottle up until each player can make it.
	local s = situation(t)
	local target, tell = Planner.Aim(s, false, 0, 1), Config.Tell(wave)
	for _, l in ipairs(live) do
		local fair, need = Planner.Evaluate(kind, target, Planner.MAX_TELL_ALONE, l == t and s or situation(l))
		if not fair then return "Nobody could survive that one right now" end
		tell = math.max(tell, need)
	end
	throw(kind, target, tell).admin = true
end

local ready = {}          -- [player] = {[command] = os.clock() when it works again}
Players.PlayerRemoving:Connect(function(player) ready[player], last[player] = nil, nil end)
action.OnServerEvent:Connect(function(player, what, command, extra)
	if what ~= "Admin" or type(command) ~= "string" or not Config.Admin[command] then return end
	local s = sessions[player]
	if not s or not Passes.Has(player, "Admin") then return end
	local function tell(text) fx:FireClient(player, "Toast", text, Color3.fromRGB(190, 140, 255)) end
	local t
	for _, l in ipairs(live) do if l.player == player then t = l end end
	if not t then return tell("Join the run first") end
	ready[player] = ready[player] or {}
	local wait = (ready[player][command] or 0) - os.clock()
	if wait > 0 and not Passes.IsOwner(player) then return tell("Ready again in " .. math.ceil(wait) .. " s") end
	local problem
	if command == "Throw" then
		if type(extra) ~= "string" or not Config.Potions[extra] then return end
		problem = adminThrow(extra, t)
	elseif command == "Weather" then
		if type(extra) ~= "string" or not Config.Weather[extra] then return end
		Weather.Force(extra)
	elseif command == "Clear" then
		if phase ~= "Wave" then problem = "Nothing to clear" else clearPotions() end
	elseif command == "Skip" then
		if phase == "Calm" or phase == "Countdown" then skip = true else problem = "Only between waves" end
	else
		if not s.assisted then
			s.assisted = true
			tell("Powers on: no coins or records for the rest of this run")
		end
		if command == "God" then
			s.god = not s.god
			player:SetAttribute("AdminGod", s.god)
		elseif command == "Fly" or command == "Speed" then
			player:SetAttribute("Admin" .. command, not player:GetAttribute("Admin" .. command))
		elseif command == "Heal" then
			t.humanoid.Health = t.humanoid.MaxHealth
		elseif command == "Refuge" then
			local best, distance
			local from = typeof(extra) == "Vector3" and extra or t.feet
			for _, r in ipairs(Map.Refuges) do
				local d = Map.Flat(r.pos, from)
				if d == d and (not distance or d < distance) then best, distance = r, d end
			end
			if best then player.Character:PivotTo(CFrame.lookAt(best.pos + Vector3.new(0, 4, 0), Vector3.new(0, best.pos.Y + 4, 0))) end
		end
	end
	if problem then return tell(problem) end
	ready[player][command] = os.clock() + Config.Admin[command]
end)

-- Test keys, in Studio only (client/Main sends them): 1-8 throw that potion, H the giant waits, G nothing hurts,
-- R jump to the marked refuge, N next weather, K skip the pause, J clear everything, L 1000 coins.
if RunService:IsStudio() then
	action.OnServerEvent:Connect(function(player, what, key, extra)
		if what ~= "Test" then return end
		local s = sessions[player]
		local t
		for _, l in ipairs(live) do if l.player == player then t = l end end
		if type(key) == "number" and Config.Order[key] and t then
			throw(Config.Order[key], Planner.Aim(situation(t), false, 0, 1), 1.5)
		elseif key == "H" then hold = not hold fx:FireClient(player, "Toast", hold and "TEST: the giant waits" or "TEST: the giant throws again")
		elseif key == "G" and s then
			s.god = not s.god
			fx:FireClient(player, "Toast", s.god and "TEST: nothing hurts you" or "TEST: everything hurts again")
		elseif key == "R" and t and typeof(extra) == "Vector3" then player.Character:PivotTo(CFrame.lookAt(extra + Vector3.new(0, 4, 0), Vector3.new(0, extra.Y + 4, 0)))
		elseif key == "N" then
			local at = table.find(Config.WeatherOrder, Weather.Kind()) or 1
			Weather.Force(Config.WeatherOrder[at % #Config.WeatherOrder + 1])
		elseif key == "K" then skip = true
		elseif key == "J" then clearPotions()
		elseif key == "L" then
			local d = Save.Get(player)
			if d then d.coins = d.coins + 1000 publish(player) end
		end
	end)
end

while true do
	wave, intensity = 0, 1
	setPhase("Lobby")
	repeat task.wait(0.15) until anyReady()
	clearPotions()
	resetIsland()
	Weather.Reset()
	for _, s in pairs(sessions) do s.again, s.alive = false, false end
	setPhase("Countdown", Config.COUNTDOWN)
	spawnWaiting(true)
	say(Config.Lines.start)
	waitPhase(Config.COUNTDOWN)
	for _ = 1, 80 do                    -- slow devices: wait for at least one character
		if #refreshLive() > 0 or not anyReady() then break end
		task.wait(0.1)
	end
	while #live > 0 do
		wave = wave + 1
		newObjective()
		setPhase("Wave")
		if not runWave() then break end
		waveSurvived()
		local calm = Config.Calm(wave) + (onlyBeginners("lesson") and Config.LESSON_CALM or 0)
		local learned = {}
		for player, s in pairs(sessions) do if s.alive and s.lesson then learned[player] = true end end
		setPhase("Calm", calm)
		spawnWaiting(true)
		waitPhase(calm)
		for player in pairs(learned) do if sessions[player] and sessions[player].lesson then endLesson(player) end end
		refreshLive()
	end
	clearPotions()
	setPhase("Over", 25)
	say(Config.Lines.over)
	for _, s in pairs(sessions) do s.again = false end
	task.wait(1)
	waitPhase(24, function()
		for _, s in pairs(sessions) do if s.again then return true end end
		return not anyReady()
	end)
end
