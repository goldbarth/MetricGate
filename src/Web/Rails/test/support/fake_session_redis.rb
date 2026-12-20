# In-memory stand-in for the Redis client used by RedisSessionStore and SessionLock.
# Implements only the commands they issue; `down!` simulates an unreachable Redis.
# Commands are atomic across threads, like on a real Redis.
class FakeSessionRedis
  attr_reader :data, :ttls

  def initialize
    @data = {}
    @ttls = {}
    @down = false
    @mutex = Monitor.new
  end

  def down!
    @down = true
  end

  def get(key)
    available { @data[key] }
  end

  # ex: seconds, px: milliseconds, nx: only if absent, keepttl: keep the current TTL.
  def set(key, value, ex: nil, px: nil, nx: false, keepttl: false)
    available do
      next false if nx && @data.key?(key)

      @ttls[key] = ex || (px && px / 1000.0) unless keepttl
      @data[key] = value
      nx ? true : "OK"
    end
  end

  def del(*keys)
    available do
      keys.each { |key| @ttls.delete(key) }
      keys.count { |key| @data.delete(key) }
    end
  end

  # Only SessionLock's release script: delete KEYS[1] if it holds ARGV[1].
  def eval(script, keys:, argv:)
    raise ArgumentError, "unsupported script" unless script == SessionLock::RELEASE_SCRIPT

    available { @data[keys.first] == argv.first ? del(keys.first) : 0 }
  end

  private

  def available
    raise Redis::CannotConnectError, "Connection refused" if @down

    @mutex.synchronize { yield }
  end
end
