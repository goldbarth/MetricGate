# Real OIDC login through the OmniAuth middleware against the stubbed Keycloak (OidcProviderStub).
# tenant_id: nil logs in like the seeded root-admin, which has no tenant.
module OidcLogin
  LOGIN_CODE = "authorization-code-request-test".freeze

  def log_in(tenant_id: OidcProviderStub::TENANT_ID, roles: %w[reseller-admin])
    post "/auth/openid_connect"
    location = Rack::Utils.parse_query(URI(response.location).query)
    stub_oidc_token_exchange(nonce: location.fetch("nonce"), tenant_id: tenant_id, roles: roles)
    get "/auth/openid_connect/callback", params: { code: LOGIN_CODE, state: location.fetch("state") }
    assert_redirected_to root_path
  end
end
