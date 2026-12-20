# WebMock stand-in for the Plans subtree endpoint (GET /internal/tenants/{id}/subtree).
# The fixture is validated against contracts/openapi/plans.json in test/clients/plans_client_test.rb.
module PlansStub
  PLANS_URL = ENV.fetch("PLANS_API_URL")
  SUBTREE_FIXTURE = Rails.root.join("test/fixtures/files/plans/subtree.json")

  def subtree_url(tenant_id)
    "#{PLANS_URL}/internal/tenants/#{tenant_id}/subtree"
  end

  def subtree_fixture
    File.read(SUBTREE_FIXTURE)
  end

  def stub_plans_subtree(tenant_id, body: subtree_fixture, status: 200)
    stub_request(:get, subtree_url(tenant_id))
      .to_return(status: status, body: body, headers: { "Content-Type" => "application/json" })
  end
end
