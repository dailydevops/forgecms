// Markdown editor of the ForgeCMS admin: CodeMirror 6 mounted over the server-rendered textarea.
// The textarea stays the source of truth: every change is written back and announced with a native "input" event, so
// Blazor (preview, save, conflict check) does not know the editor exists. Without this script the textarea just works.
import { Compartment, EditorSelection, EditorState } from "@codemirror/state";
import { EditorView, keymap } from "@codemirror/view";
import { defaultKeymap, history, historyKeymap } from "@codemirror/commands";
import { defaultHighlightStyle, syntaxHighlighting } from "@codemirror/language";
import { markdown } from "@codemirror/lang-markdown";

const HOST = "[data-forge-editor]";
const readOnlyMode = new Compartment();
const mounted = new Map(); // host element -> { view, textarea, label, focusEditor }

// --- toolbar and shortcut commands (each returns true when handled; none runs in a read-only editor) ---

const run = (view, spec) => {
  if (view.state.readOnly) {
    return false;
  }

  view.dispatch(view.state.changeByRange(spec), { scrollIntoView: true, userEvent: "input" });
  return true;
};

const wrap = (before, after) => (view) =>
  run(view, (range) => ({
    changes: [
      { from: range.from, insert: before },
      { from: range.to, insert: after },
    ],
    range: EditorSelection.range(range.from + before.length, range.to + before.length),
  }));

// Puts a prefix in front of every line the selection touches.
const prefixLines = (prefix) => (view) =>
  run(view, (range) => {
    const { doc } = view.state;
    const changes = [];
    let added = 0;
    for (let n = doc.lineAt(range.from).number, last = doc.lineAt(range.to).number; n <= last; n++) {
      const text = prefix(n - doc.lineAt(range.from).number);
      changes.push({ from: doc.line(n).from, insert: text });
      added += text.length;
    }

    return { changes, range: EditorSelection.range(range.from + (changes[0]?.insert.length ?? 0), range.to + added) };
  });

const commands = {
  bold: wrap("**", "**"),
  italic: wrap("*", "*"),
  code: wrap("`", "`"),
  link: wrap("[", "](https://)"),
  heading: prefixLines(() => "## "),
  quote: prefixLines(() => "> "),
  bullet: prefixLines(() => "- "),
  numbered: prefixLines((i) => `${i + 1}. `),
};

// Tab is deliberately not bound: it moves the focus on (no keyboard trap).
const shortcuts = keymap.of([
  { key: "Mod-b", run: commands.bold },
  { key: "Mod-i", run: commands.italic },
  { key: "Mod-k", run: commands.link },
  { key: "Mod-e", run: commands.code },
]);

// --- mounting ---

function mount(host) {
  const textarea = document.getElementById(host.dataset.forgeEditor);
  const surface = host.querySelector("[data-editor-surface]");
  if (!textarea || !surface) {
    return;
  }

  const label = document.querySelector(`label[for="${CSS.escape(textarea.id)}"]`);
  const view = new EditorView({
    parent: surface,
    state: EditorState.create({
      doc: textarea.value,
      extensions: [
        readOnlyMode.of(EditorState.readOnly.of(textarea.disabled)),
        shortcuts,
        keymap.of([...defaultKeymap, ...historyKeymap]),
        history(),
        markdown(),
        syntaxHighlighting(defaultHighlightStyle),
        EditorView.lineWrapping,
        EditorView.contentAttributes.of({
          spellcheck: "true",
          lang: textarea.lang || document.documentElement.lang || "en",
          ...(label?.id ? { "aria-labelledby": label.id } : {}),
        }),
        EditorView.updateListener.of((update) => {
          if (update.docChanged) {
            textarea.value = update.state.doc.toString();
            textarea.dispatchEvent(new Event("input", { bubbles: true }));
          }
        }),
      ],
    }),
  });

  host.addEventListener("click", (event) => {
    const button = event.target.closest?.("button[data-editor-command]");
    if (button && commands[button.dataset.editorCommand]?.(view)) {
      view.focus();
    }
  });

  // The textarea is hidden, so a click on the label must reach the editor.
  const focusEditor = () => view.focus();
  label?.addEventListener("click", focusEditor);
  mounted.set(host, { view, textarea, label, focusEditor, readOnly: textarea.disabled });
  host.setAttribute("data-editor-mounted", "");
}

function sync() {
  for (const host of document.querySelectorAll(HOST)) {
    if (!mounted.has(host)) {
      mount(host);
    }
  }

  for (const [host, m] of mounted) {
    if (!host.isConnected) {
      m.label?.removeEventListener("click", m.focusEditor);
      m.view.destroy();
      mounted.delete(host);
    } else if (m.readOnly !== m.textarea.disabled) {
      // Read-only can change while the page is open (the rights are read again); the editor follows the textarea.
      m.readOnly = m.textarea.disabled;
      m.view.dispatch({ effects: readOnlyMode.reconfigure(EditorState.readOnly.of(m.readOnly)) });
    }
  }
}

/**
 * Inserts text at the cursor of the editor over the textarea with the given id (replacing the selection).
 * @param {string} text The text to insert.
 * @param {string} [id] The id of the textarea; "body" by default.
 * @returns {boolean} False when there is no editor (script not mounted yet, or the textarea is used directly) or it is read-only.
 */
export function insertAtCursor(text, id = "body") {
  for (const [host, m] of mounted) {
    if (host.dataset.forgeEditor === id && !m.view.state.readOnly) {
      m.view.dispatch(m.view.state.replaceSelection(text), { scrollIntoView: true, userEvent: "input" });
      m.view.focus();
      return true;
    }
  }

  return false;
}

globalThis.forgeCmsEditor = { insertAtCursor };

// Not in a browser (the build runs this file once to collect the style rules, see build.mjs): nothing to mount.
if (typeof document !== "undefined") {
  new MutationObserver(sync).observe(document.documentElement, {
    childList: true,
    subtree: true,
    attributes: true,
    attributeFilter: ["disabled"],
  });
  sync();
}

// Every style module exists now; one created later would be unstyled (see build.mjs).
globalThis.__forgeStyleModulesSealed = globalThis.__forgeStyleModules?.length;
