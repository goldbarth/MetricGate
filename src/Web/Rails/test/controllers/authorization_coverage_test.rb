require "test_helper"

# Every routed controller action runs Pundit's verify_authorized after it (#257), unless it is one of
# the unauthenticated endpoints listed here. A new route, or a skip_after_action that is not listed,
# fails this test.
class AuthorizationCoverageTest < ActiveSupport::TestCase
  # controller#action => why it runs without authorization.
  SKIP_LIST = {
    "rails/health#show" => "health check for load balancers; Rails' own controller, not ApplicationController",
    "sessions#new" => "login page",
    "sessions#create" => "OIDC callback; the request phase runs in the OmniAuth middleware",
    "sessions#failure" => "OIDC failure, dispatched by OmniAuth.config.on_failure rather than a route",
    "sessions#destroy" => "logout"
  }.merge(
    # Test environment only: ViewComponent 4's engine draws GET /_system_test_entrypoint when Rails.env.test?
    # (no config turns it off) and defines the action only in test. It renders files from tmp/view_components
    # for ViewComponent's system test helpers; it is not routed in development or production (#262).
    Rails.env.test? ? { "view_components_system_test#system_test_entrypoint" => "ViewComponent test-only system test entrypoint" } : {}
  ).freeze

  test "every routed action runs verify_authorized or is in the skip list" do
    uncovered = routed_actions.reject do |endpoint|
      SKIP_LIST.key?(endpoint) || runs_verify_authorized?(*endpoint.split("#"))
    end

    assert_empty uncovered, "actions without verify_authorized and not in the skip list"
  end

  test "the test-only skip entry is ViewComponent's own controller at its fixed path" do
    route = Rails.application.routes.routes.find { |r| r.defaults[:controller] == "view_components_system_test" }

    assert route, "ViewComponent no longer draws its system test route; remove the skip list entry"
    assert_equal "/_system_test_entrypoint(.:format)", route.path.spec.to_s
    assert_equal "view_components_system_test", route.defaults[:controller]
    assert_equal "system_test_entrypoint", route.defaults[:action]
    assert_not ViewComponentsSystemTestController < ApplicationController
    source = Object.const_source_location("ViewComponentsSystemTestController").first
    assert source.start_with?(Gem.loaded_specs.fetch("view_component").full_gem_path), "controller defined outside the gem: #{source}"
  end

  test "the routes include the authorized root page" do
    assert_includes routed_actions, "home#show"
    assert runs_verify_authorized?("home", "show")
  end

  test "every skip list entry exists" do
    SKIP_LIST.each_key do |endpoint|
      controller, action = endpoint.split("#")

      assert controller_class(controller).action_methods.include?(action), "#{endpoint} does not exist"
    end
  end

  test "skip list entries on ApplicationController subclasses do skip verify_authorized" do
    SKIP_LIST.each_key do |endpoint|
      controller, action = endpoint.split("#")
      next unless controller_class(controller) < ApplicationController

      assert_not runs_verify_authorized?(controller, action), "#{endpoint} is listed but runs verify_authorized"
    end
  end

  test "ApplicationController runs verify_authorized for every action" do
    assert verify_authorized_callbacks(ApplicationController).any? { |callback| conditions(callback).values.all?(&:empty?) }
  end

  private

  def routed_actions
    Rails.application.routes.routes.filter_map do |route|
      controller = route.defaults[:controller]
      next if controller.nil? || route.internal

      "#{controller}##{route.defaults.fetch(:action)}"
    end.uniq
  end

  def controller_class(controller)
    "#{controller.camelize}Controller".constantize
  end

  # True if an after-callback calling verify_authorized applies to the action, evaluating the
  # only:/except: conditions that skip_after_action and after_action leave on the callback.
  def runs_verify_authorized?(controller, action)
    klass = controller_class(controller)
    return false unless klass < ApplicationController

    instance = klass.new
    instance.action_name = action
    verify_authorized_callbacks(klass).any? do |callback|
      conditions = conditions(callback)
      conditions[:if].all? { |condition| evaluate(condition, instance) } &&
        conditions[:unless].none? { |condition| evaluate(condition, instance) }
    end
  end

  def verify_authorized_callbacks(klass)
    klass._process_action_callbacks.select { |callback| callback.kind == :after && callback.filter == :verify_authorized }
  end

  def conditions(callback)
    { if: Array(callback.instance_variable_get(:@if)), unless: Array(callback.instance_variable_get(:@unless)) }
  end

  # Only action lists (only:/except:) are supported; any other condition would need its own review.
  def evaluate(condition, controller)
    unless condition.is_a?(AbstractController::Callbacks::ActionFilter)
      flunk "unsupported verify_authorized condition #{condition.inspect} on #{controller.class}"
    end

    condition.match?(controller)
  end
end
