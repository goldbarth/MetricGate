require "test_helper"
require_relative "../support/source_scan"

# Rails reaches backend services only through its HTTP client layer (ServiceClient and its
# subclasses), and every Faraday connection has explicit open and read timeouts (plan "Stack": "Faraday
# with explicit timeouts"; #290). A Net::HTTP call in a controller, a Faraday connection built outside
# the client layer, or one without timeouts fails this test.
class HttpBoundaryTest < ActiveSupport::TestCase
  SCANNED = %w[app/**/* lib/**/*].freeze

  # The designated client layer: may build HTTP connections.
  CLIENT_LAYER = %w[lib/service_client.rb lib/service_client/**/* app/clients/**/*].freeze

  # Files outside the client layer that may build a Faraday connection => why.
  EXCEPTIONS = {
    "app/models/token_refresh.rb" =>
      "refresh-token grant at the Keycloak token endpoint (#249); OIDC, not a backend service, and its " \
      "own error mapping (invalid_grant ends the session) does not fit ServiceClient"
  }.freeze

  # HTTP and socket libraries other than Faraday; none of them may be used in app/ or lib/ outside the client layer.
  FORBIDDEN_CONSTANTS = %w[
    Net::HTTP Net::HTTPS OpenURI HTTParty HTTPX HTTP HTTPClient RestClient Excon Typhoeus Ethon Curl
    Patron Async::HTTP TCPSocket UDPSocket Socket Addrinfo
  ].freeze
  FORBIDDEN_REQUIRES = %w[
    net/http net/https open-uri httparty httpx http httpclient rest-client rest_client excon typhoeus
    curb patron async/http socket
  ].freeze
  # Faraday class methods that build a connection or send a request.
  FARADAY_CALLS = %i[new get post put patch delete head options trace run_request default_connection].freeze

  TIMEOUTS = %i[open_timeout read_timeout].freeze

  test "outbound HTTP happens only in the client layer" do
    findings = (scanned_files - client_layer_files).flat_map do |path|
      http_calls(path).reject { |finding| EXCEPTIONS.key?(path) && faraday_connection?(finding) }
    end

    assert_empty findings.map(&:to_s), "send outbound HTTP through a ServiceClient subclass in app/clients"
  end

  test "every Faraday connection sets explicit open and read timeouts" do
    findings = scanned_files.flat_map { |path| connections_without_timeouts(path) }

    assert_empty findings.map(&:to_s), "set f.options.open_timeout and f.options.read_timeout"
  end

  test "every exception exists and builds a Faraday connection" do
    EXCEPTIONS.each_key do |path|
      assert_includes scanned_files, path
      assert http_calls(path).any? { |finding| faraday_connection?(finding) }, "#{path} needs no exception"
    end
  end

  test "the service clients have numeric open and read timeouts" do
    connections = Rails.application.config.x.service_clients.transform_values do |settings|
      ServiceClient.new(settings).instance_variable_get(:@connection)
    end
    connections[:plans_client] = PlansClient.default.instance_variable_get(:@connection)
    connections[:oidc_revocation] = OidcRevocationClient.new(client_id: "web", client_secret: nil).instance_variable_get(:@connection)
    connections[:token_refresh] = token_refresh_connection

    connections.each do |name, connection|
      TIMEOUTS.each do |timeout|
        assert_kind_of Numeric, connection.options.public_send(timeout), "#{name} has no #{timeout}"
      end
    end
  end

  test "the scan covers controllers, models, the client layer and the exceptions" do
    assert_includes scanned_files, "app/controllers/application_controller.rb"
    assert_includes scanned_files, "app/models/token_refresh.rb"
    assert_includes client_layer_files, "lib/service_client.rb"
    assert_includes client_layer_files, "app/clients/plans_client.rb"
    assert_not_includes client_layer_files, "app/models/token_refresh.rb"
  end

  test "the checks find HTTP calls and connections without timeouts" do
    controller = <<~RUBY
      require "net/http"
      # Net::HTTP.get(URI("http://plans")) in a comment is fine
      class TenantsController < ApplicationController
        def show
          Net::HTTP.get(URI("http://plans:8080/internal/tenants"))
          Faraday.new(url: "http://plans:8080")
          Faraday.get("http://usage:8080")
          URI.open("http://enforcement:8080")
          HTTParty.get("http://plans:8080")
        rescue Faraday::Error, ::Net::ReadTimeout
          head :bad_gateway
        end
      end
    RUBY
    assert_equal [ 1, 5, 6, 7, 8, 9 ], http_calls("x.rb", source: controller).map(&:line)

    connections = <<~RUBY
      Faraday.new(url: "http://plans:8080")
      Faraday.new { |f| f.options.read_timeout = 5 }
      Faraday::Connection.new(request: { open_timeout: 2 })
      Faraday.new(request: { open_timeout: 2, read_timeout: 5 })
      Faraday.new do |f|
        f.options.open_timeout = 2
        f.options.read_timeout = 5
      end
    RUBY
    assert_equal [ 1, 2, 3 ], connections_without_timeouts("x.rb", source: connections).map(&:line)
  end

  private

  def scanned_files
    @scanned_files ||= SourceScan.ruby_files(*SCANNED)
  end

  def client_layer_files
    @client_layer_files ||= SourceScan.ruby_files(*CLIENT_LAYER)
  end

  # Uses of HTTP libraries: requires, constants, and Faraday or URI.open calls.
  def http_calls(path, source: nil)
    findings = []
    SourceScan.each_node(path, source: source) do |node|
      findings << SourceScan.finding(path, node) if http_call?(node)
    end
    # Net::HTTP::Get also contains Net::HTTP: one finding per line.
    findings.uniq { |finding| finding.line }
  end

  def http_call?(node)
    forbidden_require?(node) || forbidden_constant?(node) || faraday_call?(node) || uri_open?(node)
  end

  def forbidden_require?(node)
    node.is_a?(Prism::CallNode) && node.receiver.nil? && node.name == :require &&
      node.arguments&.arguments&.any? { |arg| arg.is_a?(Prism::StringNode) && FORBIDDEN_REQUIRES.include?(arg.unescaped) }
  end

  # Net::HTTP and Net::HTTP::Get match, Net::ReadTimeout does not.
  def forbidden_constant?(node)
    name = SourceScan.constant_name(node)
    name && FORBIDDEN_CONSTANTS.any? { |prefix| SourceScan.under?(name, prefix) }
  end

  def faraday_call?(node)
    return false unless node.is_a?(Prism::CallNode)

    receiver = SourceScan.constant_name(node.receiver)
    (receiver == "Faraday" && FARADAY_CALLS.include?(node.name)) || (receiver == "Faraday::Connection" && node.name == :new)
  end

  def uri_open?(node)
    node.is_a?(Prism::CallNode) && node.name == :open && %w[URI Kernel].include?(SourceScan.constant_name(node.receiver))
  end

  def faraday_connection?(finding)
    finding.snippet.match?(/\AFaraday(?:::Connection)?\.new\b/)
  end

  # Faraday.new and Faraday::Connection.new calls whose arguments and block do not name both timeouts,
  # as f.options.open_timeout = ... or request: { open_timeout: ... }.
  def connections_without_timeouts(path, source: nil)
    findings = []
    SourceScan.each_node(path, source: source) do |node|
      next unless faraday_call?(node) && node.name == :new
      next if (TIMEOUTS - timeouts_named(node)).empty?

      findings << SourceScan.finding(path, node)
    end
    findings
  end

  def timeouts_named(call)
    names = []
    SourceScan.walk(call) do |node|
      case node
      when Prism::CallNode then names << node.name.to_s.delete_suffix("=").to_sym
      when Prism::SymbolNode then names << node.unescaped.to_sym
      end
    end
    names & TIMEOUTS
  end

  def token_refresh_connection
    settings = Rails.configuration.x.token_refresh
    oidc = Rails.configuration.x.oidc
    TokenRefresh.new(session_key: "architecture-test", redis: nil, settings: settings, oidc_config: oidc).send(:connection)
  end
end
