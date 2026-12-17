(function () {
  "use strict";
  if (document.querySelector("pre code") === null) {
    return;
  }
  var script = document.createElement("script");
  script.src = "/_content/NetEvolve.ForgeCMS.Theme.Default/lib/highlightjs/highlight.min.js";
  script.addEventListener("load", function () {
    if (window.hljs) {
      window.hljs.highlightAll();
    }
  });
  document.head.appendChild(script);
})();
