require "test_helper"
require "open3"
require "securerandom"

# Boots production in a child process: the test environment sets a default key (config/environments/test.rb).
class InternalJwtKeyTest < ActiveSupport::TestCase
  test "the app refuses to boot without the web issuer key" do
    [ nil, "" ].each do |key|
      _, errors, status = boot("INTERNAL_JWT_SECRET" => key)

      refute status.success?
      assert_includes errors, "INTERNAL_JWT_SECRET is not set"
    end
  end

  test "the app boots with the web issuer key" do
    _, errors, status = boot("INTERNAL_JWT_SECRET" => "boot-test-internal-web-key-of-32-bytes")

    assert status.success?, errors
  end

  test "the asset build boots without the web issuer key" do
    _, errors, status = boot("INTERNAL_JWT_SECRET" => nil, "SECRET_KEY_BASE_DUMMY" => "1")

    assert status.success?, errors
  end

  private

  def boot(env)
    base = { "RAILS_ENV" => "production", "SECRET_KEY_BASE" => SecureRandom.hex(64) }

    Open3.capture3(base.merge(env), RbConfig.ruby, Rails.root.join("bin/rails").to_s, "runner", "nil")
  end
end
