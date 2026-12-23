import { Controller } from "@hotwired/stimulus"

// Plays the UI sound effects (#263, plan "Motion and sound", decision 8).
//
// Elements announce a sound with a bubbling "sound:play" event whose detail names it (allow, deny,
// success); sound_cue_controller.js dispatches it for rendered states such as the success state, and the
// check demo (#271) can dispatch it directly. The layout listens on <body>.
//
// Sound is off unless <html data-sound="on">, which only the header toggle sets (default: muted). While
// muted nothing is created, loaded or played, so no audio starts before the user unmutes.
export default class extends Controller {
  static values = { sources: Object }

  connect() {
    this.audio = {}
  }

  play({ detail }) {
    if (document.documentElement.dataset.sound !== "on") return

    const name = detail?.name
    const source = this.sourcesValue[name]
    if (!source) return

    const audio = (this.audio[name] ??= new Audio(source))
    audio.currentTime = 0
    // The browser may still refuse playback (autoplay policy); a missing effect is not an error.
    audio.play()?.catch(() => {})
  }
}
