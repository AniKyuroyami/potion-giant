local RS, Rep, Stats, Players = game:GetService("RunService"), game:GetService("ReplicatedStorage"), game:GetService("Stats"), game:GetService("Players")
local action, state = Rep:WaitForChild("Action"), Rep:WaitForChild("State")
local me = Players.LocalPlayer
local lua0, lua, frames = 0, {}, {}
RS:BindToRenderStep("BenchA", Enum.RenderPriority.Camera.Value - 1, function() lua0 = os.clock() end)
RS:BindToRenderStep("BenchB", Enum.RenderPriority.Camera.Value + 2, function(dt) lua[#lua + 1] = os.clock() - lua0 frames[#frames + 1] = dt end)
local names = {"RenderCPUFrameTime", "RenderGPUFrameTime", "FrameTime", "HeartbeatTime", "PhysicsStepTime", "SceneDrawcallCount", "SceneTriangleCount", "ShadowsDrawcallCount", "ShadowsTriangleCount", "InstanceCount", "PrimitivesCount", "MovingPrimitivesCount"}
local function pct(t, q) table.sort(t) return t[math.max(1, math.ceil(#t * q))] or 0 end
local function measure(name, seconds)
	lua, frames = {}, {}
	local sum, n = {}, 0
	local t = os.clock()
	while os.clock() - t < seconds do
		n = n + 1
		for _, k in ipairs(names) do pcall(function() sum[k] = (sum[k] or 0) + Stats[k] end) end
		task.wait(0.1)
	end
	local out = {}
	for _, k in ipairs(names) do if sum[k] then local v = sum[k] / n out[#out + 1] = k .. "=" .. (v < 1 and string.format("%.5f", v) or string.format("%.1f", v)) end end
	print(string.format("[BENCH] %-9s fps=%.1f worst1%%=%.1fms lua=%.3fms lua95=%.3fms | %s", name, #frames / seconds, pct(frames, 0.99) * 1000, pct(lua, 0.5) * 1000, pct(lua, 0.95) * 1000, table.concat(out, " ")))
end
repeat task.wait(0.5) until me:GetAttribute("Loaded") and state:GetAttribute("Phase") ~= "Loading"
task.wait(8)
measure("menu", 6)
action:FireServer("Play")
repeat task.wait(0.2) until me.Character and me.Character:FindFirstChild("HumanoidRootPart")
action:FireServer("Test", "H") action:FireServer("Test", "G")
task.wait(8)
measure("calm", 6)
for _, s in ipairs({{"fire", 1, 11}, {"flood", 2, 12}, {"lightning", 3, 7}, {"acid", 4, 12}, {"blizzard", 5, 10}, {"quake", 6, 8}, {"meteors", 7, 8}, {"tornado", 8, 10}}) do
	action:FireServer("Test", s[2])
	task.wait(s[3])
	measure(s[1], 7)
	action:FireServer("Test", "J")
	task.wait(3)
end
print("[BENCH] done")
