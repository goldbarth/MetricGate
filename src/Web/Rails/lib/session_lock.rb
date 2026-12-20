require "securerandom"

# Mutual exclusion per session, effective across all Puma processes and threads that share the
# session Redis (plan risk "Refresh-token race on parallel requests").
#
# SET key token NX PX ttl acquires the lock; a compare-and-delete script releases it, so a holder
# whose lock has expired never deletes a lock that another request acquired since. The TTL bounds
# how long a crashed holder can block the session. A request that cannot acquire the lock within
# `wait` seconds raises SessionLock::Timeout.
class SessionLock
  class Timeout < StandardError; end

  RELEASE_SCRIPT = <<~LUA.freeze
    if redis.call("get", KEYS[1]) == ARGV[1] then
      return redis.call("del", KEYS[1])
    end
    return 0
  LUA
  POLL_INTERVAL = 0.05

  def initialize(redis, key, ttl:, wait:)
    @redis = redis
    @key = key
    @ttl_ms = (ttl * 1000).ceil
    @wait = wait
  end

  def synchronize
    token = SecureRandom.hex(16)
    acquire(token)
    begin
      yield
    ensure
      release(token)
    end
  end

  private

  def acquire(token)
    deadline = Process.clock_gettime(Process::CLOCK_MONOTONIC) + @wait
    until @redis.set(@key, token, nx: true, px: @ttl_ms)
      raise Timeout, "lock not acquired within #{@wait}s" if Process.clock_gettime(Process::CLOCK_MONOTONIC) >= deadline

      sleep POLL_INTERVAL
    end
  end

  # A failed release must not fail a request whose work is done; the TTL removes the lock.
  def release(token)
    @redis.eval(RELEASE_SCRIPT, keys: [ @key ], argv: [ token ])
  rescue Redis::BaseConnectionError => error
    Rails.logger.warn("Session lock not released, expires with its TTL: #{error.class}")
  end
end
