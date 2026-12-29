// Same-origin loader of the giscus plugin. Nothing contacts giscus.app before the visitor clicks "Load comments"; nothing is stored.
(() => {
  if (window.forgeGiscusLoader) {
    return;
  }
  window.forgeGiscusLoader = true;
  const skip = new Set(['data-loader', 'data-provider']);
  document.addEventListener('click', (event) => {
    const button = event.target instanceof Element ? event.target.closest('button[data-giscus-load]') : null;
    const placeholder = button ? button.closest('[data-provider="giscus"]') : null;
    if (!placeholder) {
      return;
    }
    const script = document.createElement('script');
    script.src = 'https://giscus.app/client.js';
    script.async = true;
    script.crossOrigin = 'anonymous';
    for (const { name, value } of Array.from(placeholder.attributes)) {
      if (name.startsWith('data-') && !skip.has(name)) {
        script.setAttribute(name, value);
      }
    }
    const container = document.createElement('div');
    container.className = 'giscus';
    container.appendChild(script);
    placeholder.replaceChildren(container);
  });
})();
