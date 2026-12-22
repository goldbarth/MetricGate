# Short notifications inside an aria-live region (#262; plan "Accessibility": updates in aria-live
# regions).
#
# The region is always rendered, also without messages, so that screen readers watch it before a Turbo
# Stream appends a toast to it (target: REGION_ID). Each toast shows a status badge (icon and text) and
# its message.
class ToastComponent < ViewComponent::Base
  REGION_ID = "toasts".freeze

  Toast = Data.define(:text, :status)

  attr_reader :toasts

  # messages: [{ text:, status: }], status as in StatusBadgeComponent (default :info).
  def initialize(messages: [])
    @toasts = messages.map do |message|
      message = message.to_h.symbolize_keys
      status = message.fetch(:status, :info).to_sym
      raise ArgumentError, "unknown toast status #{status.inspect}" unless StatusBadgeComponent::STATUSES.key?(status)

      Toast.new(text: message.fetch(:text), status: status)
    end
  end

  def region_id = REGION_ID
end
