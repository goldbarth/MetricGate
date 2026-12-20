# Asserts that rendered HTML contains no token, key or secret (#264, plan "Frontend security").
# A plain string search over the whole body, so text, attributes, data attributes and Stimulus values are covered.
module SecretLeakAssertions
  # Secrets the app is configured with. Extend this list when the app gains a new secret
  # (for example the Enforcement demo API key, #271).
  def configured_secrets
    {
      "OIDC client secret" => Rails.configuration.x.oidc.client_secret,
      "internal JWT signing key" => Rails.configuration.x.internal_jwt.signing_key,
      "secret_key_base" => Rails.application.secret_key_base
    }.compact_blank
  end

  # tokens: the OIDC token values issued at login ({ access_token:, refresh_token:, id_token: }).
  # extra: further values that must not appear, as { "label" => value }.
  def assert_no_secrets_in(html, tokens: {}, extra: {})
    secrets = tokens.transform_keys(&:to_s).merge(configured_secrets).merge(extra).compact_blank
    refute_empty secrets, "no secrets to search for"

    secrets.each do |label, value|
      refute_includes html, value, "rendered HTML contains the #{label}"
    end
  end
end
