require "test_helper"
require "json_schemer"

class PlansClientTest < ActiveSupport::TestCase
  include PlansStub

  PLANS_SPEC = Rails.root.join("../../../contracts/openapi/plans.json")
  SUBTREE_RESPONSE = [ "paths", "/internal/tenants/{id}/subtree", "get", "responses", "200",
                       "content", "application/json", "schema" ].freeze
  TENANT_ID = "00000000-0000-0000-0000-000000000001".freeze

  test "the subtree fixture matches the Plans OpenAPI response schema" do
    schema = subtree_response_schema

    errors = schema.validate(JSON.parse(subtree_fixture)).map { |error| error.fetch("error") }

    assert_empty errors
  end

  test "the Plans OpenAPI response schema rejects a node without a name" do
    node = JSON.parse(subtree_fixture).first.except("name")

    refute subtree_response_schema.valid?([ node ])
  end

  test "subtree returns frozen TenantNode values from the fixture" do
    stub_plans_subtree(TENANT_ID)

    nodes = PlansClient.default.subtree(TENANT_ID)

    assert nodes.frozen?
    assert_equal 3, nodes.size
    assert(nodes.all? { |node| node.is_a?(PlansClient::TenantNode) })
    assert_equal PlansClient::TenantNode.new(
      id: TENANT_ID, name: "Acme", type: "Reseller", parent_id: "00000000-0000-0000-0000-000000000000"
    ), nodes.first
  end

  test "subtree sends an Internal JWT for the plans audience" do
    stub_plans_subtree(TENANT_ID)

    PlansClient.default.subtree(TENANT_ID)

    assert_requested(:get, subtree_url(TENANT_ID)) do |request|
      token = request.headers.fetch("Authorization").delete_prefix("Bearer ")
      payload, = JWT.decode(token, ENV.fetch("INTERNAL_JWT_SECRET"), true,
                            algorithm: "HS256", iss: "web", verify_iss: true, aud: "plans", verify_aud: true)
      payload["iss"] == "web" && payload["aud"] == "plans"
    end
  end

  test "an empty subtree is an empty array" do
    stub_plans_subtree(TENANT_ID, body: "[]")

    assert_equal [], PlansClient.default.subtree(TENANT_ID)
  end

  private

  # The 200 response schema of the subtree operation, with its $refs resolved against the spec.
  # It is copied under components, because a JSON pointer to the path would contain "{id}",
  # which is not valid in a URI fragment.
  def subtree_response_schema
    spec = JSON.parse(File.read(PLANS_SPEC))
    response_schema = spec.dig(*SUBTREE_RESPONSE)
    assert response_schema, "plans.json declares no response schema for GET /internal/tenants/{id}/subtree"
    spec.fetch("components").fetch("schemas")["SubtreeResponseUnderTest"] = response_schema
    JSONSchemer.openapi(spec).ref("#/components/schemas/SubtreeResponseUnderTest")
  end
end
