// Builds the editor: one script and one stylesheet, written to the directory given as argument (the build output,
// never the source tree).
//
// Style rules: CodeMirror injects its rules as a <style> element at runtime, which the admin's policy ("style-src 'self'")
// blocks. So style-mod is patched at bundle time: its modules register themselves, and "mount" injects nothing. The
// rules are collected by running the very same code once in Node (the class names come from a counter, so identical
// code yields identical names) and written to editor.css, which the page loads as a <link>.
import { build } from "esbuild";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import vm from "node:vm";

const here = dirname(fileURLToPath(import.meta.url));
const out = resolve(process.argv[2] ?? join(here, "dist"));

const patch = (source, from, to) => {
  if (!source.includes(from)) {
    throw new Error(`style-mod changed, the patch does not apply any more: ${from}`);
  }

  return source.replace(from, to);
};

const noRuntimeStyles = {
  name: "no-runtime-styles",
  setup(b) {
    b.onLoad({ filter: /style-mod[\\/]src[\\/]style-mod\.js$/ }, (args) => {
      let source = readFileSync(args.path, "utf8");
      source = patch(source, "this.rules = []", "this.rules = []; (globalThis.__forgeStyleModules ??= []).push(this)");
      source = patch(
        source,
        "static mount(root, modules, options) {",
        `static mount(root, modules) {
    for (const m of Array.isArray(modules) ? modules : [modules]) {
      if (!globalThis.__forgeStyleModules.includes(m) || globalThis.__forgeStyleModules.indexOf(m) >= globalThis.__forgeStyleModulesSealed) {
        console.warn("ForgeCMS editor: a style module was created after start and stays unstyled.");
      }
    }
    return
  }
  static mountOriginal(root, modules, options) {`,
      );
      // The code behind "mount" is unreachable now; make sure it can never create a <style> element.
      source = patch(source, 'doc.createElement("style")', "(() => { throw new Error('no runtime styles'); })()");
      return { contents: source, loader: "js" };
    });
  },
};

const common = {
  entryPoints: [join(here, "src", "editor.js")],
  bundle: true,
  minify: true,
  target: "es2022",
  legalComments: "none",
  logLevel: "warning",
  plugins: [noRuntimeStyles],
};

mkdirSync(out, { recursive: true });
await build({ ...common, format: "esm", outfile: join(out, "editor.js") });

const collector = await build({ ...common, format: "iife", write: false, outfile: "collector.js" });
const sandbox = { console };
vm.runInNewContext(collector.outputFiles[0].text, sandbox);
const modules = sandbox.__forgeStyleModules ?? [];
if (modules.length === 0) {
  throw new Error("No CodeMirror style rules were collected.");
}

// ASCII only (the class names start with a non-ASCII letter), so the file is right whatever encoding it is served with.
const css = modules
  .flatMap((m) => m.rules)
  .join("\n")
  .replace(/[^\x00-\x7f]/gu, (c) => `\\${c.codePointAt(0).toString(16)} `);
writeFileSync(join(out, "editor.css"), css + "\n");
