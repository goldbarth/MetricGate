require "application_system_test_case"

class HealthCheckTest < ApplicationSystemTestCase
  test "health check renders the green status page in the headless browser" do
    visit rails_health_check_path

    assert_selector "body[style*='green']", visible: :all
  end
end
