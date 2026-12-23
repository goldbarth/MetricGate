namespace :sounds do
  desc "Synthesize the UI sound effects from lib/sounds/generator.rb into app/assets/sounds (WAV)"
  task :generate do
    require_relative "../sounds/generator"

    Sounds::Generator.new.write.each { |path| puts path.relative_path_from(Sounds::Generator::ROOT) }
  end
end
