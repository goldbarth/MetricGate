# In-memory stand-in for the Redis client used by RedisSessionStore.
# Implements only the commands the store issues; `down!` simulates an unreachable Redis.
class FakeSessionRedis
  attr_reader :data, :ttls

  def initialize
    @data = {}
    @ttls = {}
    @down = false
  end

  def down!
    @down = true
  end

  def get(key)
    available { @data[key] }
  end

  def set(key, value, ex:)
    available do
      @ttls[key] = ex
      @data[key] = value
      "OK"
    end
  end

  def del(*keys)
    available do
      keys.each { |key| @ttls.delete(key) }
      keys.count { |key| @data.delete(key) }
    end
  end

  private

  def available
    raise Redis::CannotConnectError, "Connection refused" if @down

    yield
  end
end
