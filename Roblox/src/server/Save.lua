-- Coins, XP, records and perks. Uses DataStores when the game is published; in an unpublished test place it just remembers
-- them until the server closes.
local DataStoreService = game:GetService("DataStoreService")
local Save = {}
local store
pcall(function() store = DataStoreService:GetDataStore("PotionGiant_v1") end)

local data = {}        -- [player] = table
local loaded = {}      -- [player] = true when the saved data really arrived (never overwrite a save we could not read)

local function fresh() return {coins = 0, xp = 0, best = 0, survived = 0, runs = 0, owned = {}, equipped = {}, deaths = {}} end

local function try(fn)
	for attempt = 1, 3 do
		local ok, result = pcall(fn)
		if ok then return true, result end
		if game.PlaceId == 0 then return false end
		task.wait(attempt)
	end
	return false
end

function Save.Load(player)
	local d, ok, got = fresh(), false, nil
	if store then ok, got = try(function() return store:GetAsync("p" .. player.UserId) end) end
	if ok and type(got) == "table" then
		for k in pairs(d) do if type(got[k]) == type(d[k]) then d[k] = got[k] end end
	end
	if player.Parent == nil then return d end
	data[player], loaded[player] = d, ok
	return d
end

function Save.Get(player) return data[player] end

function Save.Store(player)
	local d = data[player]
	if not d or not store or not loaded[player] then return end
	try(function() store:SetAsync("p" .. player.UserId, d) end)
end

function Save.Forget(player)
	Save.Store(player)
	data[player], loaded[player] = nil, nil
end

return Save
