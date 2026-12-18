-- The first lesson: one thing at a time, learned by doing it in the real game. This file only decides what to say;
-- Main feeds it and Hud draws it. No Roblox calls in here, so test_logic.lua can play through it.
local Coach = {}

Coach.Order = {"move", "run", "watch", "refuge", "survive", "bank", "camp"}
Coach.WATCH, Coach.BANK, Coach.CAMP, Coach.GO = 3.5, 9, 8, 6        -- seconds to read the cards that nothing has to be done for
local WALK, RUN, PRAISE = 20, 1.2, 0.8               -- studs to walk, seconds to run, seconds of "well done"

local number = {}
for i, id in ipairs(Coach.Order) do number[id] = i end

-- ready: he knows the controls, the giant may start. finished: the lesson is over.
function Coach.New() return {done = {}, time = {}, moved = 0, ran = 0, ready = false, finished = false} end

-- c: {dt, alive, keys, moved = studs walked since the last step, running, phase, unbanked, camp = seconds,
--     potion = the Config entry of the one to run from or nil, goal = name of the marked refuge, safe, wait, hex}
local function pick(self, c)
	local done = self.done
	-- A potion is out: nothing else matters.
	if c.potion and not done.survive then
		done.watch, self.ready, self.followed = true, true, true
		if not c.safe then return "refuge" end
		done.refuge = true
		return "survive"
	end
	if self.followed then done.refuge, done.survive = true, true end
	if c.potion and not c.safe then return nil end       -- the next one: he knows what to do, let him run
	for _, id in ipairs({"move", "run", "watch"}) do if not done[id] then return id end end
	if not done.bank and c.phase == "Calm" and c.unbanked > 0 then
		self.offered = true
		return "bank"
	end
	if not done.camp then return "camp" end
	if not done.bank then return nil end                 -- nothing to bank yet: wait for the next break
	return "go"
end

local function card(self, id, c)
	local k = c.keys
	if id == "move" then return "WALK", k.walk .. " " .. k.look, self.moved / WALK end
	if id == "run" then return "RUN", k.run .. " The yellow bar is your stamina.", self.ran / RUN end
	if id == "watch" then return "WATCH THE GIANT", "He holds up a potion before he throws it. The colour of the bottle tells you which disaster is coming." end
	if id == "refuge" then return c.potion.name .. "! RUN TO SAFETY", "Follow the green marker to the " .. string.lower(c.goal or "refuge") .. ". Each disaster has its own safe place." end
	if id == "survive" then
		if c.hex then return "HE NOTICED YOU", "Stay in one spot for too long and the giant curses it. Move on as soon as it is safe." end
		if c.wait > 0 then return "WAIT HERE", "You are safe for now. Let this one pass, then follow the green marker." end
		return "YOU ARE SAFE", "Stay here until the time on the potion card runs out. Every potion you survive pays coins."
	end
	if id == "bank" then return "BANK YOUR COINS", k.bank .. " to keep them for good. Carry them on and every wave pays more, but if you die you lose half." end
	if id == "camp" then return "NEVER HIDE FOR LONG", "After " .. c.camp .. " seconds in one spot the giant notices you and curses it. Between potions, keep moving." end
	return "YOU ARE READY!", "Survive as many waves as you can. Coins buy perks in the SHOP, and the ? button explains every potion."
end

local function praise(self, id, c)
	local title, text = card(self, id, c)
	self.praise = {left = PRAISE, card = {id = id, n = number[id], title = title, text = text, progress = 1, good = true}}
	return self.praise.card
end

-- Returns what to show, {id, n, title, text, progress, good}, or nil when there is nothing to say right now.
function Coach.Step(self, c)
	if self.finished or not c.alive then return nil end
	local done, time = self.done, self.time
	self.moved = self.moved + c.moved
	if c.running then self.ran = self.ran + c.dt end

	-- "Well done" stays for a moment, unless a potion comes.
	if self.praise then
		self.praise.left = self.praise.left - c.dt
		if self.praise.left > 0 and not (c.potion and not done.survive) then return self.praise.card end
		self.praise = nil
	end
	-- He banked, or let the break go by. Nothing to bank in a whole break: then that card is not for him.
	if self.offered and not done.bank and (c.phase ~= "Calm" or c.unbanked == 0) then
		done.bank = true
		if c.unbanked == 0 then return praise(self, "bank", c) end
	elseif done.survive and not self.offered and c.phase == "Calm" and c.unbanked == 0 then
		time.empty = (time.empty or 0) + c.dt
		if time.empty > 2 then done.bank = true end
	end

	local id = pick(self, c)
	if not id then return nil end
	time[id] = (time[id] or 0) + c.dt
	if id == "move" and self.moved >= WALK and time.move > 1.5 or id == "run" and self.ran >= RUN and time.run > 1.5 then
		done[id] = true
		return praise(self, id, c)
	end
	if id == "watch" and time.watch > Coach.WATCH then self.ready = true end
	if id == "bank" and time.bank > Coach.BANK then done.bank = true end
	if id == "camp" and time.camp > Coach.CAMP then done.camp = true end
	if id == "go" and time.go > Coach.GO then
		self.finished = true
		return nil
	end
	local title, text, progress = card(self, id, c)
	return {id = id, n = number[id], title = title, text = text, progress = progress and math.min(1, progress)}
end

return Coach
