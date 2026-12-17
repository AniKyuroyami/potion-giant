-- The giant: turns, breathes, raises the bottle for the tell, winds up and throws. Drawn by every client for itself.
local Config = require(game:GetService("ReplicatedStorage").Shared.Config)
local Giant = {}

local SHOULDER = Vector3.new(-16.5, 79.5, 0)
local BOTTLE = Vector3.new(-45, 138, 15.6)
local IDLE, RAISED, BACK, DOWN = 58, 0, -20, 92          -- arm angles in degrees: 0 = straight up as modelled

local groups, all, cfs = {}, {}, {}
local glass = {}
local arm, yaw, yawSpeed = IDLE, 0, 0
local base, armCF = CFrame.new(), CFrame.new()
local colour, inHand = nil, true
local throwAt = -10
local stomp = 0

function Giant.Init()
	local model = workspace:WaitForChild("Giant")
	for _, name in ipairs({"Body", "Arm", "Bottle"}) do
		local list = {}
		for _, p in ipairs(model:WaitForChild(name):GetChildren()) do
			if p:IsA("BasePart") then
				list[#list + 1] = {part = p, cf = p.CFrame, t = p.Transparency}
				all[#all + 1] = p
				if name == "Bottle" and (p.Name == "Glass" or p.Name == "Liquid") then glass[#glass + 1] = p end
			end
		end
		groups[name] = list
	end
	cfs = table.create(#all)
	Giant.Colour(nil)
end

function Giant.Colour(c)
	colour = c
	for _, p in ipairs(glass) do p.Color = c or Color3.fromRGB(70, 60, 85) end
end

function Giant.Hold(visible)
	if inHand == visible then return end
	inHand = visible
	for _, e in ipairs(groups.Bottle) do e.part.Transparency = visible and e.t or 1 end
end

function Giant.BottlePosition() return (armCF * CFrame.new(BOTTLE)).Position end
function Giant.Stomp() stomp = 1 end
function Giant.Throw() throwAt = os.clock() end

local function approach(a, b, rate, dt) return a + (b - a) * (1 - math.exp(-rate * dt)) end

-- look: point he faces; tell: 0..1 while a bottle is raised, nil otherwise.
function Giant.Step(dt, look, tell)
	local t = os.clock()
	local want = math.deg(math.atan2(look.X, look.Z))
	local diff = (want - yaw + 180) % 360 - 180
	yawSpeed = approach(yawSpeed, math.clamp(diff * 2.6, -110, 110), 6, dt)
	yaw = yaw + yawSpeed * dt
	local since = t - throwAt
	local target, rate = IDLE + math.sin(t * 0.9) * 3, 3
	if since < 0.28 then
		target, rate = DOWN, 16
	elseif since < 0.9 then
		target, rate = DOWN, 6
	elseif tell then
		target, rate = tell > 0.78 and BACK or RAISED + math.sin(t * 2.4) * 2, tell > 0.78 and 7 or 5
	end
	arm = approach(arm, target, rate, dt)
	local lean = since < 0.9 and 7 * math.sin(math.min(1, since / 0.9) * math.pi) or (tell and tell > 0.78 and -4 or 0)
	stomp = math.max(0, stomp - dt * 1.4)
	base = CFrame.new(0, math.abs(math.sin(stomp * 9)) * stomp * 5, 0) * CFrame.Angles(0, math.rad(yaw), 0)
		* CFrame.Angles(math.rad(lean + math.sin(t * 1.1) * 0.8), 0, math.rad(math.sin(t * 0.7) * 1.1))
	armCF = base * CFrame.new(SHOULDER) * CFrame.Angles(math.rad(arm), 0, math.rad(math.sin(t * 1.3) * 1.5)) * CFrame.new(-SHOULDER)
	local n = 0
	for _, name in ipairs({"Body", "Arm", "Bottle"}) do
		local at = name == "Body" and base or armCF
		for _, e in ipairs(groups[name]) do
			n = n + 1
			cfs[n] = at * e.cf
		end
	end
	workspace:BulkMoveTo(all, cfs, Enum.BulkMoveMode.FireCFrameChanged)
end

return Giant
