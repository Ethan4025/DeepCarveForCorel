// Tiny static server for previewing the docker UI (ui/) in a browser, outside CorelDRAW.
// Run: node tools/preview-server.js   ->  http://localhost:4173
const http = require("http");
const fs = require("fs");
const path = require("path");
const root = path.join(__dirname, "..", "ui");
const types = { ".html": "text/html", ".css": "text/css", ".js": "text/javascript",
  ".json": "application/json", ".svg": "image/svg+xml", ".png": "image/png",
  ".woff2": "font/woff2" };
http.createServer((req, res) => {
  const rel = decodeURIComponent(req.url.split("?")[0]);
  const file = path.normalize(path.join(root, rel === "/" ? "index.html" : rel));
  if (!file.startsWith(root)) { res.writeHead(403); return res.end(); }
  fs.readFile(file, (err, data) => {
    if (err) { res.writeHead(404); return res.end("not found"); }
    res.writeHead(200, { "Content-Type": types[path.extname(file)] || "application/octet-stream",
      "Cache-Control": "no-store" });
    res.end(data);
  });
}).listen(4173, "127.0.0.1", () => console.log("DeepCarve docker preview: http://localhost:4173"));
