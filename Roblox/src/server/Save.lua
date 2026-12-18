-- Coins, XP, records, perks, trails and purchase receipts. Uses DataStores when the game is published; in an unpublished test
-- place it just remembers them until the server closes. A save belongs to one server at a time (the lock), so somebody who
-- hops servers can never lose coins he paid for.
local DataStoreService = game:GetService("DataStoreService")
local RunService = game:GetService("RunService")
local Save = {}
local store
pcall(function() store = DataStoreService:GetDataStore("PotionGiant_v1") end)

local LOCK = 150       -- seconds until the lock of a crashed server is ignored
local data = {}        -- [player] = table
local loaded = {}      -- [player] = true when the saved data really arrived (never overwrite a save we could not read)

local function fresh()
	return {coins = 0, xp = 0, best = 0, survived = 0, runs = 0, owned = {}, equipped = {}, deaths = {}, trails = {}, trail = "", receipts = {}, taught = false}
end

local function key(player) return "p" .. player.UserId end

local function unlock(player)
	pcall(function()
		store:UpdateAsync(key(player), function(old)
			if type(old) ~= "table" or not old.lock or old.lock.job ~= game.JobId then return nil end
			old.lock = nil
			return old
		end)
	end)
end

function Save.Load(player)
	local d, ok, got = fresh(), false, nil
	if store and game.PlaceId ~= 0 then
		for attempt = 1, 9 do
			local busy = false
			local fine, result = pcall(function()
				return store:UpdateAsync(key(player), function(old)
					old = type(old) == "table" and old or fresh()
					local lock = old.lock
					busy = lock ~= nil and lock.job ~= game.JobId and os.time() - lock.at < LOCK and attempt < 9
					if busy then return nil end
					old.lock = {job = game.JobId, at = os.time()}
					return old
				end)
			end)
			if fine and not busy then
				ok, got = true, result
				break
			end
			if not fine then
				warn("[PG] save not loaded: " .. tostring(result))
				if RunService:IsStudio() then break end
			end
			if not player.Parent then return d end
			task.wait(fine and 3 or math.min(attempt, 4))
		end
	end
	if ok and type(got) == "table" then
		for k in pairs(d) do if type(got[k]) == type(d[k]) then d[k] = got[k] end end
	end
	if player.Parent == nil then
		if ok then unlock(player) end
		return d
	end
	data[player], loaded[player] = d, ok
	return d
end

function Save.Get(player) return data[player] end
function Save.Safe(player) return loaded[player] == true end

-- Returns true when the data really reached the store.
function Save.Store(player, release)
	local d = data[player]
	if not d or not store or not loaded[player] then return false end
	for attempt = 1, 3 do
		local stolen = false
		local ok, err = pcall(function()
			store:UpdateAsync(key(player), function(old)
				stolen = type(old) == "table" and old.lock ~= nil and old.lock.job ~= game.JobId
				if stolen then return nil end
				local out = {}
				for k, v in pairs(d) do out[k] = v end
				if not release then out.lock = {job = game.JobId, at = os.time()} end
				return out
			end)
		end)
		if ok then return not stolen end
		warn("[PG] save failed: " .. tostring(err))
		task.wait(attempt)
	end
	return false
end

function Save.Forget(player)
	Save.Store(player, true)
	data[player], loaded[player] = nil, nil
end

-- Nothing is lost when a server crashes: everybody is saved once a minute, which also keeps the lock alive.
task.spawn(function()
	while true do
		task.wait(60)
		for player in pairs(loaded) do
			if player.Parent and loaded[player] then task.spawn(Save.Store, player) end
		end
	end
end)

return Save
