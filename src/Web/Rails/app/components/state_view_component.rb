# A UI state with its sprite and text (#262; plan "UI states as sprites", issue #187). It replaces the
# plain HTML placeholders of #252 for the states ApplicationController renders.
#
# The sprite illustrates the heading and is decorative; the heading and message carry the state.
# message replaces the default text (for example the ProblemDetails detail of a 409). A block adds
# content below the message (for example the field errors of a validation error).
# The unreachable state shows a retry button when retry_url is given; Rails renders it only for GET
# requests, since repeating another method could repeat a change.
#
# :unexpected is the state for a service response outside the mapping table (#252). It has no sprite of
# its own in the plan and shows the cut cable without a retry, since repeating the request would not help.
class StateViewComponent < ViewComponent::Base
  State = Data.define(:sprite, :title, :message)

  STATES = {
    loading: State.new(:loading, "Loading", "Fetching the latest data."),
    empty: State.new(:empty, "Nothing here yet", "There is nothing to show yet."),
    success: State.new(:success, "Done", "The change was saved."),
    validation_error: State.new(:validation_error, "Invalid input", "The request was rejected."),
    unauthenticated: State.new(:unauthenticated, "Sign in required", "Your session has ended. Please sign in again."),
    forbidden: State.new(:forbidden, "Access denied", "You do not have permission to view this."),
    not_found: State.new(:not_found, "Not found", "The requested item does not exist."),
    conflict: State.new(:conflict, "Conflict", "The change conflicts with the current state."),
    unavailable: State.new(:unavailable, "MetricGate is temporarily unavailable",
      "A required service is not responding. Please try again in a moment."),
    unexpected: State.new(:unavailable, "Something went wrong", "A service returned an unexpected response.")
  }.freeze

  attr_reader :state, :retry_url, :heading_level

  def initialize(state:, message: nil, title: nil, retry_url: nil, heading_level: 1)
    @state = state.to_sym
    raise ArgumentError, "unknown UI state #{state.inspect}" unless STATES.key?(@state)
    raise ArgumentError, "only the unavailable state has a retry" if retry_url && @state != :unavailable
    raise ArgumentError, "heading_level must be 1 to 6" unless (1..6).cover?(heading_level)

    @definition = STATES.fetch(@state)
    @message = message.presence
    @title = title.presence
    @retry_url = retry_url
    @heading_level = heading_level
  end

  def title = @title || @definition.title
  def message = @message || @definition.message
  # 64 px on screen: the 32×32 conflict sprite at scale 2, the 16×16 sprites at scale 4.
  def sprite = SpriteComponent.new(state: @definition.sprite, decorative: true, scale: @definition.sprite == :conflict ? 2 : 4)
  def data_state = state.to_s.dasherize
  def title_id = @title_id ||= "state-#{data_state}-#{SecureRandom.hex(4)}"

  # The success state cues its sound effect (#263); sound_controller.js plays it only while sound is on.
  def data_attributes
    attributes = { state: data_state }
    attributes.merge!(controller: "sound-cue", sound_cue_name_value: "success") if state == :success
    attributes
  end

  # The loading state announces itself politely, so a screen reader notices when it starts.
  def live_attributes
    state == :loading ? { role: "status", "aria-busy": "true" } : {}
  end
end
