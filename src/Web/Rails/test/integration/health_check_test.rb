require "test_helper"

class HealthCheckTest < ActionDispatch::IntegrationTest
  test "health check returns 200" do
    get rails_health_check_path

    assert_response :ok
  end
end
