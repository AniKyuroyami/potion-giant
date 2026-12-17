-- Everything on screen. Built in code so the place needs no pictures.
local Players = game:GetService("Players")
local TweenService = game:GetService("TweenService")
local UserInput = game:GetService("UserInputService")
local Replicated = game:GetService("ReplicatedStorage")
local Config = require(Replicated.Shared.Config)
local Map = require(Replicated.Shared.Map)
local Planner = require(Replicated.Shared.Planner)

local Hud = {}
local player = Players.LocalPlayer
local state, action, Fx
local camera = workspace.CurrentCamera
local W, DARK, GOLD = Color3.new(1, 1, 1), Color3.fromRGB(24, 18, 34), Color3.fromRGB(255, 210, 80)
local TITLE, BODY = Enum.Font.FredokaOne, Enum.Font.GothamMedium
local SAFE = Color3.fromRGB(90, 235, 130)

local function new(class, props, parent)
	local o = Instance.new(class)
	for k, v in pairs(props) do o[k] = v end
	o.Parent = parent
	return o
end
local function corner(o, r) new("UICorner", {CornerRadius = UDim.new(0, r or 10)}, o) return o end
local function frame(props, parent, r)
	props.BorderSizePixel = 0
	props.BackgroundColor3 = props.BackgroundColor3 or DARK
	props.BackgroundTransparency = props.BackgroundTransparency or 0.3
	return corner(new("Frame", props, parent), r)
end
local function label(props, parent)
	props.BackgroundTransparency = 1
	props.Font = props.Font or BODY
	props.TextColor3 = props.TextColor3 or W
	props.TextSize = props.TextSize or 16
	props.TextXAlignment = props.TextXAlignment or Enum.TextXAlignment.Left
	local l = new("TextLabel", props, parent)
	new("UIStroke", {Thickness = 1.6, Transparency = 0.45, Color = Color3.new(0, 0, 0)}, l)
	return l
end
local function button(props, parent, fn)
	props.BorderSizePixel = 0
	props.Font = props.Font or TITLE
	props.TextColor3 = props.TextColor3 or W
	props.TextSize = props.TextSize or 24
	props.BackgroundColor3 = props.BackgroundColor3 or Color3.fromRGB(120, 60, 200)
	props.AutoButtonColor = true
	local b = corner(new("TextButton", props, parent), 12)
	new("UIStroke", {Thickness = 2, Transparency = 0.6, Color = W, ApplyStrokeMode = Enum.ApplyStrokeMode.Border}, b)
	b.Activated:Connect(function()
		Fx.Sound("tick", 0.6, 1)
		fn()
	end)
	return b
end
local function tween(o, t, goal) TweenService:Create(o, TweenInfo.new(t, Enum.EasingStyle.Quad, Enum.EasingDirection.Out), goal):Play() end
local function U(xs, xo, ys, yo) return UDim2.new(xs, xo, ys, yo) end
local function pick(list) return list[math.random(1, #list)] end

local gui, overlay, hud, ui = nil, nil, nil, {}
local cards = {}
Hud.InMenu = true

-- ---------------------------------------------------------------- build
local function scaled(parent)
	local s = new("UIScale", {}, parent)
	local function fit()
		local v = camera.ViewportSize
		s.Scale = math.clamp(math.min(v.X / 1240, v.Y / 700), 0.55, 1.5)
	end
	camera:GetPropertyChangedSignal("ViewportSize"):Connect(fit)
	fit()
	return s
end

local function buildHud()
	-- wave and coins
	local run = frame({Position = U(0, 14, 0, 14), Size = U(0, 210, 0, 92)}, hud)
	ui.wave = label({Position = U(0, 14, 0, 6), Size = U(1, -20, 0, 30), Font = TITLE, TextSize = 27, Text = "WAVE 1"}, run)
	ui.coins = label({Position = U(0, 14, 0, 38), Size = U(0, 120, 0, 26), Font = TITLE, TextSize = 23, TextColor3 = GOLD, Text = "0"}, run)
	ui.mult = label({Position = U(1, -84, 0, 38), Size = U(0, 70, 0, 26), Font = TITLE, TextSize = 21, TextXAlignment = Enum.TextXAlignment.Right, Text = "x1.00"}, run)
	ui.banked = label({Position = U(0, 14, 0, 66), Size = U(1, -20, 0, 18), TextSize = 14, TextTransparency = 0.25, Text = "banked 0"}, run)
	ui.cards = new("Frame", {Position = U(0, 14, 0, 116), Size = U(0, 270, 0, 400), BackgroundTransparency = 1}, hud)
	new("UIListLayout", {Padding = UDim.new(0, 8), SortOrder = Enum.SortOrder.LayoutOrder}, ui.cards)

	-- weather and bonus objective
	local w = frame({AnchorPoint = Vector2.new(1, 0), Position = U(1, -14, 0, 14), Size = U(0, 210, 0, 56)}, hud)
	ui.weather = label({Position = U(0, 12, 0, 5), Size = U(1, -20, 0, 26), Font = TITLE, TextSize = 21, Text = "Clear"}, w)
	ui.forecast = label({Position = U(0, 12, 0, 31), Size = U(1, -20, 0, 18), TextSize = 14, TextColor3 = Color3.fromRGB(190, 215, 255), Text = ""}, w)
	local o = frame({AnchorPoint = Vector2.new(1, 0), Position = U(1, -14, 0, 78), Size = U(0, 210, 0, 62)}, hud)
	label({Position = U(0, 12, 0, 5), Size = U(1, -20, 0, 16), TextSize = 13, TextColor3 = GOLD, Font = TITLE, Text = "BONUS  +50% COINS"}, o)
	ui.objective = label({Position = U(0, 12, 0, 22), Size = U(1, -20, 0, 36), TextSize = 14, TextWrapped = true, TextYAlignment = Enum.TextYAlignment.Top, Text = ""}, o)
	ui.objectiveBox = o

	-- compass
	local c = frame({AnchorPoint = Vector2.new(0.5, 0), Position = U(0.5, 0, 0, 14), Size = U(0, 460, 0, 34), ClipsDescendants = true}, hud, 8)
	ui.compass, ui.marks = c, {}
	for _, r in ipairs(Map.Regions) do
		ui.marks[r] = label({AnchorPoint = Vector2.new(0.5, 0.5), Size = U(0, 90, 0, 24), Font = TITLE, TextSize = 17, TextColor3 = Map.Tint[r], TextXAlignment = Enum.TextXAlignment.Center, Text = string.upper(r)}, c)
	end
	ui.marks.Giant = label({AnchorPoint = Vector2.new(0.5, 0.5), Size = U(0, 70, 0, 24), Font = TITLE, TextSize = 17, TextColor3 = Color3.fromRGB(200, 130, 255), TextXAlignment = Enum.TextXAlignment.Center, Text = "GIANT"}, c)
	ui.marks.Danger = label({AnchorPoint = Vector2.new(0.5, 0.5), Size = U(0, 30, 0, 24), Font = TITLE, TextSize = 24, TextColor3 = Color3.fromRGB(255, 90, 70), TextXAlignment = Enum.TextXAlignment.Center, Text = "!"}, c)
	frame({AnchorPoint = Vector2.new(0.5, 0), Position = U(0.5, 0, 0, 0), Size = U(0, 3, 0, 8), BackgroundColor3 = GOLD, BackgroundTransparency = 0}, c, 2)
	ui.region = label({AnchorPoint = Vector2.new(0.5, 0), Position = U(0.5, 0, 0, 50), Size = U(0, 300, 0, 18), TextSize = 14, TextXAlignment = Enum.TextXAlignment.Center, Text = ""}, hud)

	-- health, stamina, cold, breath
	local v = frame({AnchorPoint = Vector2.new(0, 1), Position = U(0, 14, 1, -14), Size = U(0, 250, 0, 52)}, hud)
	local function bar(y, h, colour, parent, text)
		local back = frame({Position = U(0, 12, 0, y), Size = U(1, -24, 0, h), BackgroundColor3 = Color3.new(0, 0, 0), BackgroundTransparency = 0.45}, parent, 6)
		local fill = frame({Size = U(1, 0, 1, 0), BackgroundColor3 = colour, BackgroundTransparency = 0}, back, 6)
		local t = text and label({Size = U(1, 0, 1, 0), TextXAlignment = Enum.TextXAlignment.Center, TextSize = h - 3, Font = TITLE, Text = text}, back)
		return fill, t
	end
	ui.health, ui.healthText = bar(9, 20, Color3.fromRGB(80, 215, 105), v, "100")
	ui.stamina = bar(35, 8, Color3.fromRGB(255, 205, 70), v)
	local mid = new("Frame", {AnchorPoint = Vector2.new(0.5, 1), Position = U(0.5, 0, 1, -98), Size = U(0, 260, 0, 60), BackgroundTransparency = 1}, hud)
	ui.coldBox = frame({Size = U(1, 0, 0, 26)}, mid, 8)
	ui.cold = bar(5, 16, Color3.fromRGB(140, 215, 255), ui.coldBox, "FREEZING")
	ui.breathBox = frame({Position = U(0, 0, 0, 32), Size = U(1, 0, 0, 26)}, mid, 8)
	ui.breath = bar(5, 16, Color3.fromRGB(70, 150, 255), ui.breathBox, "BREATH")
	ui.safe = frame({AnchorPoint = Vector2.new(0.5, 1), Position = U(0.5, 0, 1, -66), Size = U(0, 190, 0, 30), BackgroundColor3 = Color3.fromRGB(20, 90, 50)}, hud, 8)
	label({Size = U(1, 0, 1, 0), Font = TITLE, TextSize = 17, TextColor3 = SAFE, TextXAlignment = Enum.TextXAlignment.Center, Text = "You are safe here"}, ui.safe)

	-- phase banner, bank button
	ui.banner = frame({AnchorPoint = Vector2.new(0.5, 0), Position = U(0.5, 0, 0, 82), Size = U(0, 330, 0, 62), Visible = false}, hud)
	ui.bannerTitle = label({Position = U(0, 0, 0, 5), Size = U(1, 0, 0, 32), Font = TITLE, TextSize = 28, TextXAlignment = Enum.TextXAlignment.Center, Text = ""}, ui.banner)
	ui.bannerText = label({Position = U(0, 0, 0, 37), Size = U(1, 0, 0, 18), TextSize = 14, TextXAlignment = Enum.TextXAlignment.Center, Text = ""}, ui.banner)
	ui.bank = button({AnchorPoint = Vector2.new(0.5, 0), Position = U(0.5, 0, 0, 152), Size = U(0, 330, 0, 50), BackgroundColor3 = Color3.fromRGB(200, 140, 20), TextSize = 20, Text = "", Visible = false}, hud, function() action:FireServer("Bank") end)

	ui.toast = label({AnchorPoint = Vector2.new(0.5, 0), Position = U(0.5, 0, 0, 212), Size = U(0, 600, 0, 34), Font = TITLE, TextSize = 25, TextXAlignment = Enum.TextXAlignment.Center, Text = "", TextTransparency = 1}, hud)
	ui.say = frame({AnchorPoint = Vector2.new(0.5, 1), Position = U(0.5, 0, 1, -14), Size = U(0, 560, 0, 34), Visible = false}, hud, 8)
	ui.sayText = label({Size = U(1, 0, 1, 0), RichText = true, TextSize = 17, TextXAlignment = Enum.TextXAlignment.Center, Text = ""}, ui.say)

	-- shop key
	ui.shopKey = button({AnchorPoint = Vector2.new(1, 0), Position = U(1, -14, 0, 148), Size = U(0, 100, 0, 34), TextSize = 17, Text = "SHOP (M)"}, hud, function() Hud.ToggleShop() end)

	-- refuge marker
	ui.pin = new("Frame", {AnchorPoint = Vector2.new(0.5, 0.5), Size = U(0, 150, 0, 74), BackgroundTransparency = 1, Visible = false}, overlay)
	ui.pinDot = frame({AnchorPoint = Vector2.new(0.5, 0.5), Position = U(0.5, 0, 0.5, 4), Size = U(0, 34, 0, 34), BackgroundColor3 = Color3.fromRGB(20, 90, 50), BackgroundTransparency = 0.1}, ui.pin, 17)
	new("UIStroke", {Thickness = 3, Color = SAFE}, ui.pinDot)
	ui.pinArrow = label({Size = U(1, 0, 1, 0), Font = TITLE, TextSize = 24, TextColor3 = SAFE, TextXAlignment = Enum.TextXAlignment.Center, Text = ">"}, ui.pinDot)
	ui.pinName = label({Position = U(0, 0, 0, 0), Size = U(1, 0, 0, 18), Font = TITLE, TextSize = 14, TextColor3 = SAFE, TextXAlignment = Enum.TextXAlignment.Center, Text = ""}, ui.pin)
	ui.pinDist = label({Position = U(0, 0, 1, -14), Size = U(1, 0, 0, 18), Font = TITLE, TextSize = 16, TextXAlignment = Enum.TextXAlignment.Center, Text = ""}, ui.pin)

	-- screen edges: red when hurt, white when freezing
	local function edges(colour)
		local list = {}
		for i, d in ipairs({{U(0, 0, 0, 0), U(1, 0, 0.24, 0), 90}, {U(0, 0, 0.76, 0), U(1, 0, 0.24, 0), 270}, {U(0, 0, 0, 0), U(0.16, 0, 1, 0), 0}, {U(0.84, 0, 0, 0), U(0.16, 0, 1, 0), 180}}) do
			local f = new("Frame", {Position = d[1], Size = d[2], BackgroundColor3 = colour, BorderSizePixel = 0, BackgroundTransparency = 1, ZIndex = 0}, overlay)
			new("UIGradient", {Rotation = d[3], Transparency = NumberSequence.new(0, 1)}, f)
			list[i] = f
		end
		return list
	end
	ui.red, ui.white = edges(Color3.fromRGB(225, 25, 20)), edges(Color3.fromRGB(225, 242, 255))
end

-- ---------------------------------------------------------------- menu, shop, results
local function page(title, w, h)
	local back = new("Frame", {Size = U(1, 0, 1, 0), BackgroundColor3 = Color3.new(0, 0, 0), BackgroundTransparency = 0.45, BorderSizePixel = 0, Visible = false, ZIndex = 5}, ui.pages)
	local p = frame({AnchorPoint = Vector2.new(0.5, 0.5), Position = U(0.5, 0, 0.5, 0), Size = U(0, w, 0, h), BackgroundTransparency = 0.08}, back, 18)
	new("UIStroke", {Thickness = 3, Color = Color3.fromRGB(130, 75, 210)}, p)
	scaled(p)
	label({Position = U(0, 0, 0, 14), Size = U(1, 0, 0, 40), Font = TITLE, TextSize = 34, TextXAlignment = Enum.TextXAlignment.Center, Text = title}, p)
	return back, p
end

local function buildPages()
	local shop, p = page("SHOP", 640, 500)
	ui.shop, ui.perks = shop, {}
	ui.shopCoins = label({Position = U(0, 0, 0, 54), Size = U(1, 0, 0, 24), TextSize = 18, TextColor3 = GOLD, TextXAlignment = Enum.TextXAlignment.Center, Text = ""}, p)
	for i, id in ipairs(Config.PerkOrder) do
		local perk = Config.Perks[id]
		local col, row = (i - 1) % 2, math.floor((i - 1) / 2)
		local f = frame({Position = U(0, 24 + col * 300, 0, 92 + row * 108), Size = U(0, 290, 0, 98), BackgroundColor3 = Color3.fromRGB(52, 38, 78), BackgroundTransparency = 0.1}, p)
		label({Position = U(0, 12, 0, 8), Size = U(1, -20, 0, 24), Font = TITLE, TextSize = 21, Text = perk.name}, f)
		label({Position = U(0, 12, 0, 33), Size = U(1, -20, 0, 18), TextSize = 14, TextTransparency = 0.15, Text = perk.text}, f)
		ui.perks[id] = button({Position = U(0, 12, 1, -38), Size = U(1, -24, 0, 30), TextSize = 17, Text = ""}, f, function()
			local owned = string.find("," .. (player:GetAttribute("Owned") or "") .. ",", "," .. id .. ",", 1, true)
			action:FireServer(owned and "Equip" or "Buy", id)
		end)
	end
	label({Position = U(0, 0, 1, -76), Size = U(1, 0, 0, 18), TextSize = 14, TextXAlignment = Enum.TextXAlignment.Center, Text = "Two perks can be worn at a time"}, p)
	button({AnchorPoint = Vector2.new(0.5, 1), Position = U(0.5, 0, 1, -14), Size = U(0, 180, 0, 38), TextSize = 20, Text = "CLOSE"}, p, function() Hud.ToggleShop(false) end)

	local result, r = page("", 560, 420)
	ui.result, ui.resultTitle = result, r:FindFirstChildOfClass("TextLabel")
	ui.resultLines = {}
	for i, y in ipairs({62, 94, 142, 178, 252, 400}) do
		ui.resultLines[i] = label({Position = U(0, 30, 0, y), Size = U(1, -60, 0, i == 2 and 44 or 30), TextSize = i == 1 and 23 or 18, Font = i == 1 and TITLE or BODY, TextWrapped = true, TextXAlignment = Enum.TextXAlignment.Center, Text = ""}, r)
	end
	local back = frame({Position = U(0, 60, 0, 296), Size = U(1, -120, 0, 18), BackgroundColor3 = Color3.new(0, 0, 0)}, r, 8)
	ui.xpFill = frame({Size = U(0, 0, 1, 0), BackgroundColor3 = Color3.fromRGB(165, 105, 255), BackgroundTransparency = 0}, back, 8)
	ui.again = button({AnchorPoint = Vector2.new(0.5, 1), Position = U(0.5, -100, 1, -22), Size = U(0, 250, 0, 54), BackgroundColor3 = Color3.fromRGB(50, 165, 80), Text = "RUN AGAIN"}, r, function()
		action:FireServer("Again")
		ui.again.Text = "GET READY..."
	end)
	button({AnchorPoint = Vector2.new(0.5, 1), Position = U(0.5, 145, 1, -22), Size = U(0, 170, 0, 54), Text = "SHOP"}, r, function() Hud.ToggleShop(true) end)

	-- title screen
	ui.menu = new("Frame", {Size = U(1, 0, 1, 0), BackgroundTransparency = 1, ZIndex = 4}, ui.pages)
	local m = new("Frame", {AnchorPoint = Vector2.new(0, 0.5), Position = U(0, 60, 0.5, 0), Size = U(0, 440, 0, 470), BackgroundTransparency = 1}, ui.menu)
	scaled(m)
	label({Size = U(1, 0, 0, 78), Font = TITLE, TextSize = 74, TextColor3 = Color3.fromRGB(205, 140, 255), Text = "POTION"}, m)
	label({Position = U(0, 0, 0, 70), Size = U(1, 0, 0, 78), Font = TITLE, TextSize = 74, TextColor3 = GOLD, Text = "GIANT"}, m)
	label({Position = U(0, 2, 0, 152), Size = U(1, 0, 0, 50), TextSize = 18, TextWrapped = true, TextYAlignment = Enum.TextYAlignment.Top, Text = "He throws potions. The island pays for it.\nWatch the bottle, run for the right refuge."}, m)
	ui.play = button({Position = U(0, 0, 0, 220), Size = U(0, 300, 0, 72), BackgroundColor3 = Color3.fromRGB(50, 165, 80), TextSize = 38, Text = "PLAY"}, m, function()
		action:FireServer("Play")
		ui.play.Text = "JOINING..."
	end)
	button({Position = U(0, 0, 0, 304), Size = U(0, 300, 0, 50), TextSize = 25, Text = "SHOP"}, m, function() Hud.ToggleShop(true) end)
	ui.menuStats = label({Position = U(0, 2, 0, 366), Size = U(1, 0, 0, 60), TextSize = 17, TextYAlignment = Enum.TextYAlignment.Top, Text = ""}, m)
end

function Hud.Init(stateFolder, actionEvent, effects)
	state, action, Fx = stateFolder, actionEvent, effects
	-- Roblox's own health bar and player list would sit on top of ours; the chat moves to the free corner.
	local core = game:GetService("StarterGui")
	pcall(function() core:SetCoreGuiEnabled(Enum.CoreGuiType.Health, false) end)
	pcall(function() core:SetCoreGuiEnabled(Enum.CoreGuiType.PlayerList, false) end)
	pcall(function()
		local chat = game:GetService("TextChatService").ChatWindowConfiguration
		chat.HorizontalAlignment, chat.VerticalAlignment = Enum.HorizontalAlignment.Right, Enum.VerticalAlignment.Bottom
		chat.HeightScale, chat.WidthScale = 0.5, 0.8
		if UserInput.TouchEnabled and not UserInput.KeyboardEnabled then chat.Enabled = false end
	end)
	local holder = player:WaitForChild("PlayerGui")
	overlay = new("ScreenGui", {Name = "Overlay", IgnoreGuiInset = true, ResetOnSpawn = false, ZIndexBehavior = Enum.ZIndexBehavior.Sibling, DisplayOrder = 1}, holder)
	gui = new("ScreenGui", {Name = "Game", ResetOnSpawn = false, ZIndexBehavior = Enum.ZIndexBehavior.Sibling, DisplayOrder = 2}, holder)
	local top = new("ScreenGui", {Name = "Pages", IgnoreGuiInset = true, ResetOnSpawn = false, ZIndexBehavior = Enum.ZIndexBehavior.Sibling, DisplayOrder = 3}, holder)
	ui.pages = top
	hud = new("Frame", {BackgroundTransparency = 1, Visible = false}, gui)
	local s = scaled(hud)
	local function size() hud.Size = UDim2.fromScale(1 / s.Scale, 1 / s.Scale) end
	s:GetPropertyChangedSignal("Scale"):Connect(size)
	size()
	buildHud()
	buildPages()
end

-- ---------------------------------------------------------------- small public things
function Hud.ToggleShop(on)
	if on == nil then on = not ui.shop.Visible end
	ui.shop.Visible = on
end
function Hud.ModalOpen() return ui.shop.Visible or ui.result.Visible or Hud.InMenu end

local toastN = 0
function Hud.Toast(text, colour)
	toastN = toastN + 1
	local n = toastN
	local edge = ui.toast:FindFirstChildOfClass("UIStroke")
	ui.toast.Text, ui.toast.TextColor3, ui.toast.TextTransparency, edge.Transparency = text, colour or W, 0, 0.45
	task.delay(2.6, function()
		if n ~= toastN then return end
		tween(ui.toast, 0.5, {TextTransparency = 1})
		tween(edge, 0.5, {Transparency = 1})
	end)
end
local sayN = 0
function Hud.Say(text)
	sayN = sayN + 1
	local n = sayN
	ui.say.Visible, ui.sayText.Text = true, '<font color="#C88CFF"><b>GIANT:</b></font>  <i>' .. text .. "</i>"
	task.delay(5, function() if n == sayN then ui.say.Visible = false end end)
end
local hurt = 0
function Hud.Hurt(amount) hurt = math.min(1, math.max(hurt, 0.25 + amount / 90)) end

function Hud.Spawned()
	ui.result.Visible, ui.shop.Visible, ui.menu.Visible = false, false, false
	ui.play.Text, ui.again.Text = "PLAY", "RUN AGAIN"
	Hud.InMenu = false
	hud.Visible = true
	hurt = 0
end

local CAUSE = {Pit = "You fell into the giant's potion pool.", Sea = "The sea is no way out.", Fall = "You fell."}
function Hud.Result(r)
	local p = r.kind and Config.Potions[r.kind]
	ui.resultTitle.Text = r.record and "NEW RECORD!" or "WAVE " .. r.wave
	local l = ui.resultLines
	l[1].Text = p and ("Killed by " .. string.lower(p.name)) or CAUSE[r.kind or "Fall"] or "You died."
	l[1].TextColor3 = p and p.color:Lerp(W, 0.35) or W
	l[2].Text = p and p.tip or "Keep to the ground between the pit and the beach."
	l[3].Text = r.potions .. (r.potions == 1 and " potion" or " potions") .. " survived, best wave " .. r.best
	l[4].Text, l[4].TextColor3 = "Coins kept: " .. r.kept .. "     lost: " .. r.lost, GOLD
	l[6].Text = ""
	local from = Config.LevelXp[r.level] or 0
	if r.nextXp then
		local unlock
		for _, k in ipairs(Config.Order) do if Config.Potions[k].level == r.level + 1 then unlock = Config.Potions[k].name end end
		l[5].Text = "Level " .. r.level .. ": " .. (r.nextXp - r.xp) .. (r.nextXp - r.xp == 1 and " more potion" or " more potions") .. " to level " .. (r.level + 1) .. ((unlock and not Config.UNLOCK_ALL) and (" (" .. unlock .. ")") or "")
		ui.xpFill.Size = U(0, 0, 1, 0)
		tween(ui.xpFill, 1, {Size = U(math.clamp((r.xp - from) / (r.nextXp - from), 0, 1), 0, 1, 0)})
	else
		l[5].Text = "Level " .. r.level .. ", the highest there is"
		ui.xpFill.Size = U(1, 0, 1, 0)
	end
	task.delay(1.2, function() ui.result.Visible = not Hud.InMenu and not player:GetAttribute("Alive") end)
end

-- ---------------------------------------------------------------- cards, guide
local function card(node)
	local c = cards[node]
	if c then return c end
	local kind = node:GetAttribute("Type")
	local p = Config.Potions[kind]
	local f = frame({Size = U(0, 262, 0, 74)}, ui.cards)
	frame({Size = U(0, 7, 1, 0), BackgroundColor3 = p.color, BackgroundTransparency = 0}, f, 4)
	c = {frame = f, kind = kind, p = p,
		name = label({Position = U(0, 18, 0, 5), Size = U(0, 150, 0, 24), Font = TITLE, TextSize = 21, TextColor3 = p.color:Lerp(W, 0.3), Text = ""}, f),
		time = label({Position = U(1, -96, 0, 5), Size = U(0, 86, 0, 24), Font = TITLE, TextSize = 18, TextXAlignment = Enum.TextXAlignment.Right, Text = ""}, f),
		text = label({Position = U(0, 18, 0, 29), Size = U(1, -28, 0, 34), TextSize = 14, TextWrapped = true, TextYAlignment = Enum.TextYAlignment.Top, Text = ""}, f)}
	local back = frame({Position = U(0, 18, 1, -9), Size = U(1, -28, 0, 4), BackgroundColor3 = Color3.new(0, 0, 0)}, f, 2)
	c.bar = frame({Size = U(1, 0, 1, 0), BackgroundColor3 = p.color, BackgroundTransparency = 0}, back, 2)
	cards[node] = c
	return c
end

-- Is he out of this potion's reach where he stands right now?
local function safeFrom(kind, env)
	if kind == "Blue" then return env.feet.Y > Map.FLOOD_TOP + 1 end
	if kind == "Green" then return env.head.Y > Map.ACID_TOP + 3 end
	if kind == "White" then return env.roof or env.circle end
	if kind == "Yellow" or kind == "Orange" or kind == "Teal" then return env.roof end
	if kind == "Red" then return env.circle or (env.region ~= "Forest" and env.region ~= "Village" and not env.fire) end
	return env.circle or (state:GetAttribute("Quake") ~= "" and state:GetAttribute("Quake") ~= env.region)
end

local beacon
local function guide(env, threats)
	local best, cost
	for _, t in ipairs(threats) do
		if not safeFrom(t.kind, env) then
			for _, r in ipairs(Map.Refuges) do
				if Planner.Protects(r.kind, t.kind) then
					local d = Map.Flat(env.feet, r.pos) + (t.left or 0) * 2
					for _, o in ipairs(threats) do
						if o ~= t and not Planner.Survives(r, o.kind) then d = d + 250 end
					end
					if not cost or d < cost then best, cost = r, d end
				end
			end
		end
	end
	return best
end

local function placePin(r, env)
	local goal = r.pos + Vector3.new(0, 6, 0)
	local v, on = camera:WorldToViewportPoint(goal)
	local size = camera.ViewportSize
	local x, y = v.X, v.Y
	if v.Z < 0 then x, y = size.X - x, size.Y * 0.8 end
	local margin = 90
	local inside = on and x > margin and x < size.X - margin and y > margin + 150 and y < size.Y - margin
	x, y = math.clamp(x, margin, size.X - margin), math.clamp(y, math.min(margin + 150, size.Y * 0.4), size.Y - margin - 30)
	ui.pin.Position = UDim2.fromOffset(x, y)
	ui.pinArrow.Text = inside and "v" or (x < size.X / 2 and "<" or ">")
	ui.pinName.Text = Config.RefugeNames[r.kind]
	ui.pinDist.Text = math.floor(Map.Flat(env.feet, r.pos) / 3 + 0.5) .. " m"
	if not beacon then beacon = Fx.Part(Vector3.new(260, 5, 5), CFrame.new(0, -900, 0), SAFE, Enum.Material.Neon, 0.72, Enum.PartType.Cylinder) end
	local far = Map.Flat(env.feet, r.pos) > 45
	beacon.CFrame = far and CFrame.new(r.pos + Vector3.new(0, 130, 0)) * CFrame.Angles(0, 0, math.rad(90)) or CFrame.new(0, -900, 0)
end

local function setBar(f, v) f.Size = U(math.clamp(v, 0, 1), 0, 1, 0) end

-- env: {feet, head, roof, circle, fire, region, health, stamina} or nil while dead; telling: the raised bottle's node
function Hud.Step(dt, now, env)
	local phase, left = state:GetAttribute("Phase"), math.max(0, (state:GetAttribute("PhaseEnds") or 0) - now)
	local unbanked = player:GetAttribute("Unbanked") or 0
	ui.wave.Text = "WAVE " .. math.max(1, state:GetAttribute("Wave") or 1)
	ui.coins.Text = "+" .. unbanked
	ui.mult.Text = string.format("x%.2f", player:GetAttribute("Mult") or 1)
	ui.banked.Text = "banked " .. (player:GetAttribute("Coins") or 0)
	ui.weather.Text = state:GetAttribute("Weather") or ""
	local nextKind = state:GetAttribute("NextWeather") or ""
	ui.forecast.Text = nextKind ~= "" and ("next: " .. nextKind .. " in " .. math.max(0, math.ceil((state:GetAttribute("WeatherAt") or 0) - now)) .. " s") or ""
	ui.objective.Text = state:GetAttribute("Objective") or ""
	ui.objectiveBox.Visible = phase == "Wave" or phase == "Calm"
	ui.objective.TextColor3 = player:GetAttribute("ObjectiveDone") and SAFE or W

	-- banner
	local title, text
	if phase == "Countdown" then title, text = "GET READY  " .. math.ceil(left), "The giant is choosing a potion..."
	elseif phase == "Calm" then title, text = "CALM  " .. math.ceil(left), "Wave survived. Catch your breath."
	elseif phase == "Over" or phase == "Lobby" then title, text = "", "" end
	ui.banner.Visible = title ~= nil and title ~= ""
	ui.bannerTitle.Text, ui.bannerText.Text = title or "", text or ""
	ui.bannerTitle.TextColor3 = phase == "Calm" and SAFE or GOLD
	ui.bank.Visible = phase == "Calm" and unbanked > 0 and env ~= nil
	if ui.bank.Visible then ui.bank.Text = (UserInput.KeyboardEnabled and "[B]  " or "") .. "BANK " .. unbanked .. " COINS  (multiplier resets)" end

	-- potion cards
	for node, c in pairs(cards) do
		if node.Parent == nil then
			c.frame:Destroy()
			cards[node] = nil
		end
	end
	local threats, danger = {}, nil
	for i, node in ipairs(state.Potions:GetChildren()) do
		local release, land, ends = node:GetAttribute("ReleaseAt"), node:GetAttribute("LandAt"), node:GetAttribute("EndAt")
		if node:GetAttribute("Type") and release and land and ends then
			local c = card(node)
			local w = Config.Weather[state:GetAttribute("Weather")]
			local hidden = now < release and w and w.hideColour and camera.CFrame.Position.Magnitude > w.hideColour
			c.frame.LayoutOrder = i
			c.name.Text = hidden and "???" or c.p.name
			c.text.Text = hidden and "The fog hides the colour of the bottle" or c.p.advice
			local target = node:GetAttribute("Target")
			if now < land then
				c.time.Text = string.format("%.1f s", land - now)
				setBar(c.bar, (land - now) / math.max(0.1, land - (node:GetAttribute("StartAt") or land - 5)))
				danger = target
			else
				c.time.Text = math.ceil(ends - now) .. " s"
				setBar(c.bar, (ends - now) / (ends - land))
			end
			if not hidden then threats[#threats + 1] = {kind = c.kind, left = math.max(0, land - now)} end
		end
	end

	-- refuge marker and "safe" tag
	local goal = env and guide(env, threats)
	Hud.Goal = goal and goal.pos or Hud.Goal
	ui.pin.Visible = goal ~= nil and not ui.result.Visible
	ui.safe.Visible = env ~= nil and #threats > 0 and goal == nil
	if goal then placePin(goal, env) elseif beacon then beacon.CFrame = CFrame.new(0, -900, 0) end

	-- compass
	local look = camera.CFrame.LookVector
	local face, from = math.deg(math.atan2(look.X, look.Z)), camera.CFrame.Position
	local function mark(l, p)
		local d = (face - math.deg(math.atan2(p.X - from.X, p.Z - from.Z)) + 180) % 360 - 180
		l.Visible = math.abs(d) < 75
		l.Position = U(0.5, d * 3.4, 0.5, 2)
	end
	for _, r in ipairs(Map.Regions) do mark(ui.marks[r], Map.Point(r, 270)) end
	mark(ui.marks.Giant, Vector3.zero)
	if danger then mark(ui.marks.Danger, danger) else ui.marks.Danger.Visible = false end
	ui.region.Text = env and (Map.Radius(env.feet) < Map.ROAD and "RING ROAD" or string.upper(env.region)) .. "   height " .. math.floor(env.feet.Y / 3 + 0.5) .. " m" or ""

	-- bars and edges
	local health = env and env.health or 0
	setBar(ui.health, health / 100)
	ui.healthText.Text = tostring(math.ceil(health))
	ui.health.BackgroundColor3 = Color3.fromRGB(230, 60, 50):Lerp(Color3.fromRGB(80, 215, 105), math.clamp((health - 15) / 60, 0, 1))
	setBar(ui.stamina, env and env.stamina or 0)
	local cold, breath = player:GetAttribute("Cold") or 0, player:GetAttribute("Breath") or 1
	ui.coldBox.Visible, ui.breathBox.Visible = cold > 0.02 and env ~= nil, breath < 0.98 and env ~= nil
	setBar(ui.cold, cold)
	setBar(ui.breath, breath)
	hurt = math.max(0, hurt - dt * 1.3)
	local low = env and health < 30 and (0.25 + 0.2 * math.sin(now * 6)) * (1 - health / 30) or 0
	for _, f in ipairs(ui.red) do f.BackgroundTransparency = 1 - math.min(0.75, math.max(hurt * 0.7, low)) end
	for _, f in ipairs(ui.white) do f.BackgroundTransparency = 1 - cold * 0.6 end

	if ui.shop.Visible then
		ui.shopCoins.Text = (player:GetAttribute("Coins") or 0) .. " coins banked"
		local owned, worn = "," .. (player:GetAttribute("Owned") or "") .. ",", "," .. (player:GetAttribute("Equipped") or "") .. ","
		for id, b in pairs(ui.perks) do
			local has, on = string.find(owned, "," .. id .. ",", 1, true), string.find(worn, "," .. id .. ",", 1, true)
			local price = Config.Perks[id].price
			b.Text = on and "WEARING (tap to take off)" or has and "WEAR" or ("BUY  " .. price)
			b.BackgroundColor3 = on and Color3.fromRGB(50, 150, 80) or has and Color3.fromRGB(90, 80, 160) or (player:GetAttribute("Coins") or 0) >= price and Color3.fromRGB(200, 140, 20) or Color3.fromRGB(80, 74, 90)
		end
	end
	if Hud.InMenu then
		ui.menuStats.Text = "Level " .. (player:GetAttribute("Level") or 1) .. "     Best wave " .. (player:GetAttribute("Best") or 0) .. "     Coins " .. (player:GetAttribute("Coins") or 0) ..
			"\nShift: sprint     M: shop     B: bank coins"
	end
	if not env and not Hud.InMenu and phase ~= "Over" and phase ~= "Lobby" and ui.result.Visible then ui.again.Text = ui.again.Text == "GET READY..." and "BACK NEXT BREAK" or ui.again.Text end
end

return Hud
