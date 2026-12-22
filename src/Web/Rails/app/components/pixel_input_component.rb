# Labelled text field (#262; plan "UI states as sprites": validation error = field blinks red, hint
# speech bubble).
#
# errors takes ServiceClient::ValidationError#errors, a hash of snake_case field => messages; the
# messages for field are shown. With messages, the field is aria-invalid, blinks red three times and
# rests red, and the messages appear in a speech bubble that aria-describedby links to the input, after
# the optional hint.
class PixelInputComponent < ViewComponent::Base
  TYPES = %i[text email number password search tel url].freeze

  attr_reader :input_id, :messages

  def initialize(field:, label:, name: nil, value: nil, type: :text, id: nil, hint: nil, errors: {}, required: false,
                 **html_attributes)
    @field = field.to_sym
    @label = label
    @name = name || field.to_s
    @value = value
    @type = type.to_sym
    @input_id = id || "field-#{@field.to_s.dasherize}"
    @hint = hint
    @required = required
    @html_attributes = html_attributes
    @messages = Array(errors.to_h.symbolize_keys[@field]).map(&:to_s).compact_blank

    raise ArgumentError, "unknown input type #{type.inspect}" unless TYPES.include?(@type)
  end

  def invalid?
    messages.any?
  end

  def hint_id = "#{input_id}-hint"
  def error_id = "#{input_id}-error"

  def input_attributes
    described_by = [ (hint_id if @hint), (error_id if invalid?) ].compact.join(" ").presence
    aria = { invalid: ("true" if invalid?), describedby: described_by }.compact

    @html_attributes.merge(type: @type, id: input_id, name: @name, value: @value, required: @required,
      class: [ "pixel-input", ("pixel-input-invalid" if invalid?) ].compact, aria: aria)
  end
end
