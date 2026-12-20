require "test_helper"

# Keeps test/authorization_parity.md in step with the BFF authorization tests it maps (plan Phase 3).
# The cutover (#274) deletes tests/Bff; it then drops the comparison with the C# files, and the
# complete table stays as the record of the mapping.
class AuthorizationParityTest < ActiveSupport::TestCase
  MAPPING = Rails.root.join("test/authorization_parity.md")
  BFF_TESTS = Rails.root.join("../../../tests/Bff")

  # The C# files the mapping covers. Integration files name the feature issue that adds their Ruby
  # request tests; until then their rows are Pending.
  CSHARP_FILES = {
    "Tests.Bff.Unit/Auth/SubtreeContainmentTests.cs" => nil,
    "Tests.Bff.Unit/Auth/AdminAuthorizationServiceTests.cs" => nil,
    "Tests.Bff.Integration/PlanDefinitionAuthorizationTests.cs" => "#268",
    "Tests.Bff.Integration/TenantMoveAuthorizationTests.cs" => "#267",
    "Tests.Bff.Integration/PlanAssignmentAuthorizationTests.cs" => "#269"
  }.freeze

  Row = Data.define(:csharp_file, :csharp_test, :ruby_file, :ruby_test)

  test "the mapping has exactly one row per C# case" do
    expected = CSHARP_FILES.keys.flat_map { |file| csharp_cases(file).map { |name| [ file, name ] } }
    actual = rows.map { |row| [ row.csharp_file, row.csharp_test ] }

    assert_equal 24, expected.size, "the five files had 24 cases when the mapping was written"
    assert_equal expected.sort, actual.sort
    assert_equal actual.uniq, actual, "a C# case is listed twice"
  end

  test "every mapped Ruby test exists" do
    rows.reject { |row| pending?(row) }.each do |row|
      path = Rails.root.join(row.ruby_file)
      assert path.file?, "#{row.ruby_file} does not exist"

      require path.to_s
      test_class = File.basename(row.ruby_file, ".rb").camelize.constantize
      method = "test_#{row.ruby_test.gsub(/\s+/, '_')}"

      assert test_class.method_defined?(method), "#{row.ruby_file} has no test \"#{row.ruby_test}\""
    end
  end

  test "rule- and policy-level rows are filled" do
    unit_rows = rows.select { |row| CSHARP_FILES.fetch(row.csharp_file).nil? }

    assert_not_empty unit_rows
    assert_empty unit_rows.select { |row| pending?(row) }.map(&:csharp_test)
  end

  test "pending rows reference the feature issue that fills them" do
    rows.select { |row| pending?(row) }.each do |row|
      issue = CSHARP_FILES.fetch(row.csharp_file)

      assert issue, "#{row.csharp_test} is a rule- or policy-level case and must not be pending"
      assert_equal [ "Pending", "Pending: #{issue}" ], [ row.ruby_file, row.ruby_test ], row.csharp_test
    end
  end

  private

  def pending?(row)
    row.ruby_file == "Pending"
  end

  def rows
    @rows ||= MAPPING.read.lines
      .select { |line| line.start_with?("| `") }
      .map { |line| Row.new(*line.strip.delete_prefix("|").delete_suffix("|").split("|").map { |cell| cell.strip.delete("`") }) }
  end

  # Each [Fact] is one case; each [InlineData] row of a [Theory] is one case, named Method(args).
  def csharp_cases(file)
    source = BFF_TESTS.join(file).read

    source.scan(/\[(Fact|Theory)(?:\(.*?\))?\](.*?)public\s+(?:async\s+)?(?:Task|void)\s+(\w+)\s*\(/m)
      .flat_map do |kind, attributes, name|
        next [ name ] if kind == "Fact"

        data = attributes.scan(/\[InlineData\((.*?)\)\]/).flatten
        flunk "#{file}: theory #{name} has no [InlineData] rows; extend this parser" if data.empty?
        data.map { |args| "#{name}(#{args})" }
      end
  end
end
