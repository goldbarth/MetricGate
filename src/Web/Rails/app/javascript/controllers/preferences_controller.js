import { Controller } from "@hotwired/stimulus"

// Header toggles for theme and scanlines (#259, plan decision 9).
//
// The state lives in the classes of <html> (theme-dark/theme-light, scanlines) and in its data-sound
// attribute. Each toggle stores all three preferences in a plain cookie that the server reads to render
// the matching classes on the first response (UiPreferences). The cookie holds no session data.
const COOKIE_NAME = "metricgate_prefs"
const ONE_YEAR_IN_SECONDS = 60 * 60 * 24 * 365

export default class extends Controller {
  static targets = ["theme", "scanlines"]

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

  get #root() {
    return document.documentElement
  }

  #syncButtons() {
    this.themeTarget.setAttribute("aria-pressed", String(this.#root.classList.contains("theme-light")))
    this.scanlinesTarget.setAttribute("aria-pressed", String(this.#root.classList.contains("scanlines")))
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
