// Builds the editor: one script and one stylesheet, written to the directory given as argument (the build output,
// never the source tree).
//
// Style rules: CodeMirror injects its rules as a <style> element at runtime, which the admin's policy ("style-src 'self'")
// blocks. So style-mod is patched at bundle time: its modules register themselves, and "mount" injects nothing. The
// rules are collected by running the very same code once in Node (the class names come from a counter, so identical
// code yields identical names) and written to editor.css, which the page loads as a <link>.
import { build } from "esbuild";
import { existsSync, mkdirSync, readdirSync, readFileSync, writeFileSync } from "node:fs";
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
  banner: { js: "/*! Licenses of the bundled packages: editor.licenses.txt */" },
  logLevel: "warning",
  plugins: [noRuntimeStyles],
};

mkdirSync(out, { recursive: true });
const main = await build({ ...common, format: "esm", outfile: join(out, "editor.js"), metafile: true });

// editor.licenses.txt: name, version and license text of every package that ends up in the bundle (taken from the
// metafile, not from a list), sorted by name, LF line endings. A bundled package without a license file fails the build.
const packages = new Map();
for (const input of Object.keys(Object.values(main.metafile.outputs)[0].inputs)) {
  const at = input.lastIndexOf("node_modules/");
  if (at < 0) continue;
  const parts = input.slice(at + "node_modules/".length).split("/");
  const name = parts[0].startsWith("@") ? `${parts[0]}/${parts[1]}` : parts[0];
  packages.set(name, input.slice(0, at + "node_modules/".length) + name);
}

const entries = [...packages.keys()].sort().map((name) => {
  const dir = resolve(here, packages.get(name));
  const file = readdirSync(dir).find((f) => /^(licen[sc]e|copying)(\.[a-z]+)?$/i.test(f));
  if (!file) {
    throw new Error(`The bundled package ${name} has no license file (LICENSE, LICENCE, COPYING) in ${dir}; it cannot be shipped.`);
  }
  const version = JSON.parse(readFileSync(join(dir, "package.json"), "utf8")).version;
  const text = readFileSync(join(dir, file), "utf8").replace(/\r\n?/g, "\n").trim();
  return `==== ${name} ${version} ====\n\n${text}\n`;
});
const licenses = entries.join("\n");
const counted = licenses.split("\n").filter((l) => /^==== \S+ \S+ ====$/.test(l)).length;
if (packages.size === 0 || counted !== packages.size) {
  throw new Error(`editor.licenses.txt has ${counted} entries for ${packages.size} bundled packages.`);
}
writeFileSync(join(out, "editor.licenses.txt"), licenses);
console.log(`ForgeCMS editor: ${packages.size} bundled packages, licenses written to editor.licenses.txt`);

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
