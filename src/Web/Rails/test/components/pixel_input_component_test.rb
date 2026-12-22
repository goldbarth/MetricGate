require "test_helper"

class PixelInputComponentTest < ViewComponent::TestCase
  test "renders a labelled input" do
    render_inline(PixelInputComponent.new(field: :name, label: "Tenant name", name: "tenant[name]", value: "Acme"))

    assert_selector "label.pixel-label[for='field-name']", exact_text: "Tenant name"
    assert_selector "input.pixel-input#field-name[type='text'][name='tenant[name]'][value='Acme']"
    assert_no_selector "input[aria-invalid]"
    assert_no_selector "input[aria-describedby]"
  end

  test "shows the field errors of a ValidationError in a speech bubble linked by aria-describedby" do
    error = validation_error("errors" => { "name" => [ "is required", "is too short" ], "tenantId" => [ "unknown" ] })
    render_inline(PixelInputComponent.new(field: :name, label: "Tenant name", errors: error.errors))

    assert_selector "input.pixel-input.pixel-input-invalid[aria-invalid='true'][aria-describedby='field-name-error']"
    assert_selector ".pixel-bubble#field-name-error li", count: 2
    assert_selector "#field-name-error li", exact_text: "is required"
    assert_selector "#field-name-error li", exact_text: "is too short"
    assert_no_text "unknown"
  end

  test "the speech bubble shows the decorative validation error sprite" do
    render_inline(PixelInputComponent.new(field: :name, label: "Tenant name", errors: { name: [ "is required" ] }))

    assert_selector "#field-name-error .sprite.sprite-validation-error[aria-hidden='true']"
  end

  test "snake_case keys match the field, as ProblemDetails maps tenantId to :tenant_id" do
    error = validation_error("errors" => { "tenantId" => [ "unknown tenant" ] })
    render_inline(PixelInputComponent.new(field: :tenant_id, label: "Tenant", errors: error.errors))

    assert_selector "input#field-tenant-id[name='tenant_id'][aria-describedby='field-tenant-id-error']"
    assert_selector "#field-tenant-id-error", text: "unknown tenant"
  end

  test "errors for other fields leave the input valid" do
    render_inline(PixelInputComponent.new(field: :name, label: "Tenant name", errors: { parent_id: [ "required" ] }))

    assert_no_selector ".pixel-input-invalid"
    assert_no_selector ".pixel-bubble"
  end

  test "hint and errors are both described, hint first" do
    render_inline(PixelInputComponent.new(field: :name, label: "Name", hint: "Up to 100 characters", errors: { name: [ "required" ] }))

    assert_selector "input[aria-describedby='field-name-hint field-name-error']"
    assert_selector "p#field-name-hint", exact_text: "Up to 100 characters"
  end

  test "error messages are escaped" do
    render_inline(PixelInputComponent.new(field: :name, label: "Name", errors: { name: [ "<script>x</script>" ] }))

    assert_no_selector "script"
    assert_selector "li", exact_text: "<script>x</script>"
  end

  test "an unknown input type raises" do
    assert_raises(ArgumentError) { PixelInputComponent.new(field: :name, label: "Name", type: :color) }
  end

  private

  def validation_error(body)
    ServiceClient::ValidationError.new(problem: ServiceClient::Problem.from_response(422, body.to_json))
  end
end
