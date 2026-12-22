# Modal dialog with its trigger button (#262; plan "Accessibility": full keyboard operation).
#
# A native <dialog> opened with showModal(): the rest of the page is inert while it is open. The dialog
# Stimulus controller additionally keeps Tab and Shift+Tab inside the dialog, closes it on Escape and
# returns the focus to the trigger. The content goes between the title and the close button.
class DialogComponent < ViewComponent::Base
  attr_reader :title, :trigger_label, :close_label, :dialog_id

  def initialize(title:, trigger_label:, id: nil, close_label: "Close", trigger_variant: :secondary)
    @title = title
    @trigger_label = trigger_label
    @close_label = close_label
    @trigger_variant = trigger_variant
    @dialog_id = id || "dialog-#{SecureRandom.hex(4)}"
  end

  def title_id = "#{dialog_id}-title"

  def trigger
    render PixelButtonComponent.new(variant: @trigger_variant, aria: { haspopup: "dialog", controls: dialog_id },
      data: { action: "dialog#open" }).with_content(trigger_label)
  end

  def close_button
    render PixelButtonComponent.new(variant: :secondary, data: { action: "dialog#close" }).with_content(close_label)
  end
end
