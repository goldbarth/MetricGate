# Verifies the access token from the code exchange and returns its claims.
#
# The signature is checked against the realm's JWKS (from discovery), as are the issuer, the
# authorized party (our client) and the expiry. The ID token is verified by the OmniAuth strategy.
class AccessTokenClaims
  class InvalidToken < StandardError; end

  # json-jwt compares the token's alg header as a symbol.
  ALGORITHMS = %i[RS256].freeze

  def self.verify(token, oidc_config: Rails.configuration.x.oidc)
    new(oidc_config).verify(token)
  end

  def initialize(oidc_config)
    @issuer = oidc_config.issuer
    @client_id = oidc_config.client_id
  end

  def verify(token)
    claims = JSON::JWT.decode(token.to_s, jwks, ALGORITHMS)
    raise InvalidToken, "issuer mismatch" unless claims["iss"] == @issuer
    raise InvalidToken, "authorized party mismatch" unless claims["azp"] == @client_id
    raise InvalidToken, "expired" unless claims["exp"].to_i > Time.current.to_i

    claims.to_h.stringify_keys
  rescue JSON::JWT::Exception => error
    raise InvalidToken, error.class.name
  end

  private

  def jwks
    OpenIDConnect::Discovery::Provider::Config.discover!(@issuer).jwks
  end
end
