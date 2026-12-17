(function () {
  "use strict";
  var root = document.documentElement;
  var key = "forgecms-theme";

  function stored() {
    try {
      var value = window.localStorage.getItem(key);
      return value === "light" || value === "dark" ? value : null;
    } catch (e) {
      return null;
    }
  }

  var saved = stored();
  if (saved !== null) {
    root.setAttribute("data-theme", saved);
  }

  document.addEventListener("DOMContentLoaded", function () {
    var button = document.querySelector("[data-forge-theme-toggle]");
    if (button === null) {
      return;
    }
    function active() {
      var current = root.getAttribute("data-theme");
      if (current !== "light" && current !== "dark") {
        current = window.matchMedia && window.matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light";
      }
      return current;
    }
    // The button is pressed while dark mode is active (also when it comes from prefers-color-scheme).
    function sync() {
      button.setAttribute("aria-pressed", active() === "dark" ? "true" : "false");
    }
    button.hidden = false;
    sync();
    button.addEventListener("click", function () {
      var next = active() === "dark" ? "light" : "dark";
      root.setAttribute("data-theme", next);
      try {
        window.localStorage.setItem(key, next);
      } catch (e) {
        // Storage is unavailable; the choice applies to this page view only.
      }
      sync();
    });
  });
})();
