// Assemble l'aperçu publiable en une seule page : CSS et JavaScript intégrés, aucune ressource externe.
// Entrée : dist-apercu/ (vite build --mode apercu). Sortie : dist-apercu/cockpit-apercu.html
import { readFileSync, readdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";

const dossier = new URL("../dist-apercu/", import.meta.url).pathname;
const assets = join(dossier, "assets");
const fichiers = readdirSync(assets);
const lire = (ext) => fichiers.filter((f) => f.endsWith(ext)).map((f) => readFileSync(join(assets, f), "utf8")).join("\n");

const css = lire(".css");
const js = lire(".js").replace(/<\/script/gi, "<\\/script");

const page = `<title>Cockpit</title>
<style>
${css}
</style>
<div id="root"></div>
<script type="module">
${js}
</script>
`;

const sortie = join(dossier, "cockpit-apercu.html");
writeFileSync(sortie, page);
console.log(`Aperçu : ${sortie} (${Math.round(page.length / 1024)} Ko)`);
