require "test_helper"

# ProblemDetails mapping and value types of the service client base (#252).
class ServiceClientProblemDetailsTest < ActiveSupport::TestCase
  BASE_URL = "http://plans.test".freeze
  PROBLEM_JSON = { "Content-Type" => "application/problem+json" }.freeze

  Tenant = Data.define(:id, :name, :parent_id, :tags)

  class TestClient < ServiceClient
    public :get, :post, :put, :patch, :delete

    def tenant(id) = get("/tenants/#{id}", as: Tenant)
    def tenants = get("/tenants", as: Tenant)
  end

  {
    400 => ServiceClient::ValidationError,
    401 => ServiceClient::Unauthenticated,
    403 => ServiceClient::Forbidden,
    404 => ServiceClient::NotFound,
    409 => ServiceClient::Conflict,
    422 => ServiceClient::ValidationError,
    429 => ServiceClient::Unavailable,
    500 => ServiceClient::Unavailable,
    502 => ServiceClient::Unavailable,
    503 => ServiceClient::Unavailable,
    504 => ServiceClient::Unavailable
  }.each do |status, error_class|
    test "HTTP #{status} raises #{error_class.name}" do
      stub_request(:get, "#{BASE_URL}/tenants/1")
        .to_return(status: status, headers: PROBLEM_JSON, body: { title: "Problem", status: status }.to_json)

      error = assert_raises(error_class) { client.tenant(1) }

      assert_kind_of ServiceClient::Error, error
      assert_equal status, error.status
    end
  end

  test "a timeout raises Unavailable" do
    stub_request(:get, "#{BASE_URL}/tenants/1").to_timeout

    error = assert_raises(ServiceClient::Unavailable) { client.tenant(1) }

    # The adapter reports WebMock's open timeout as TimeoutError or ConnectionFailed.
    assert ServiceClient::RETRYABLE_EXCEPTIONS.any? { |klass| error.cause.is_a?(klass) }, error.cause.inspect
  end

  test "a refused connection raises Unavailable" do
    stub_request(:get, "#{BASE_URL}/tenants/1").to_raise(Errno::ECONNREFUSED)

    error = assert_raises(ServiceClient::Unavailable) { client.tenant(1) }

    assert_kind_of Faraday::ConnectionFailed, error.cause
  end

  test "a POST that times out raises Unavailable" do
    stub_request(:post, "#{BASE_URL}/tenants").to_timeout

    assert_raises(ServiceClient::Unavailable) { client.post("/tenants", body: "{}") }
  end

  test "422 exposes ProblemDetails field errors keyed by field name" do
    stub_request(:post, "#{BASE_URL}/tenants").to_return(
      status: 422, headers: PROBLEM_JSON,
      body: { title: "Validation failed", status: 422, errors: { "name" => [ "required" ], "parentId" => [ "unknown", "inactive" ] } }.to_json
    )

    error = assert_raises(ServiceClient::ValidationError) { client.post("/tenants", body: "{}") }

    assert_equal [ "required" ], error.errors[:name]
    assert_equal [ "unknown", "inactive" ], error.errors[:parent_id]
    assert error.errors.frozen?
  end

  test "field error keys are normalized to snake_case like the value type members" do
    stub_request(:post, "#{BASE_URL}/tenants").to_return(
      status: 400, headers: PROBLEM_JSON, body: { errors: { "TenantId" => [ "required" ], "parentId" => [ "unknown" ] } }.to_json
    )

    error = assert_raises(ServiceClient::ValidationError) { client.post("/tenants", body: "{}") }

    assert_equal %i[tenant_id parent_id], error.errors.keys
  end

  test "422 without errors exposes the ProblemDetails detail" do
    stub_request(:post, "#{BASE_URL}/tenants").to_return(
      status: 422, headers: PROBLEM_JSON, body: { title: "Domain rule violation", detail: "Plan quota must be positive" }.to_json
    )

    error = assert_raises(ServiceClient::ValidationError) { client.post("/tenants", body: "{}") }

    assert_equal({}, error.errors)
    assert_equal "Plan quota must be positive", error.detail
  end

  test "400 without errors yields an empty field error hash" do
    stub_request(:post, "#{BASE_URL}/tenants").to_return(status: 400, headers: PROBLEM_JSON, body: { title: "Bad request" }.to_json)

    error = assert_raises(ServiceClient::ValidationError) { client.post("/tenants", body: "{}") }

    assert_equal({}, error.errors)
  end

  test "409 exposes the ProblemDetails detail" do
    stub_request(:delete, "#{BASE_URL}/tenants/1").to_return(
      status: 409, headers: PROBLEM_JSON, body: { title: "Conflict", detail: "Tenant still has child tenants." }.to_json
    )

    error = assert_raises(ServiceClient::Conflict) { client.delete("/tenants/1") }

    assert_equal "Tenant still has child tenants.", error.detail
  end

  test "500 with a non-JSON body raises Unavailable" do
    stub_request(:get, "#{BASE_URL}/tenants/1").to_return(status: 500, headers: { "Content-Type" => "text/html" }, body: "<h1>Internal Server Error</h1>")

    error = assert_raises(ServiceClient::Unavailable) { client.tenant(1) }

    assert_equal 500, error.status
    assert_nil error.detail
  end

  test "a body that is not ProblemDetails still maps by status code" do
    { 404 => "not json", 403 => "", 409 => "[1,2]", 422 => { errors: "not a hash" }.to_json }.each do |status, body|
      stub_request(:get, "#{BASE_URL}/tenants/1").to_return(status: status, body: body)

      error = assert_raises(ServiceClient::Error) { client.tenant(1) }

      assert_equal ServiceClient::ProblemDetailsMapping::STATUS_ERRORS.fetch(status), error.class
      assert_nil error.detail
      assert_equal({}, error.problem.errors)
    end
  end

  test "an unmapped status raises the base error" do
    stub_request(:get, "#{BASE_URL}/tenants/1").to_return(status: 410)

    error = assert_raises(ServiceClient::Error) { client.tenant(1) }

    assert_equal ServiceClient::Error, error.class
    assert_equal 410, error.status
  end

  test "the error message contains the status but not the response body" do
    stub_request(:get, "#{BASE_URL}/tenants/1").to_return(status: 409, body: { detail: "secret-detail" }.to_json)

    error = assert_raises(ServiceClient::Conflict) { client.tenant(1) }

    assert_includes error.message, "409"
    refute_includes error.message, "secret-detail"
  end

  test "a GET that returns 503 is not retried" do
    stub_request(:get, "#{BASE_URL}/tenants/1").to_return(status: 503)

    assert_raises(ServiceClient::Unavailable) { client.tenant(1) }

    assert_requested :get, "#{BASE_URL}/tenants/1", times: 1
  end

  test "a GET that times out is retried before raising Unavailable" do
    stub_request(:get, "#{BASE_URL}/tenants/1").to_timeout

    assert_raises(ServiceClient::Unavailable) { client.tenant(1) }

    assert_requested :get, "#{BASE_URL}/tenants/1", times: 3
  end

  test "returns a JSON object as a frozen Data instance" do
    stub_request(:get, "#{BASE_URL}/tenants/1").to_return(
      status: 200, headers: { "Content-Type" => "application/json" },
      body: { id: "t-1", name: "Acme", parentId: nil, tags: [ "gold" ], ignored: true }.to_json
    )

    tenant = client.tenant(1)

    assert_kind_of Data, tenant
    assert_instance_of Tenant, tenant
    assert tenant.frozen?
    assert_equal Tenant.new(id: "t-1", name: "Acme", parent_id: nil, tags: [ "gold" ]), tenant
    assert tenant.name.frozen?
    assert tenant.tags.frozen?
  end

  test "returns a JSON array as a frozen array of Data instances" do
    stub_request(:get, "#{BASE_URL}/tenants").to_return(
      status: 200, headers: { "Content-Type" => "application/json" },
      body: [ { id: "t-1", name: "Acme", parentId: nil, tags: [] }, { id: "t-2", name: "Beta", parentId: "t-1", tags: [] } ].to_json
    )

    tenants = client.tenants

    assert tenants.frozen?
    assert_equal 2, tenants.size
    tenants.each do |tenant|
      assert_kind_of Data, tenant
      assert tenant.frozen?
      refute_kind_of Hash, tenant
    end
    assert_equal "t-1", tenants.last.parent_id
  end

  test "returns nil for an empty body" do
    stub_request(:get, "#{BASE_URL}/tenants/1").to_return(status: 204, body: "")

    assert_nil client.tenant(1)
  end

  test "a JSON object without a required member raises the base error" do
    stub_request(:get, "#{BASE_URL}/tenants/1").to_return(status: 200, body: { id: "t-1", name: "secret-name" }.to_json)

    error = assert_raises(ServiceClient::Error) { client.tenant(1) }

    assert_equal ServiceClient::Error, error.class
    assert_includes error.message, "parent_id"
    refute_includes error.message, "secret-name"
  end

  test "a JSON value that is neither object nor array raises the base error" do
    stub_request(:get, "#{BASE_URL}/tenants/1").to_return(status: 200, body: "42")

    error = assert_raises(ServiceClient::Error) { client.tenant(1) }

    assert_equal ServiceClient::Error, error.class
  end

  test "a 2xx body that is not JSON raises Unavailable without the body in the message" do
    stub_request(:get, "#{BASE_URL}/tenants/1").to_return(
      status: 200, headers: { "Content-Type" => "text/html" }, body: "<html>secret-proxy-page</html>"
    )

    error = assert_raises(ServiceClient::Unavailable) { client.tenant(1) }

    refute_includes error.message, "secret-proxy-page"
  end

  private

  def client
    TestClient.new(ServiceClient::Settings.new(base_url: BASE_URL, open_timeout: 1, read_timeout: 1, retries: 2, retry_backoff: 0))
  end
end
