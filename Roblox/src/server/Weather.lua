-- The weather chain. The current state, the forecast and its effect on the rules live here; every client draws it.
local Config = require(game:GetService("ReplicatedStorage").Shared.Config)
local Weather = {}
local rng = Random.new()
local state                       -- folder whose attributes every client sees
local current, nextKind, changeAt = "Clear", nil, 0
local allowed = function() return true end

function Weather.Init(folder, isAllowed)
	state = folder
	allowed = isAllowed or allowed
	Weather.Reset()
end

local function publish()
	state:SetAttribute("Weather", current)
	state:SetAttribute("NextWeather", nextKind or "")
	state:SetAttribute("WeatherAt", changeAt)
end

function Weather.Reset()
	current = rng:NextNumber() < 0.6 and "Clear" or "Overcast"
	nextKind, changeAt = nil, workspace:GetServerTimeNow() + rng:NextNumber(35, 60)
	publish()
end

function Weather.Force(kind)
	current, nextKind, changeAt = kind, nil, workspace:GetServerTimeNow() + 60
	publish()
end

local function pick()
	local options, total = {}, 0
	for _, o in ipairs(Config.WeatherNext[current]) do
		if allowed(o[1]) then
			options[#options + 1] = o
			total = total + o[2]
		end
	end
	if #options == 0 then return "Overcast" end
	local roll = rng:NextNumber() * total
	for _, o in ipairs(options) do
		roll = roll - o[2]
		if roll <= 0 then return o[1] end
	end
	return options[#options][1]
end

function Weather.Step()
	if not state then return end            -- the island is still being built
	local now = workspace:GetServerTimeNow()
	if not nextKind and now > changeAt - 15 then
		nextKind = pick()
		publish()
	end
	if now > changeAt then
		current, nextKind = nextKind or pick(), nil
		changeAt = now + rng:NextNumber(45, 90)
		publish()
	end
end

function Weather.Kind() return current end
function Weather.Rules() return Config.Weather[current] end

return Weather
