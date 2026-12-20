# In-memory stand-in for the Redis client used by RedisSessionStore and SessionLock.
# Implements only the commands they issue; `down!` simulates an unreachable Redis.
# Commands are atomic across threads, like on a real Redis. WATCH/MULTI follow Redis semantics:
# MULTI returns nil without running its commands if a watched key was written since WATCH.
class FakeSessionRedis
  attr_reader :data, :ttls

  def initialize
    @data = {}
    @ttls = {}
    @versions = Hash.new(0)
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
      @versions[key] += 1
      nx ? true : "OK"
    end
  end

  def del(*keys)
    available do
      keys.each do |key|
        @ttls.delete(key)
        @versions[key] += 1 if @data.key?(key)
      end
      keys.count { |key| @data.delete(key) }
    end
  end

  # Only SessionLock's release script: delete KEYS[1] if it holds ARGV[1].
  def eval(script, keys:, argv:)
    raise ArgumentError, "unsupported script" unless script == SessionLock::RELEASE_SCRIPT

    available { @data[keys.first] == argv.first ? del(keys.first) : 0 }
  end

  # Block form only, as RedisSessionStore uses it.
  def watch(*keys)
    self.watched = available { keys.to_h { |key| [ key, @versions[key] ] } }
    yield self
  ensure
    self.watched = nil
  end

  def unwatch
    self.watched = nil
    "OK"
  end

  # Runs the block's commands atomically; returns nil if a watched key changed.
  def multi
    available do
      changed = watched&.any? { |key, version| @versions[key] != version }
      self.watched = nil
      changed ? nil : [ yield(self) ]
    end
  end

  private

  def available
    raise Redis::CannotConnectError, "Connection refused" if @down

    @mutex.synchronize { yield }
  end

  # WATCH state belongs to the connection; each thread acts as its own connection here.
  def watched
    Thread.current.thread_variable_get(watch_variable)
  end

  def watched=(versions)
    Thread.current.thread_variable_set(watch_variable, versions)
  end

  def watch_variable
    :"fake_session_redis_watch_#{object_id}"
  end
end
