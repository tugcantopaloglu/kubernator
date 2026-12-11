import { execFileSync } from "node:child_process";
import { mkdir, readFile, writeFile } from "node:fs/promises";
import { resolve } from "node:path";
import { build } from "esbuild";

const output = resolve("../../src/Kubernator.Web/wwwroot/glass");
await mkdir(output, { recursive: true });
await build({
    entryPoints: ["glass-controls.ts", "render-control.tsx"],
    outdir: output,
    alias: { "@": resolve(".") },
    bundle: true,
    external: ["./render-control.js"],
    format: "esm",
    jsx: "automatic",
    target: "es2022",
    minify: true,
    define: { "process.env.NODE_ENV": '"production"' }
});

execFileSync(process.execPath, [
    "node_modules/@tailwindcss/cli/dist/index.mjs", "-i", "glass.css",
    "-o", resolve(output, "glass.css"), "--minify"
], { stdio: "inherit" });

const notices = [
    "Liquid Glass UI — https://github.com/bilalgursen/liquid-glass/tree/81a9f3aa223391c22fc56289734bfc2e73143d9c",
    await readFile("components/liquid-glass/LICENSE", "utf8")
];
for (const name of ["@ui-sdk/core", "@ui-sdk/react", "react", "react-dom", "scheduler", "tailwindcss"]) {
    const directory = resolve("node_modules", name);
    const { version } = JSON.parse(await readFile(resolve(directory, "package.json"), "utf8"));
    notices.push(`${name} ${version}`, await readFile(resolve(directory, "LICENSE"), "utf8"));
}
await writeFile(resolve(output, "third-party-notices.txt"), notices.join("\n\n").replaceAll("\r\n", "\n"));
