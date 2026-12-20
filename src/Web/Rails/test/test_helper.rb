ENV["RAILS_ENV"] ||= "test"
require_relative "../config/environment"
require "rails/test_help"
require "webmock/minitest"
require_relative "support/fake_session_redis"
require_relative "support/oidc_provider_stub"
require_relative "support/plans_stub"
require_relative "support/token_refresh_helpers"
require_relative "support/secret_leak_assertions"
<<<<<<< HEAD
require_relative "support/policy_test_helpers"
require_relative "support/oidc_login"
=======
require_relative "support/design_tokens"
>>>>>>> 7f4039a (feat(web): add design tokens, dark CRT and light themes and preference toggles (#259))

# Block real outbound HTTP; localhost stays open for the Capybara server and the Cuprite browser.
WebMock.disable_net_connect!(allow_localhost: true)

module ActiveSupport
  class TestCase
    # Run tests in parallel with specified workers
    parallelize(workers: :number_of_processors)

    # Add more helper methods to be used by all tests here...
  end
end
