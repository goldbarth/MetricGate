require "test_helper"
require_relative "../support/source_scan"

# Redis is used only for the session store (plan "Stack": "Session store: Redis (existing instance, own
# DB number and key prefix)"; #290). The one Redis client is built in config/initializers/session_store.rb;
# TokenRefresh and SessionLock work on that client for the session's tokens. No cache store, job queue
# or Action Cable adapter may use Redis.
class RedisBoundaryTest < ActiveSupport::TestCase
  SCANNED = %w[app/**/* lib/**/* config/**/*].freeze
  SESSION_STORE = "config/initializers/session_store.rb".freeze

  REDIS_CONSTANTS = %w[Redis RedisClient].freeze
  REDIS_CONSTRUCTORS = %i[new config sentinel].freeze
  # Redis-backed cache stores and job queues, as configured by symbol in config/.
  REDIS_ADAPTERS = %i[redis_cache_store resque sidekiq].freeze
  REDIS_GEMS = %w[sidekiq resque kredis redis-store redis-rails redis-actionpack redis-activesupport].freeze

  test "the only Redis client is built by the session store initializer" do
    findings = (SourceScan.ruby_files(*SCANNED) - [ SESSION_STORE ]).flat_map { |path| redis_clients(path) }

    assert_empty findings.map(&:to_s), "Redis holds only the sessions; use RedisSessionStore.redis for session data"
  end

  test "the session store initializer builds the session Redis client" do
    assert_equal 1, redis_clients(SESSION_STORE).size
  end

  test "no cache store, job queue or Action Cable adapter uses Redis" do
    assert_not Object.const_defined?(:ActionCable, false), "Action Cable is not used (plan decision 8: no Action Cable)"
    assert_not_kind_of ActiveSupport::Cache::RedisCacheStore, Rails.cache if defined?(ActiveSupport::Cache::RedisCacheStore)
    assert_empty SourceScan.ruby_files("config/**/*").flat_map { |path| redis_adapters(path) }.map(&:to_s)
    assert_empty Dir.glob("config/**/*.{yml,yml.erb}", base: Rails.root).select { |path| Rails.root.join(path).read.match?(/redis/i) }
  end

  test "Gemfile.lock contains no Redis-backed queue or cache gem" do
    gems = Bundler::LockfileParser.new(Rails.root.join("Gemfile.lock").read).specs.map(&:name)

    assert_empty gems & REDIS_GEMS
  end

  test "the checks find Redis clients and Redis adapters" do
    source = <<~RUBY
      # Redis.new in a comment is fine
      CACHE = Redis.new(url: ENV["REDIS_URL"])
      POOL = ::RedisClient.config(url: "redis://localhost").new_pool
      Rails.application.config.cache_store = :redis_cache_store, { url: "redis://localhost" }
      config.active_job.queue_adapter = :sidekiq
      rescue_from Redis::BaseConnectionError, with: :unavailable
      RedisSessionStore.redis.get("key")
    RUBY

    assert_equal [ 2, 3 ], redis_clients("x.rb", source: source).map(&:line)
    assert_equal [ 4, 5 ], redis_adapters("x.rb", source: source).map(&:line)
  end

  private

  def redis_clients(path, source: nil)
    findings = []
    SourceScan.each_node(path, source: source) do |node|
      next unless node.is_a?(Prism::CallNode) && REDIS_CONSTRUCTORS.include?(node.name)

      receiver = SourceScan.constant_name(node.receiver)
      findings << SourceScan.finding(path, node) if receiver && REDIS_CONSTANTS.any? { |name| SourceScan.under?(receiver, name) }
    end
    findings
  end

  def redis_adapters(path, source: nil)
    findings = []
    SourceScan.each_node(path, source: source) do |node|
      findings << SourceScan.finding(path, node) if node.is_a?(Prism::SymbolNode) && REDIS_ADAPTERS.include?(node.unescaped.to_sym)
    end
    findings
  end
end
