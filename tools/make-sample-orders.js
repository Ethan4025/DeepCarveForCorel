// Generates ui/sample-orders.json: a large, deterministic SAMPLE order set used by the Phase 0
// stub client and the browser preview. Not real customer data. Run: node tools/make-sample-orders.js
const fs = require("fs");
const path = require("path");

let seed = 20261203;
const rnd = () => (seed = (seed * 1664525 + 1013904223) >>> 0) / 4294967296;
const pick = a => a[Math.floor(rnd() * a.length)];
const int = (lo, hi) => lo + Math.floor(rnd() * (hi - lo + 1));

const families = ["Harrison", "Okafor", "Nguyen", "Vandenberg-Castellanos", "Smith", "O'Malley", "Petrov",
  "Garcia", "Kowalski", "Montgomery", "Lee", "St. Clair", "Abernathy", "Schwarzenegger-Whitfield", "Brown",
  "Tanaka", "Fitzgerald", "DiMaggio", "Johnson", "Rosenbaum", "Yoder", "MacAllister", "Dubois", "Papadopoulos",
  "Ramirez", "Chen", "Whitaker", "Hollingsworth", "Baker", "Zimmerman", "Olsen", "Thibodeaux"];
const firsts = ["Robert A.", "Mary Ellen", "James", "Dorothy M.", "William \"Bill\"", "Patricia", "Thanh",
  "Ngozi", "Elizabeth Anne", "Charles", "Margaret", "Joseph P.", "Helen", "Walter", "Ruth Evelyn", "Frank"];
const orgs = [["0002", "Gemstone Memorials"], ["0002", "Gemstone Memorials"], ["0002", "Gemstone Memorials"],
  ["0007", "Heritage Monument Co."], ["0011", "Riverside Memorial Works"], ["0015", "Three Rivers Granite & Bronze"]];
const statuses = ["Draft", "Pending", "Pending", "Need to Revise", "Proof in Process", "Proof in Process",
  "Approved", "Approved", "Approved", "Rejected"];
const granites = ["Jet Black", "Blue Pearl", "Barre Gray", "India Mahogany", "India Mist", "Lake Superior Green",
  "American Bouquet", "Bahama Blue", "Georgia Gray", "Dakota Mahogany"];
const epitaphs = ["Beloved Father", "Forever in Our Hearts", "Together Forever", "Gone Fishing", null, null,
  "In God's Care", "Loving Wife, Mother and Grandmother — Her Light Still Guides Us", null];
const pieceSets = [
  [["Tablet", 36, 24, 6, "Polish 2 / Balance Rock Pitch"], ["Base", 48, 14, 8, "Polish Top / Balance Rock Pitch"]],
  [["Tablet", 24, 20, 6, "Polish 2 / Balance Rock Pitch"], ["Base", 30, 12, 6, "Polish Top / Balance Rock Pitch"]],
  [["Flat Marker", 24, 12, 4, "Polish Top / Sawn Sides"]],
  [["Bevel Marker", 24, 12, 6, "Polish Top / Rock Pitch Sides"]],
  [["Slant", 24, 10, 16, "Polish Face / Balance Rock Pitch"], ["Base", 30, 14, 6, "Polish Top / Balance Rock Pitch"]],
  [["Tablet", 60, 28, 8, "All Polish"], ["Base", 72, 14, 10, "Polish Top / Balance Rock Pitch"],
   ["Granite Vase", 7, 10, 7, "All Polish"], ["Granite Vase", 7, 10, 7, "All Polish"]],
  [["Tablet", 42, 26, 8, "Polish 2 / Balance Rock Pitch"], ["Base", 54, 14, 8, "Polish Top / Balance Rock Pitch"],
   ["Granite Vase", 6, 9, 6, "All Polish"]],
  [["Bench Seat", 48, 4, 14, "All Polish"], ["Bench Leg", 14, 16, 4, "All Polish"], ["Bench Leg", 14, 16, 4, "All Polish"],
   ["Base", 54, 6, 20, "Polish Top / Balance Rock Pitch"], ["Granite Vase", 6, 9, 6, "All Polish"]],
];
const stages = ["Design", "Design", "Plotting", "Plotting", "Blasting", "Finishing"];
const pad = (n, w) => String(n).padStart(w, "0");

const orders = [];
for (let i = 0; i < 64; i++) {
  const [orgNo, org] = pick(orgs);
  const orderId = `${orgNo}-26-${pad(52 - i + 60, 4)}`;
  const family = pick(families);
  const status = pick(statuses);
  const day = new Date(Date.UTC(2026, 11, 2) - i * 86400000 * (0.4 + rnd()));
  const granite = pick(granites);
  const companion = rnd() < 0.4;
  const born = int(1928, 1962);
  const names = companion ? [`${pick(firsts)} ${family}`, `${pick(firsts)} ${family}`] : [`${pick(firsts)} ${family}`];
  const dates = names.map((_, k) => `${born + k * 2} – ${k === 1 && rnd() < 0.5 ? "" : int(2019, 2026)}`.trim());
  const items = pick(pieceSets).map((p, k) => ({
    orderId, itemNumber: k + 1, pieceType: p[0], widthInches: p[1], heightInches: p[2], thicknessInches: p[3],
    granite: p[0] === "Granite Vase" && rnd() < 0.3 ? pick(granites) : granite, finishing: p[4],
    productionStage: status === "Approved" ? pick(stages) : "Design",
    proofStatus: status === "Proof in Process" && k > 0 && rnd() < 0.5 ? "Approved" : status,
  }));
  items.forEach((it, k) => {
    // services and the plot files they need come from DeepCarve; SAMPLE rules (see GetPlotRulesAsync)
    const h = (i * 7 + k * 3) % 10;
    it.services = ["Sandblast"].concat(h < 3 ? ["Etching"] : h === 3 ? ["Shape Carving"] : h === 4 ? ["Ceramic Photo"] : []);
    const two = (it.pieceType === "Tablet" && (it.services.includes("Etching") || it.services.includes("Shape Carving"))) ||
                (it.pieceType === "Base" && it.services.includes("Etching"));
    it.plotFilesRequired = two ? 2 : 1;
  });
  orders.push({
    orderId, familyLastName: family, organization: org, status,
    receivedOn: day.toISOString().slice(0, 10),
    proofVersion: { "Draft": 0, "Pending": int(0, 1), "Need to Revise": int(1, 3), "Proof in Process": int(0, 3),
      "Rejected": int(1, 4), "Approved": int(0, 3) }[status],
    inscription: { names, dates, dateFormat: pick(["YYYY", "MMM D, YYYY", "MM/DD/YYYY"]), other: pick(epitaphs) || undefined },
    items,
  });
}
const out = path.join(__dirname, "..", "ui", "sample-orders.json");
fs.writeFileSync(out, JSON.stringify(orders, null, 1));
console.log(`${orders.length} orders, ${orders.reduce((n, o) => n + o.items.length, 0)} pieces -> ${out}`);
