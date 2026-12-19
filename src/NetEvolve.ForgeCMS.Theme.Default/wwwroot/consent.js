(function () {
  "use strict";
  var key = "forgecms-consent";
  var banner = document.querySelector("[data-forge-consent]");
  if (banner === null) {
    return;
  }
  var version = banner.getAttribute("data-version") || "";
  var months = parseInt(banner.getAttribute("data-months"), 10);
  if (!(months >= 1 && months <= 12)) {
    months = 6;
  }
  var status = "declined";
  var reopened = false;

  // Any failure (no storage, bad JSON, wrong shape, other version, expired, date in the future) means: no valid choice.
  function stored() {
    try {
      var value = JSON.parse(window.localStorage.getItem(key));
      var made = new Date(value.date);
      var until = new Date(made.getTime());
      until.setMonth(until.getMonth() + months);
      var now = new Date();
      if ((value.choice === "accepted" || value.choice === "declined") && value.version === version && made <= now && now < until) {
        return value.choice;
      }
    } catch (e) {
      // Treated like no choice.
    }
    return null;
  }

  function announce() {
    document.dispatchEvent(new CustomEvent("forgecms:consent", { detail: { status: status } }));
  }

  function choose(choice) {
    status = choice;
    try {
      window.localStorage.setItem(key, JSON.stringify({ choice: choice, date: new Date().toISOString(), version: version }));
    } catch (e) {
      // Storage is unavailable; the choice applies to this page view only.
    }
    banner.hidden = true;
    announce();
    var open = document.querySelector("[data-forge-consent-open]");
    if (reopened && open !== null) {
      open.focus();
    }
    reopened = false;
  }

  // Hosts and plugins read the choice with ForgeConsent.status() or listen for "forgecms:consent" on document.
  window.ForgeConsent = {
    status: function () {
      return status;
    },
  };

  function onClick(selector, handler) {
    var element = document.querySelector(selector);
    if (element !== null) {
      element.addEventListener("click", handler);
    }
    return element;
  }

  function start() {
    var saved = stored();
    status = saved === null ? "declined" : saved;
    banner.hidden = saved !== null;
    onClick("[data-forge-consent-accept]", function () {
      choose("accepted");
    });
    onClick("[data-forge-consent-decline]", function () {
      choose("declined");
    });
    var open = onClick("[data-forge-consent-open]", function () {
      reopened = true;
      banner.hidden = false;
      banner.focus();
    });
    if (open !== null) {
      open.hidden = false;
    }
    announce();
  }

  if (document.readyState === "loading") {
    document.addEventListener("DOMContentLoaded", start);
  } else {
    start();
  }
})();
