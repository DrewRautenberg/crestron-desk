// Copies the panel's files and CrComLib into dist/www, ready for `ch5-cli archive`.
import { cpSync, mkdirSync, readdirSync, rmSync } from "node:fs";

rmSync("dist", { recursive: true, force: true });
mkdirSync("dist/www", { recursive: true });
cpSync("src", "dist/www", { recursive: true });
cpSync("node_modules/@crestron/ch5-crcomlib/build_bundles/umd/cr-com-lib.js", "dist/www/cr-com-lib.js");
// WebXPanel: lets the same page run as a browser XPanel. Its worker file must sit beside it.
const wxp = "node_modules/@crestron/ch5-webxpanel/dist/umd";
cpSync(`${wxp}/index.js`, "dist/www/webxpanel.js");
for (const f of readdirSync(wxp).filter((f) => f.endsWith(".worker.js"))) cpSync(`${wxp}/${f}`, `dist/www/${f}`);
console.log("Built dist/www");
