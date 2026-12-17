-- Everything that costs Robux: who owns which pass, and coin packs. The ids and prices are in shared/Config.
local Market = game:GetService("MarketplaceService")
local Players = game:GetService("Players")
local RunService = game:GetService("RunService")
local Config = require(game:GetService("ReplicatedStorage").Shared.Config)
local Save = require(script.Parent.Save)

local Passes = {}
local owned = {}            -- [player] = {[pass] = true}
local onChange, onCoins

-- The owner of the experience (and whoever tests it in Studio) has the admin panel without buying it.
function Passes.IsOwner(player)
	if game.CreatorType == Enum.CreatorType.User and player.UserId == game.CreatorId then return true end
	return RunService:IsStudio()
end

function Passes.Has(player, id)
	if owned[player] and owned[player][id] then return true end
	return Passes.IsOwner(player) and (id == "Admin" or not RunService:IsStudio())
end

function Passes.List(player)
	local list = {}
	for _, id in ipairs(Config.PassOrder) do if Passes.Has(player, id) then list[#list + 1] = id end end
	return table.concat(list, ",")
end

-- Asks Roblox again. A failed request keeps what we knew.
function Passes.Refresh(player)
	local mine = owned[player] or {}
	owned[player] = mine
	for _, id in ipairs(Config.PassOrder) do
		local pass = Config.Passes[id]
		if pass.id > 0 then
			local ok, has = pcall(function() return Market:UserOwnsGamePassAsync(player.UserId, pass.id) end)
			if ok then mine[id] = has or nil end
		end
	end
	if not player.Parent then owned[player] = nil return end
	onChange(player)
end

function Passes.Forget(player) owned[player] = nil end

function Passes.Init(changed, coins)
	onChange, onCoins = changed, coins
	Market.PromptGamePassPurchaseFinished:Connect(function(player, passId, bought)
		if not bought then return end
		for id, pass in pairs(Config.Passes) do
			if pass.id == passId and owned[player] then
				owned[player][id] = true
				onChange(player, id)
			end
		end
	end)
	-- Coin packs. The receipt is stored together with the coins, so a pack is paid out exactly once.
	Market.ProcessReceipt = function(info)
		local later, done = Enum.ProductPurchaseDecision.NotProcessedYet, Enum.ProductPurchaseDecision.PurchaseGranted
		local player, pack = Players:GetPlayerByUserId(info.PlayerId), nil
		for _, p in ipairs(Config.CoinPacks) do if p.id == info.ProductId then pack = p end end
		if not player or not pack then return later end
		while player.Parent and not player:GetAttribute("Loaded") do task.wait(0.2) end
		local d = Save.Get(player)
		if not player.Parent or not d then return later end
		if not Save.Safe(player) and not RunService:IsStudio() then return later end
		if not table.find(d.receipts, info.PurchaseId) then
			table.insert(d.receipts, info.PurchaseId)
			while #d.receipts > 60 do table.remove(d.receipts, 1) end
			d.coins = d.coins + pack.coins
			onCoins(player, pack.coins)
		end
		if Save.Store(player) or RunService:IsStudio() then return done end
		return later
	end
end

return Passes
