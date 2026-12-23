import { Controller } from "@hotwired/stimulus"

// Header toggles for theme, scanlines (#259, plan decision 9) and sound (#263, plan decision 8).
//
// The state lives in the classes of <html> (theme-dark/theme-light, scanlines) and in its data-sound
// attribute. Each toggle stores all three preferences in a plain cookie that the server reads to render
// the matching classes on the first response (UiPreferences). The cookie holds no session data.
// sound_controller.js reads data-sound before it plays anything; the sound icon and its on/off text
// switch on the same attribute in application.css.
const COOKIE_NAME = "metricgate_prefs"
const ONE_YEAR_IN_SECONDS = 60 * 60 * 24 * 365

export default class extends Controller {
  static targets = ["theme", "scanlines", "sound"]

  // A Turbo restoration visit can show a cached header from before the last toggle.
  connect() {
    this.#syncButtons()
  }

  toggleTheme() {
    const light = !this.#root.classList.contains("theme-light")
    this.#root.classList.toggle("theme-light", light)
    this.#root.classList.toggle("theme-dark", !light)
    this.#persist()
  }

  toggleScanlines() {
    this.#root.classList.toggle("scanlines")
    this.#persist()
  }

  toggleSound() {
    this.#root.dataset.sound = this.#root.dataset.sound === "on" ? "off" : "on"
    this.#persist()
  }

  get #root() {
    return document.documentElement
  }

  #syncButtons() {
    this.themeTarget.setAttribute("aria-pressed", String(this.#root.classList.contains("theme-light")))
    this.scanlinesTarget.setAttribute("aria-pressed", String(this.#root.classList.contains("scanlines")))
    this.soundTarget.setAttribute("aria-pressed", String(this.#root.dataset.sound === "on"))
  }

  #persist() {
    this.#syncButtons()
    const value = new URLSearchParams({
      theme: this.#root.classList.contains("theme-light") ? "light" : "dark",
      scanlines: this.#root.classList.contains("scanlines") ? "on" : "off",
      sound: this.#root.dataset.sound === "on" ? "on" : "off"
    })
    document.cookie = `${COOKIE_NAME}=${value}; Path=/; Max-Age=${ONE_YEAR_IN_SECONDS}; SameSite=Lax; Secure`
  }
}
