// Arrow keys on the crop area move the crop (handled by the Blazor component); they must not scroll the page as well. Blazor can
// only prevent the default action for every key of an element, which would trap Tab, so this is done here. Delegated, because the
// crop page is also reached by navigation without a reload. Alt, Ctrl and Meta stay with the browser (Alt+Left goes back).
document.addEventListener("keydown", (e) => {
  if (e.target.id === "crop-frame" && e.key.startsWith("Arrow") && !e.ctrlKey && !e.altKey && !e.metaKey) {
    e.preventDefault();
  }
});
