require "test_helper"

# Every primitive has a Lookbook preview, and every preview example renders (#262).
class ComponentPreviewsTest < ViewComponent::TestCase
  COMPONENTS = %w[
    PixelPanelComponent PixelButtonComponent PixelInputComponent MeterComponent SpriteComponent
    StatusBadgeComponent StateViewComponent DialogComponent ToastComponent
  ].freeze

  setup { ViewComponent::Preview.all }

  test "each of the nine components has a preview with examples" do
    COMPONENTS.each do |component|
      preview = "#{component}Preview".safe_constantize

      assert preview, "#{component}Preview is missing"
      assert_operator preview, :<, ViewComponent::Preview
      assert_predicate preview.examples, :any?, "#{component}Preview has no examples"
    end
  end

  test "the StateView preview covers every state" do
    examples = StateViewComponentPreview.examples.map(&:to_sym)

    assert_empty StateViewComponent::STATES.keys - examples
  end

  COMPONENTS.each do |component|
    test "every #{component} preview example renders" do
      preview = "#{component}Preview".constantize

      preview.examples.each do |example|
        render_preview(example, from: preview)

        assert_predicate page.native.to_html.strip, :present?, "#{component}Preview##{example} rendered nothing"
      end
    end
  end
end
