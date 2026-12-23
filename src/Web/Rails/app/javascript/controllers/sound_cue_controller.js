import { Controller } from "@hotwired/stimulus"

// Announces a sound effect when its element appears, for example a success state rendered by a page or
// appended by a Turbo Stream (#263). sound_controller.js decides whether it is played. A Turbo cache
// preview shows a page again before it is fetched; it stays silent, the fresh page cues the sound.
export default class extends Controller {
  static values = { name: String }

  connect() {
    if (document.documentElement.hasAttribute("data-turbo-preview")) return
    this.dispatch("play", { prefix: "sound", detail: { name: this.nameValue } })
  }
}
