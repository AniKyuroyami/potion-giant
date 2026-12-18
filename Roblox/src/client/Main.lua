-- The player's side: controls (sprint, stamina, double jump, wading, wind and tornado pull), camera, and the frame loop.
local Players = game:GetService("Players")
local RunService = game:GetService("RunService")
local UserInput = game:GetService("UserInputService")
local ContextAction = game:GetService("ContextActionService")
local Replicated = game:GetService("ReplicatedStorage")
if not game:IsLoaded() then game.Loaded:Wait() end

local Shared = Replicated:WaitForChild("Shared")
local Config = require(Shared:WaitForChild("Config"))
local Map = require(Shared:WaitForChild("Map"))
local state = Replicated:WaitForChild("State")
state:WaitForChild("Potions")
state:WaitForChild("Hexes")
local fxEvent, action = Replicated:WaitForChild("Fx"), Replicated:WaitForChild("Action")
local Giant = require(script:WaitForChild("Giant"))
local Sky = require(script:WaitForChild("Sky"))
local Fx = require(script:WaitForChild("Effects"))
local Hud = require(script:WaitForChild("Hud"))
local Coach = require(script:WaitForChild("Coach"))

local player = Players.LocalPlayer
local camera = workspace.CurrentCamera
Fx.Init(state, Giant, Sky)
Sky.Init(state, Fx)
Giant.Init()
Hud.Init(state, action, Fx)

-- ---------------------------------------------------------------- the first lesson: once by itself, after that from the help page
local lesson, asked, taught = nil, false, false
local function teach()
	if lesson or not asked and (taught or player:GetAttribute("Taught")) then return end
	lesson, asked = Coach.New(), false
end
local function endLesson()
	lesson, taught = nil, true
	Hud.Lesson(nil)
	for _ = 1, 8 do                 -- until the server has written it down
		if player:GetAttribute("Taught") then return end
		action:FireServer("Lesson", "done")
		task.wait(1.5)
	end
end
function Hud.OnSkip() if lesson then task.spawn(endLesson) end end
function Hud.OnTeach()
	lesson, asked = nil, true
	if Hud.InMenu then
		if player:GetAttribute("Loaded") then Hud.Play() end
	else
		Hud.ToggleHelp(false)
		if player:GetAttribute("Alive") then teach() end
	end
end

-- ---------------------------------------------------------------- character
local root, hum, head
local stamina, sprinting, tired, wantSprint = 1, false, false, false
local jumpedTwice, airborneAt = false, 0

local function setup(c)
	hum, root, head = c:WaitForChild("Humanoid"), c:WaitForChild("HumanoidRootPart"), c:WaitForChild("Head")
	-- Nobody swims on this island: deep water drowns you.
	hum:SetStateEnabled(Enum.HumanoidStateType.Swimming, false)
	stamina, tired = 1, false
	hum.StateChanged:Connect(function(_, new)
		if new == Enum.HumanoidStateType.Landed then jumpedTwice = false
		elseif new == Enum.HumanoidStateType.Freefall then airborneAt = os.clock() end
	end)
	camera.CameraType = Enum.CameraType.Custom
	camera.CameraSubject = hum
	Hud.Spawned()
	teach()
	task.spawn(function()           -- first look: up at the giant from the village (the camera script resets itself at first)
		for _ = 1, 6 do
			RunService.RenderStepped:Wait()
			if not root.Parent then return end
			local p = root.Position
			local back = Vector3.new(p.X, 0, p.Z).Unit
			player.CameraMinZoomDistance = 19          -- start a little further back, then the zoom is free again
			camera.CFrame = CFrame.lookAt(p + back * 19 + Vector3.new(0, 1, 0), p + Vector3.new(0, 4, 0))
		end
		task.wait(0.5)
		player.CameraMinZoomDistance = 0.5
	end)
end
player.CharacterAdded:Connect(setup)
if player.Character then task.spawn(setup, player.Character) end

local function alive() return hum and hum.Parent and hum.Health > 0 and root and root.Parent end

UserInput.JumpRequest:Connect(function()
	if not alive() or jumpedTwice or os.clock() - airborneAt < 0.18 then return end
	local s = hum:GetState()
	if (s == Enum.HumanoidStateType.Freefall or s == Enum.HumanoidStateType.Jumping) and string.find("," .. (player:GetAttribute("Equipped") or "") .. ",", ",DoubleJump,", 1, true) then
		jumpedTwice = true
		local v = root.AssemblyLinearVelocity
		root.AssemblyLinearVelocity = Vector3.new(v.X, 54, v.Z)
		Fx.Puff(root.Position - Vector3.new(0, 3, 0), 4, 3, Color3.new(1, 1, 1), 0.5)
	end
end)

-- Ctrl, not Shift: Roblox's Shift Lock takes the Shift key for itself.
ContextAction:BindAction("PGSprint", function(_, s) wantSprint = s == Enum.UserInputState.Begin return Enum.ContextActionResult.Pass end, true, Enum.KeyCode.LeftControl, Enum.KeyCode.ButtonL3, Enum.KeyCode.ButtonX)
ContextAction:SetTitle("PGSprint", "Run")
-- On touch the Run button belongs left of Jump. Roblox puts it underneath, and both only exist once the screen is touched.
task.spawn(function()
	while task.wait(0.5) do
		local touch = UserInput.PreferredInput == Enum.PreferredInput.Touch and player.PlayerGui:FindFirstChild("TouchGui")
		local jump = touch and touch:FindFirstChild("JumpButton", true)
		local run = jump and ContextAction:GetButton("PGSprint")
		if run and run.Parent then
			local size = math.floor(jump.AbsoluteSize.X * 0.85)
			local at = jump.AbsolutePosition + Vector2.new(-size - 12, jump.AbsoluteSize.Y - size)
			if (run.AbsolutePosition - at).Magnitude > 1.5 or math.abs(run.AbsoluteSize.X - size) > 1.5 then
				local from = run.Parent.AbsolutePosition
				run.AnchorPoint, run.Size = Vector2.zero, UDim2.fromOffset(size, size)
				run.Position = UDim2.fromOffset(at.X - from.X, at.Y - from.Y)
			end
		end
	end
end)
UserInput.InputBegan:Connect(function(input, typing)
	if typing then return end
	if input.KeyCode == Enum.KeyCode.B or input.KeyCode == Enum.KeyCode.ButtonY then action:FireServer("Bank")
	elseif input.KeyCode == Enum.KeyCode.M then Hud.ToggleShop()
	elseif input.KeyCode == Enum.KeyCode.P then Hud.ToggleAdmin()
	elseif input.KeyCode == Enum.KeyCode.X or input.KeyCode == Enum.KeyCode.ButtonB then Hud.OnSkip()
	elseif (input.KeyCode == Enum.KeyCode.Return or input.KeyCode == Enum.KeyCode.ButtonA) and Hud.InMenu and player:GetAttribute("Loaded") then Hud.Play() end
end)

-- A gold [VIP] in front of what VIP players write.
game:GetService("TextChatService").OnIncomingMessage = function(message)
	local from = message.TextSource and Players:GetPlayerByUserId(message.TextSource.UserId)
	if not from or not string.find("," .. (from:GetAttribute("Passes") or "") .. ",", ",VIP,", 1, true) then return nil end
	local look = Instance.new("TextChatMessageProperties")
	look.PrefixText = '<font color="#FFD250"><b>[VIP]</b></font> ' .. message.PrefixText
	return look
end

-- Flying, for the admin panel. A LinearVelocity carries him; the server decides who may (AdminFly).
local flight, lift, jumpHeld = nil, nil, 0
UserInput.JumpRequest:Connect(function() jumpHeld = os.clock() end)
local function fly(on)
	if not on then
		if flight then
			flight:Destroy()
			lift:Destroy()
			flight, lift = nil, nil
		end
		return
	end
	if not flight or flight.Parent ~= root then
		if flight then fly(false) end
		lift, flight = Instance.new("Attachment"), Instance.new("LinearVelocity")
		lift.Parent = root
		flight.Attachment0, flight.MaxForce, flight.RelativeTo, flight.Parent = lift, math.huge, Enum.ActuatorRelativeTo.World, root
	end
	local up = (os.clock() - jumpHeld < 0.12 or UserInput:IsKeyDown(Enum.KeyCode.Space)) and 1 or UserInput:IsKeyDown(Enum.KeyCode.C) and -1 or 0
	flight.VectorVelocity = hum.MoveDirection * Config.FLY + Vector3.new(0, up * Config.FLY * 0.7, 0)
end

-- Test keys, in Studio only (see the end of ServerScriptService.Main).
if RunService:IsStudio() then
	local digits = {One = 1, Two = 2, Three = 3, Four = 4, Five = 5, Six = 6, Seven = 7, Eight = 8}
	UserInput.InputBegan:Connect(function(input, typing)
		if typing then return end
		local k = input.KeyCode.Name
		if digits[k] then action:FireServer("Test", digits[k])
		elseif string.find("HGNKJL", k, 1, true) and #k == 1 then action:FireServer("Test", k)
		elseif k == "R" then action:FireServer("Test", k, Hud.Goal) end
	end)
end

-- ---------------------------------------------------------------- events
local On = Fx.On
function On.Toast(text, colour) Hud.Toast(text, colour) end
function On.Say(text) Hud.Say(text) end
function On.Coins(n)
	Hud.Toast("Potion survived  +" .. n, Color3.fromRGB(255, 215, 90))
	Fx.Sound("tick", 0.7, 1.4)
end
function On.Hurt(amount) Hud.Hurt(amount) Fx.AddShake(math.min(1, amount / 50)) end
function On.Result(r) Hud.Result(r) end
function On.Push(v)
	if alive() then
		hum:ChangeState(Enum.HumanoidStateType.Freefall)
		root.AssemblyLinearVelocity = v
	end
end
fxEvent.OnClientEvent:Connect(function(name, ...)
	local fn = On[name]
	if fn then task.spawn(fn, ...) end
end)

-- ---------------------------------------------------------------- every frame
local roofParams = RaycastParams.new()
roofParams.FilterType = Enum.RaycastFilterType.Include
roofParams.RespectCanCollide = true
local roofIsland
local function roofOver(p)
	local island = workspace:FindFirstChild("Island")
	if not island then return false end
	if island ~= roofIsland then
		roofIsland = island
		roofParams.FilterDescendantsInstances = {island}
	end
	return workspace:Raycast(p, Vector3.new(0, 24, 0), roofParams) ~= nil
end

local roofed, camRoof, circled, slow = false, false, false, 1
local lastHealth = 100
local started = os.clock()

local lastSpot, toldReady = nil, 0
local function stepLesson(dt, env)
	local spot = env and env.feet
	local walked = spot and lastSpot and Map.Flat(spot, lastSpot) or 0
	lastSpot = spot
	if not lesson or not Hud.Now then return end
	local at = Hud.Now
	local card = Coach.Step(lesson, {dt = dt, alive = env ~= nil, keys = Hud.Keys(), moved = walked < 12 and walked or 0, running = sprinting,
		phase = state:GetAttribute("Phase"), unbanked = player:GetAttribute("Unbanked") or 0, camp = Config.CAMP,
		potion = at.potion, goal = at.goal, safe = at.safe, wait = at.wait, hex = at.hex})
	if card then card.of, card.potion = #Coach.Order, at.potion end
	Hud.Lesson(card)
	-- He knows the controls: the giant may throw (only matters while the server waits for him).
	if lesson.ready and not at.potion and player:GetAttribute("Lesson") and os.clock() - toldReady > 1.5 then
		toldReady = os.clock()
		action:FireServer("Lesson", "ready")
	end
	if lesson.finished then task.spawn(endLesson) end
end

RunService:BindToRenderStep("PotionGiant", Enum.RenderPriority.Camera.Value + 1, function(dt)
	dt = math.min(dt, 0.1)
	Fx.StepQuality(dt)
	local now = workspace:GetServerTimeNow()
	local rules = Config.Weather[state:GetAttribute("Weather")] or Config.Weather.Clear
	local cam = camera.CFrame.Position
	local env
	slow = slow + dt
	local check, lap = slow > 0.15, slow
	if check then
		slow = 0
		camRoof = roofOver(cam)
		roofed = alive() and roofOver(head.Position) or false
		circled = false
		if alive() then for _, r in ipairs(Map.Refuges) do if r.kind == "Circle" and Map.Flat(r.pos, root.Position) < 27 then circled = true end end end
	end

	if alive() then
		local feet = root.Position - Vector3.new(0, hum.HipHeight + root.Size.Y / 2, 0)
		local depth = math.max(Fx.WaterLevel(), Map.Radius(feet) > Map.ROAD and 0 or -50) - feet.Y
		local moving = hum.MoveDirection.Magnitude > 0.1
		if tired and stamina > 0.25 then tired = false end
		sprinting = wantSprint and moving and not tired and stamina > 0
		if sprinting then
			stamina = math.max(0, stamina - dt / Config.STAMINA)
			if stamina == 0 then tired = true end
		else
			stamina = math.min(1, stamina + dt / Config.STAMINA_REFILL * (moving and 0.7 or 1))
		end
		local speed = sprinting and Config.SPRINT or Config.WALK
		if depth > 3.6 then speed = speed * 0.5 elseif depth > 1.5 then speed = speed * 0.8 end
		hum.WalkSpeed = speed * (player:GetAttribute("AdminSpeed") and Config.ADMIN_SPEED or 1)
		local flying = player:GetAttribute("AdminFly") == true
		fly(flying)

		-- Ice closed over somebody standing in a pond: lift him onto it.
		if (state:GetAttribute("Blizzard") or rules.frozen) and Fx.WaterLevel() < 0.5 and feet.Y < -0.2 and feet.Y > -14 and Map.Radius(feet) > Map.ROAD then
			root.CFrame = root.CFrame + Vector3.new(0, 0.6 - feet.Y, 0)
		end
		-- Wind and the tornado's pull, only out in the open.
		if not roofed and not flying then
			local push = Vector3.zero
			if rules.wind > 0 then
				local gust = rules.wind * (0.7 + 0.5 * math.sin(now * 0.8)) * (Map.RegionAt(feet) == "Cliffs" and 2 or 1)
				push = Vector3.new(math.cos(now * 0.05), 0, math.sin(now * 0.05)) * gust
			end
			local tornado = Fx.TornadoPos()
			if tornado then
				local d = Vector3.new(tornado.X - feet.X, 0, tornado.Z - feet.Z)
				local m = d.Magnitude
				if m < 105 and m > 4 and feet.Y < tornado.Y + 135 then push = push + d / m * 15 * (1 - m / 105) ^ 1.2 end
			end
			if push.Magnitude > 0.05 then root.CFrame = root.CFrame + push * dt end
		end
		env = {feet = feet, head = head.Position, roof = roofed, region = Map.RegionAt(feet), health = hum.Health, stamina = stamina, circle = circled, fire = false}
		if hum.Health < lastHealth - 0.2 then Hud.Hurt((lastHealth - hum.Health) * 2) end
		env.fire = hum.Health < lastHealth - 0.2
		lastHealth = hum.Health
		camera.FieldOfView = camera.FieldOfView + ((sprinting and 80 or 70) - camera.FieldOfView) * (1 - math.exp(-dt * 7))
	else
		lastHealth = 100
	end

	if Hud.InMenu then
		-- Title screen: a slow flight around the giant.
		local a = (os.clock() - started) * 0.06 + 3.6
		camera.CameraType = Enum.CameraType.Scriptable
		camera.CFrame = CFrame.lookAt(Vector3.new(math.sin(a) * 265, 98 + math.sin(a * 2) * 14, math.cos(a) * 265), Vector3.new(0, 72, 0)) * CFrame.Angles(0, math.rad(13), 0)
	end

	local telling, amount = Fx.StepPotions(now)
	Fx.StepWorld(dt, now)
	if telling then
		local w = rules.hideColour
		Giant.Hold(true)
		Giant.Colour(not (w and cam.Magnitude > w) and Config.Potions[telling:GetAttribute("Type")].color or nil)
		Giant.Step(dt, telling:GetAttribute("Target"), amount)
	else
		local phase = state:GetAttribute("Phase")
		if phase ~= "Wave" then Giant.Hold(true) Giant.Colour(nil) end
		Giant.Step(dt, env and env.feet or cam, nil)
	end

	local water = Fx.WaterLevel()
	local under = cam.Y < math.max(water, (water > 0.1 or Map.Radius(cam) > Map.OUTER) and water or -50)
	local acid = cam.Y < Fx.AcidLevel() and Map.Flat(cam, state:GetAttribute("AcidCentre") or Vector3.zero) < (state:GetAttribute("AcidRadius") or 0)
	Sky.Step(dt, {under = under, acid = acid, roof = camRoof, wind = Vector3.new(rules.wind * 2, 0, rules.wind)})
	Hud.Step(dt, now, env)
	if check then stepLesson(lap, env) end

	if Fx.Shake > 0.01 and not Hud.InMenu then
		local s = Fx.Shake * Fx.Shake
		local t = os.clock() * 34
		camera.CFrame = camera.CFrame * CFrame.new(math.noise(t, 0.3) * s * 1.1, math.noise(t, 5.1) * s * 1.1, 0) * CFrame.Angles(math.noise(t, 9.7) * s * 0.03, math.noise(t, 2.2) * s * 0.03, math.noise(t, 7.4) * s * 0.05)
	end
end)
