// Same-origin loader of the Mermaid plugin. mermaid.js is requested only when the page has a mermaid code block; without JavaScript
// (or when a diagram is invalid) the source stays visible. Strict CSP (style-src 'self'): the SVG styles are applied through the CSSOM.
(function () {
  "use strict";
  // The core Markdown pipeline renders a mermaid fence as <pre class="mermaid">source</pre>.
  var blocks = Array.prototype.slice.call(document.querySelectorAll("pre.mermaid"));
  if (blocks.length === 0) {
    return;
  }
  var root = document.documentElement;
  var dark = window.matchMedia ? window.matchMedia("(prefers-color-scheme: dark)") : null;
  var items = blocks.map(function (pre) {
    return { pre: pre, source: pre.textContent || "", host: null, sheets: [] };
  });
  var counter = 0;
  var queue = Promise.resolve();

  function isDark() {
    var theme = root.getAttribute("data-theme");
    return theme === "dark" || (theme !== "light" && dark !== null && dark.matches);
  }

  // Works on the parsed (not yet inserted) SVG and returns the node to insert. An inline style attribute that enters the page
  // is checked against style-src: Firefox drops it, also the one of the root element that holds Mermaid's colors.
  function adopt(svg, item) {
    var sheets = [];
    Array.prototype.forEach.call(svg.querySelectorAll("style"), function (style) {
      var sheet = new CSSStyleSheet();
      sheet.replaceSync(style.textContent || "");
      sheets.push(sheet);
      style.remove();
    });
    [svg].concat(Array.prototype.slice.call(svg.querySelectorAll("[style]"))).forEach(function (element) {
      if (element.hasAttribute("style")) {
        element.setAttribute("data-forge-style", element.getAttribute("style"));
        element.removeAttribute("style");
      }
    });
    item.sheets = sheets;
    var node = document.importNode(svg, true);
    [node].concat(Array.prototype.slice.call(node.querySelectorAll("[data-forge-style]"))).forEach(function (element) {
      if (element.hasAttribute("data-forge-style")) {
        element.style.cssText = element.getAttribute("data-forge-style");
        element.removeAttribute("data-forge-style");
      }
    });
    return node;
  }

  function show(item, svgText) {
    var svg = new DOMParser().parseFromString(svgText, "image/svg+xml").documentElement;
    if (svg.nodeName.toLowerCase() !== "svg") {
      throw new Error("not an svg");
    }
    var node = adopt(svg, item);
    if (item.host === null) {
      item.host = document.createElement("div");
      item.host.className = "forge-mermaid";
      item.pre.after(item.host);
    }
    item.host.replaceChildren(node);
    item.pre.hidden = true;
    document.adoptedStyleSheets = [].concat.apply(
      [],
      items.map(function (i) {
        return i.sheets;
      }),
    );
  }

  function renderAll() {
    var mermaid = window.mermaid;
    mermaid.initialize({
      startOnLoad: false,
      securityLevel: "strict",
      suppressErrorRendering: true,
      theme: isDark() ? "dark" : "default",
    });
    return items.reduce(function (chain, item) {
      return chain.then(function () {
        counter += 1;
        return mermaid.render("forge-mermaid-" + counter, item.source).then(
          function (result) {
            show(item, result.svg);
          },
          function () {
            item.sheets = [];
            if (item.host !== null) {
              item.host.remove();
              item.host = null;
            }
            item.pre.hidden = false;
          },
        );
      });
    }, Promise.resolve());
  }

  function schedule() {
    queue = queue.then(renderAll);
  }

  var script = document.createElement("script");
  script.src = "/_content/NetEvolve.ForgeCMS.Plugins.Diagrams.Mermaid/lib/mermaid/mermaid.min.js";
  script.addEventListener("load", function () {
    if (!window.mermaid) {
      return;
    }
    schedule();
    new MutationObserver(schedule).observe(root, { attributes: true, attributeFilter: ["data-theme"] });
    if (dark !== null && dark.addEventListener) {
      dark.addEventListener("change", schedule);
    }
  });
  document.head.appendChild(script);
})();
