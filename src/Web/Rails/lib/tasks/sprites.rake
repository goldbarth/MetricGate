namespace :sprites do
  desc "Render the UI state sprites from lib/sprites/catalog.rb into app/assets/images/sprites (PNG and .piskel)"
  task :generate do
    require_relative "../sprites/generator"

    Sprites::Generator.new.write.each { |path| puts path.relative_path_from(Sprites::Generator::ROOT) }
  end
end
