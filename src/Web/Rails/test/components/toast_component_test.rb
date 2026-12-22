require "test_helper"

class ToastComponentTest < ViewComponent::TestCase
  test "toasts render inside an aria-live region" do
    render_inline(ToastComponent.new(messages: [ { text: "Tenant created.", status: :allow } ]))

    assert_selector "#toasts.toast-region[aria-live='polite'][role='status'] .toast.toast-allow", count: 1
    assert_selector "[aria-live] .toast .toast-text", exact_text: "Tenant created."
  end

  test "each toast shows a status badge with icon and text" do
    render_inline(ToastComponent.new(messages: [ { text: "Denied.", status: :deny }, { text: "Hi." } ]))

    assert_selector ".toast", count: 2
    assert_selector ".toast-deny .status-badge svg + .status-badge-label", exact_text: "Denied"
    assert_selector ".toast-info .status-badge svg + .status-badge-label", exact_text: "Info"
  end

  test "the region is rendered without messages, as a Turbo Stream target" do
    render_inline(ToastComponent.new)

    assert_selector "##{ToastComponent::REGION_ID}[aria-live='polite']", visible: :all
    assert_no_selector ".toast"
  end

  test "messages are escaped" do
    render_inline(ToastComponent.new(messages: [ { text: "<img src=x>" } ]))

    assert_no_selector "img"
  end

  test "an unknown status raises" do
    assert_raises(ArgumentError) { ToastComponent.new(messages: [ { text: "x", status: :party } ]) }
  end
end
