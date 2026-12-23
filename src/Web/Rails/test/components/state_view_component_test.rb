require "test_helper"

class StateViewComponentTest < ViewComponent::TestCase
  # The nine UI states of issue #187 / plan "UI states as sprites": state => [sprite class, heading, text].
  EXPECTED = {
    loading: [ "sprite-loading", "Loading", "Fetching the latest data." ],
    empty: [ "sprite-empty", "Nothing here yet", "There is nothing to show yet." ],
    success: [ "sprite-success", "Done", "The change was saved." ],
    validation_error: [ "sprite-validation-error", "Invalid input", "The request was rejected." ],
    unauthenticated: [ "sprite-unauthenticated", "Sign in required", "Your session has ended. Please sign in again." ],
    forbidden: [ "sprite-forbidden", "Access denied", "You do not have permission to view this." ],
    not_found: [ "sprite-not-found", "Not found", "The requested item does not exist." ],
    conflict: [ "sprite-conflict", "Conflict", "The change conflicts with the current state." ],
    unavailable: [ "sprite-unavailable", "MetricGate is temporarily unavailable",
      "A required service is not responding. Please try again in a moment." ]
  }.freeze

  EXPECTED.each do |state, (sprite_class, heading, text)|
    test "the #{state} state renders its sprite and text" do
      render_inline(StateViewComponent.new(state: state))

      data_state = state.to_s.dasherize
      assert_selector "section.state-view[data-state='#{data_state}']", count: 1
      assert_selector "[data-state='#{data_state}'] .sprite.#{sprite_class}[aria-hidden='true']", count: 1
      assert_selector ".sprite", count: 1
      assert_selector "h1.state-view-title", exact_text: heading
      assert_selector "p.state-view-message", exact_text: text
    end
  end

  test "every state of the plan has a definition, plus the unexpected state" do
    assert_equal EXPECTED.keys + [ :unexpected ], StateViewComponent::STATES.keys
  end

  test "only the success state cues its sound effect" do
    render_inline(StateViewComponent.new(state: :success))
    assert_selector "section[data-controller='sound-cue'][data-sound-cue-name-value='success']", count: 1

    (StateViewComponent::STATES.keys - [ :success ]).each do |state|
      render_inline(StateViewComponent.new(state: state))
      assert_no_selector "[data-controller~='sound-cue']", visible: :all
    end
  end

  test "the section is labelled by its heading" do
    render_inline(StateViewComponent.new(state: :not_found))

    heading_id = page.find("h1")[:id]
    assert_selector "section[aria-labelledby='#{heading_id}']"
  end

  test "the unavailable state renders a retry button for the given URL" do
    render_inline(StateViewComponent.new(state: :unavailable, retry_url: "/tenants"))

    assert_selector "a.pixel-button[href='/tenants']", exact_text: "Try again"
  end

  test "without a retry URL the unavailable state has no retry button" do
    render_inline(StateViewComponent.new(state: :unavailable))

    assert_no_selector "a"
  end

  test "only the unavailable state accepts a retry URL" do
    assert_raises(ArgumentError) { StateViewComponent.new(state: :forbidden, retry_url: "/") }
  end

  test "the unexpected state shows the cut cable without a retry" do
    render_inline(StateViewComponent.new(state: :unexpected))

    assert_selector "[data-state='unexpected'] .sprite.sprite-unavailable"
    assert_selector "h1", exact_text: "Something went wrong"
    assert_no_selector "a"
  end

  test "a message replaces the default text and is escaped" do
    render_inline(StateViewComponent.new(state: :conflict, message: "Tenant <b>still</b> has children."))

    assert_selector "p.state-view-message", exact_text: "Tenant <b>still</b> has children."
    assert_no_selector "b"
  end

  test "a blank message keeps the default text" do
    render_inline(StateViewComponent.new(state: :conflict, message: nil))

    assert_selector "p", exact_text: "The change conflicts with the current state."
  end

  test "block content is rendered below the message" do
    render_inline(StateViewComponent.new(state: :validation_error)) { "<li>name: required</li>".html_safe }

    assert_selector "[data-state='validation-error'] li", exact_text: "name: required"
  end

  test "the heading level is configurable" do
    render_inline(StateViewComponent.new(state: :empty, heading_level: 3))

    assert_selector "h3", exact_text: "Nothing here yet"
    assert_no_selector "h1"
  end

  test "the loading state is a busy status region" do
    render_inline(StateViewComponent.new(state: :loading))

    assert_selector "section[role='status'][aria-busy='true']"
  end

  test "an unknown state raises" do
    assert_raises(ArgumentError) { StateViewComponent.new(state: :teapot) }
  end
end
