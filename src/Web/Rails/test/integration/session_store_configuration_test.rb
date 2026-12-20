require "test_helper"
require "open3"

class SessionStoreConfigurationTest < ActiveSupport::TestCase
  test "boot fails when the session DB index is 0" do
    _, errors, status = Open3.capture3({ "SESSION_REDIS_DB" => "0" },
      Rails.root.join("bin/rails").to_s, "runner", "true")

    refute status.success?
    assert_includes errors, "SESSION_REDIS_DB must not be 0"
  end

  test "DB index, key prefix and timeouts are configurable through the environment" do
    probe = <<~RUBY
      timeouts = Rails.configuration.x.session_timeouts
      puts [ RedisSessionStore.redis.connection.fetch(:db),
        Rails.application.config.session_options.fetch(:key_prefix),
        timeouts.idle.to_i, timeouts.absolute.to_i ].join(",")
    RUBY
    env = { "SESSION_REDIS_DB" => "5", "SESSION_KEY_PREFIX" => "custom:",
            "SESSION_IDLE_TIMEOUT_MINUTES" => "10", "SESSION_ABSOLUTE_TIMEOUT_HOURS" => "2" }

    output, errors, status = Open3.capture3(env, Rails.root.join("bin/rails").to_s, "runner", probe)

    assert status.success?, errors
    assert_equal "5,custom:,600,7200", output.strip
  end
end
