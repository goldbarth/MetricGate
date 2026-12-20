require "test_helper"

class InternalJwtTest < ActiveSupport::TestCase
  SIGNING_KEY = "unit-test-internal-web-key-of-32-bytes-or-more".freeze

  test "mints an HS256 token for issuer web and the given audience that lives 5 minutes" do
    %w[plans usage].each do |audience|
      token = InternalJwt.new(signing_key: SIGNING_KEY).mint(audience: audience)

      payload, header = decode(token, SIGNING_KEY, audience: audience)
      assert_equal "HS256", header.fetch("alg")
      assert_equal "web", payload.fetch("iss")
      assert_equal audience, payload.fetch("aud")
      assert_equal 300, payload.fetch("exp") - payload.fetch("iat")
    end
  end

  test "issues the token at the current time" do
    now = Time.utc(2026, 12, 20, 12, 0, 0)

    token = InternalJwt.new(signing_key: SIGNING_KEY, clock: -> { now }).mint(audience: "plans")

    payload, = JWT.decode(token, SIGNING_KEY, false)
    assert_equal now.to_i, payload.fetch("iat")
    assert_equal now.to_i + 300, payload.fetch("exp")
  end

  test "does not verify with another key" do
    token = InternalJwt.new(signing_key: SIGNING_KEY).mint(audience: "plans")

    assert_raises(JWT::VerificationError) { decode(token, "another-key-that-is-also-32-bytes-long", audience: "plans") }
  end

  test "mints a new token on every call" do
    jwt = InternalJwt.new(signing_key: SIGNING_KEY, clock: -> { Time.utc(2026, 12, 20) })

    first = jwt.mint(audience: "plans")
    second = jwt.mint(audience: "plans")

    refute_equal first, second
  end

  test "mints with the web key from configuration" do
    token = InternalJwt.mint(audience: "usage")

    payload, = decode(token, ENV.fetch("INTERNAL_JWT_SECRET"), audience: "usage")
    assert_equal "usage", payload.fetch("aud")
  end

  test "rejects an unknown audience" do
    assert_raises(ArgumentError) { InternalJwt.new(signing_key: SIGNING_KEY).mint(audience: "enforcement") }
  end

  test "rejects a missing signing key" do
    [ nil, "", "  " ].each do |key|
      assert_raises(InternalJwt::MissingSigningKey) { InternalJwt.new(signing_key: key) }
    end
  end

  test "does not expose the signing key in inspect" do
    refute_includes InternalJwt.new(signing_key: SIGNING_KEY).inspect, SIGNING_KEY
  end

  private

  def decode(token, key, audience:)
    JWT.decode(token, key, true, algorithm: "HS256", iss: "web", verify_iss: true, aud: audience, verify_aud: true)
  end
end
