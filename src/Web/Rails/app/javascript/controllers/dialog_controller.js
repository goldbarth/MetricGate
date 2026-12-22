import { Controller } from "@hotwired/stimulus"

// Modal dialog of DialogComponent (#262, plan "Accessibility": full keyboard operation).
//
// showModal() makes the rest of the page inert. On top of that, Tab and Shift+Tab wrap around inside the
// dialog, so the focus never leaves it, Escape closes it, and closing returns the focus to the element
// that opened it.
const FOCUSABLE = [
  "a[href]",
  "button:not([disabled])",
  "input:not([disabled]):not([type=hidden])",
  "select:not([disabled])",
  "textarea:not([disabled])",
  "[tabindex]:not([tabindex='-1'])"
].join(",")

export default class extends Controller {
  static targets = ["dialog"]

  // The focus moves to the first focusable element (or one marked autofocus), not to the dialog itself.
  open(event) {
    this.opener = event?.currentTarget ?? document.activeElement
    this.dialogTarget.showModal()
    const initial = this.dialogTarget.querySelector("[autofocus]") ?? this.#focusable()[0]
    initial?.focus()
  }

  close() {
    if (this.dialogTarget.open) this.dialogTarget.close()
  }

  keydown(event) {
    if (event.key === "Escape") {
      event.preventDefault()
      this.close()
    } else if (event.key === "Tab") {
      this.#wrapFocus(event)
    }
  }

  restoreFocus() {
    this.opener?.focus()
    this.opener = null
  }

  #focusable() {
    return Array.from(this.dialogTarget.querySelectorAll(FOCUSABLE))
      .filter((element) => element.getClientRects().length > 0)
  }

  #wrapFocus(event) {
    const focusable = this.#focusable()
    if (focusable.length === 0) {
      event.preventDefault()
      return
    }

    const first = focusable[0]
    const last = focusable[focusable.length - 1]
    const inside = this.dialogTarget.contains(document.activeElement)
    if (event.shiftKey && (!inside || document.activeElement === first)) {
      event.preventDefault()
      last.focus()
    } else if (!event.shiftKey && (!inside || document.activeElement === last)) {
      event.preventDefault()
      first.focus()
    }
  }
}
