require "test_helper"

# Components and views use semantic color tokens; raw color values live only in the token file (#259).
class NoRawColorsTest < ActiveSupport::TestCase
  SCANNED = %w[
    app/views/**/*
    app/components/**/*
    app/helpers/**/*
    app/javascript/**/*
    app/assets/**/*
  ].freeze
  EXCLUDED = [ DesignTokens::TOKEN_FILE.to_s, Rails.root.join("app/assets/builds").to_s ].freeze

  RAW_COLOR = /
    (?<![\w&])\#(?:\h{8}|\h{6}|\h{4}|\h{3})(?!\w)           # hex colors
    | \b(?:rgba?|hsla?|hwb|lab|lch|oklab|oklch)\(           # functional color notations
  /xi

  # Comments are removed first: they reference issues as "#262".
  COMMENTS = {
    ".erb" => [ /<%#.*?%>/m, /<!--.*?-->/m ],
    ".css" => [ %r{/\*.*?\*/}m ],
    ".js" => [ %r{/\*.*?\*/}m, %r{(?:^|\s)//.*$} ],
    ".rb" => [ /(?:^|\s)#(?!\{).*$/ ]
  }.freeze

  test "components and views contain no raw colors outside the token file" do
    findings = scanned_files.flat_map { |path| raw_colors(path.read, path.to_s).map { |color| "#{path.relative_path_from(Rails.root)}: #{color}" } }

    assert_empty findings, "use semantic tokens from #{DesignTokens::TOKEN_FILE.relative_path_from(Rails.root)} instead"
  end

  test "the scan covers the layout, the stylesheets and the Stimulus controllers" do
    paths = scanned_files.map { |path| path.relative_path_from(Rails.root).to_s }

    assert_includes paths, "app/views/layouts/application.html.erb"
    assert_includes paths, "app/assets/tailwind/application.css"
    assert_includes paths, "app/javascript/controllers/preferences_controller.js"
    refute_includes paths, "app/assets/tailwind/theme.css"
  end

  test "the check finds raw colors and ignores issue references in comments" do
    assert_equal [ "#a1b2c3" ], raw_colors(%(<div class="bg-[#a1b2c3]"><%# Placeholder (#262) %></div>), "x.html.erb")
    assert_equal [ "#fff" ], raw_colors("/* see #262 */\na { color: #fff; }", "x.css")
    assert_equal [ "rgb(" ], raw_colors(%(// until #263\nel.style.color = "rgb(1, 2, 3)"), "x.js")
    assert_equal [ "#123456" ], raw_colors(%(# (#259)\nCOLOR = "#123456"), "x.rb")
    assert_empty raw_colors(%(<a href="#top">Top</a> <a href="/x#section-2">x</a>), "x.html.erb")
  end

  private

  def scanned_files
    SCANNED.flat_map { |pattern| Dir.glob(Rails.root.join(pattern)) }
      .reject { |path| File.directory?(path) || EXCLUDED.any? { |excluded| path.start_with?(excluded) } }
      .map { |path| Pathname(path) }
  end

  def raw_colors(content, path)
    patterns = COMMENTS.select { |extension, _| path.end_with?(extension) }.values.flatten
    stripped = patterns.reduce(content) { |text, comment| text.gsub(comment, "") }
    stripped.scan(RAW_COLOR)
  end
end
