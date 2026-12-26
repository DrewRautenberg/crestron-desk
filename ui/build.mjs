// Copies the panel's files and CrComLib into dist/www, ready for `ch5-cli archive`.
import { cpSync, mkdirSync, rmSync } from "node:fs";

rmSync("dist", { recursive: true, force: true });
mkdirSync("dist/www", { recursive: true });
cpSync("src", "dist/www", { recursive: true });
cpSync("node_modules/@crestron/ch5-crcomlib/build_bundles/umd/cr-com-lib.js", "dist/www/cr-com-lib.js");
console.log("Built dist/www");
