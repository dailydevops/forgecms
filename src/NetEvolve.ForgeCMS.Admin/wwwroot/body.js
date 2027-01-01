// A large body must not travel in one SignalR message: above the circuit's receive limit (32 KB by default) the connection is
// closed and the unsaved text is lost. Blazor's own "input" event carries the whole value (twice), so for a large value it is
// kept from Blazor and sent as ordered parts instead. The limit stays as it is (issue #640).
(() => {
  const LARGE = 12000; // bytes as JSON; two copies plus the envelope stay below 32 KB
  const PART = 4096; // UTF-16 units; at worst 6 bytes each as JSON
  const encoder = new TextEncoder();

  Blazor.registerCustomEventType("forgebody", { createEventArgs: (e) => e.detail });

  // Capture phase on the document: runs before Blazor's delegated listener and also without the editor (plain textarea).
  document.addEventListener(
    "input",
    (e) => {
      const host = e.target.id === "body" && e.target.parentElement.querySelector("[data-forge-editor]");
      const value = e.target.value;
      if (!host || encoder.encode(JSON.stringify(value)).length <= LARGE) {
        return;
      }

      e.stopPropagation();
      // All parts are dispatched at once: they reach the server in order and before any later click (save).
      for (let start = 0, end = 0; start < value.length; start = end) {
        end = Math.min(start + PART, value.length);
        const last = value.charCodeAt(end - 1);
        if (end < value.length && last >= 0xd800 && last <= 0xdbff) {
          end--; // never split a surrogate pair
        }

        const detail = { first: start === 0, last: end === value.length, text: value.slice(start, end) };
        // From the editor's host, not the textarea: for a form field Blazor would attach the whole value again.
        host.dispatchEvent(new CustomEvent("forgebody", { bubbles: true, detail }));
      }
    },
    true,
  );
})();
