-- Token bucket rate limiter
--
-- KEYS[1]  bucket key  (ratelimit:bucket:{tenantId})
-- ARGV[1]  capacity    (max tokens, integer)
-- ARGV[2]  refill_rate (tokens per second, may be fractional)
-- ARGV[3]  ttl_ms      (key expiry in milliseconds — keeps Redis clean when tenant goes idle)
--
-- Returns: { allowed, tokens_remaining }
--   allowed          1 = Allow, 0 = Deny
--   tokens_remaining tokens left in the bucket after this request, as a string
--                    (Redis truncates Lua numbers to integers in array replies, so
--                     the fractional token count is serialised with tostring)

local key         = KEYS[1]
local capacity    = tonumber(ARGV[1])
local refill_rate = tonumber(ARGV[2])
local ttl_ms      = tonumber(ARGV[3])

-- Use Redis server time to avoid client clock skew.
-- TIME returns {seconds, microseconds}.
local t          = redis.call('TIME')
local now_ms     = tonumber(t[1]) * 1000 + math.floor(tonumber(t[2]) / 1000)

local bucket     = redis.call('HMGET', key, 'tokens', 'last_refill')
local tokens     = tonumber(bucket[1])
local last_refill = tonumber(bucket[2])

if tokens == nil then
    -- First request: bucket starts full.
    tokens      = capacity
    last_refill = now_ms
end

-- Refill proportional to elapsed time, capped at capacity.
local elapsed = (now_ms - last_refill) / 1000.0
tokens = math.min(capacity, tokens + elapsed * refill_rate)

local allowed
if tokens >= 1 then
    tokens  = tokens - 1
    allowed = 1
else
    allowed = 0
end

redis.call('HMSET', key, 'tokens', tokens, 'last_refill', now_ms)
redis.call('PEXPIRE', key, ttl_ms)

return { allowed, tostring(tokens) }
