const fs = require("node:fs");
const vm = require("node:vm");
const html = fs.readFileSync("web/index.html", "utf8");
const scripts = [...html.matchAll(/<script>([\s\S]*?)<\/script>/gi)];
if (scripts.length !== 1) throw new Error("Expected exactly one inline application script.");
new vm.Script(scripts[0][1], { filename: "web/index.html" });
for (const required of ["id=\"dashboard\"", "id=\"tradeForm\"", "id=\"history\"", "id=\"lbankChart\"", "id=\"lbankSymbolSearch\"", "id=\"lbankSymbolResults\"", "id=\"lbankChartCanvas\"", "localStorage", "getLbank", "getBiQuote", "lbankLoadSymbols", "lbankLoadChart"]) {
  if (!html.includes(required)) throw new Error("Missing required web feature marker: " + required);
}
if (html.includes("getBybit") || html.includes("bybit.com") || html.includes("Bybit Perpetual")) {
  throw new Error("Bybit integration must be removed from the web application.");
}
console.log("Web application syntax and required feature checks passed.");
