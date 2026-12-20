# WebMock stand-in for the Keycloak realm: discovery, JWKS, token and userinfo endpoints.
# Discovery also announces the revocation and end-session endpoints; logout tests stub those themselves.
# Tokens are real RS256 JWTs signed with a test key that the stubbed JWKS publishes.
module OidcProviderStub
  ISSUER = "http://keycloak:8080/realms/metricgate".freeze
  CLIENT_ID = "metricgate-web".freeze
  KID = "test-signing-key".freeze
  SIGNING_KEY = OpenSSL::PKey::RSA.generate(2048)

  AUTHORIZATION_ENDPOINT = "#{ISSUER}/protocol/openid-connect/auth".freeze
  TOKEN_ENDPOINT = "#{ISSUER}/protocol/openid-connect/token".freeze
  USERINFO_ENDPOINT = "#{ISSUER}/protocol/openid-connect/userinfo".freeze
  JWKS_URI = "#{ISSUER}/protocol/openid-connect/certs".freeze
  REVOCATION_ENDPOINT = "#{ISSUER}/protocol/openid-connect/revoke".freeze
  END_SESSION_ENDPOINT = "#{ISSUER}/protocol/openid-connect/logout".freeze

  SUBJECT = "6f1c2a4e-0000-4000-8000-00000000acme".freeze
  TENANT_ID = "00000000-0000-0000-0000-000000000001".freeze

  def stub_oidc_discovery
    stub_request(:get, "#{ISSUER}/.well-known/openid-configuration").to_return(json_response({
      issuer: ISSUER,
      authorization_endpoint: AUTHORIZATION_ENDPOINT,
      token_endpoint: TOKEN_ENDPOINT,
      userinfo_endpoint: USERINFO_ENDPOINT,
      jwks_uri: JWKS_URI,
      end_session_endpoint: END_SESSION_ENDPOINT,
      revocation_endpoint: REVOCATION_ENDPOINT,
      response_types_supported: %w[code],
      subject_types_supported: %w[public],
      id_token_signing_alg_values_supported: %w[RS256],
      code_challenge_methods_supported: %w[S256]
    }))
    stub_request(:get, JWKS_URI).to_return(json_response({ keys: [ JSON::JWK.new(SIGNING_KEY.public_key, kid: KID) ] }))
  end

  # Issues tokens for the given nonce. Returns the token values so tests can look for them.
  # tenant_id: nil issues tokens without the claim, like the seeded root-admin.
  def stub_oidc_token_exchange(nonce:, roles: %w[reseller-admin], signing_key: SIGNING_KEY, tenant_id: TENANT_ID)
    now = Time.current.to_i
    tenant_claim = tenant_id ? { tenant_id: tenant_id } : {}
    tokens = {
      access_token: sign_jwt({
        iss: ISSUER, sub: SUBJECT, azp: CLIENT_ID, aud: "account", typ: "Bearer",
        iat: now, exp: now + 300,
        realm_access: { roles: roles + %w[offline_access default-roles-metricgate] }
      }.merge(tenant_claim), signing_key),
      id_token: sign_jwt({
        iss: ISSUER, sub: SUBJECT, aud: CLIENT_ID, azp: CLIENT_ID, typ: "ID",
        iat: now, exp: now + 300, nonce: nonce,
        preferred_username: "reseller-acme"
      }.merge(tenant_claim), signing_key),
      refresh_token: "refresh-#{SecureRandom.hex(24)}"
    }

    stub_request(:post, TOKEN_ENDPOINT).to_return(json_response(
      tokens.merge(token_type: "Bearer", expires_in: 300, refresh_expires_in: 1800, scope: "openid profile email")
    ))
    stub_request(:get, USERINFO_ENDPOINT).to_return(json_response({
      sub: SUBJECT, preferred_username: "reseller-acme"
    }.merge(tenant_claim)))
    tokens
  end

  def sign_jwt(claims, key = SIGNING_KEY)
    jwt = JSON::JWT.new(claims)
    jwt.header[:kid] = KID
    jwt.sign(key, :RS256).to_s
  end

  def json_response(body, status: 200)
    { status: status, body: JSON.generate(body), headers: { "Content-Type" => "application/json" } }
  end
end
