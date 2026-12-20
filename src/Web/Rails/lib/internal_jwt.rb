require "jwt"
require "securerandom"

# Mints the Internal JWTs that Rails sends to Plans and Usage (plan Phase 2 "Service clients (foundation)").
#
# Every call mints a new HS256 token: issuer `web`, audience = target service, lifetime 5 minutes.
# Plans and Usage resolve the signing key by issuer (`Internal:Keys:web`).
class InternalJwt
  class MissingSigningKey < StandardError; end

  ISSUER = "web".freeze
  AUDIENCES = %w[plans usage].freeze
  ALGORITHM = "HS256".freeze
  LIFETIME_SECONDS = 300

  # Mints a token with the `web` key from configuration (config/initializers/service_clients.rb).
  def self.mint(audience:)
    new(signing_key: Rails.application.config.x.internal_jwt.signing_key).mint(audience: audience)
  end

  def initialize(signing_key:, clock: -> { Time.now })
    raise MissingSigningKey, "the Internal JWT signing key for issuer web is missing" if signing_key.blank?

    @signing_key = signing_key
    @clock = clock
  end

  def mint(audience:)
    raise ArgumentError, "unknown Internal JWT audience: #{audience.inspect}" unless AUDIENCES.include?(audience)

    issued_at = @clock.call.to_i
    payload = {
      iss: ISSUER,
      aud: audience,
      iat: issued_at,
      exp: issued_at + LIFETIME_SECONDS,
      # Unique per token, so that two tokens minted within the same second differ.
      jti: SecureRandom.uuid
    }

    JWT.encode(payload, @signing_key, ALGORITHM)
  end

  # Keeps the key out of inspect output, for example in exception messages and consoles.
  def inspect
    "#<#{self.class.name}>"
  end
end
