require "test_helper"

class FilterParameterLoggingTest < ActiveSupport::TestCase
  setup do
    @filter = ActiveSupport::ParameterFilter.new(Rails.application.config.filter_parameters)
  end

  test "filters OIDC and OAuth parameters" do
    keys = %w[code state token id_token refresh_token access_token client_secret]

    filtered = @filter.filter(keys.index_with { |key| "#{key}-value" })

    assert_equal keys.index_with("[FILTERED]"), filtered
  end

  test "matches code and state exactly" do
    params = { "country_code" => "DE", "statement" => "open" }

    assert_equal params, @filter.filter(params)
  end
end
