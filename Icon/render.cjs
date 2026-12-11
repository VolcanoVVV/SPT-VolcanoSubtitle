// Regenerate the embedded PNGs with Node and sharp. An optional argument points to a local sharp installation.
const { mkdir, readFile, readdir } = require("node:fs/promises");
const { join } = require("node:path");
const sharp = require(process.argv[2] || "sharp");

async function renderIcons() {
    const destination = join(__dirname, "Rendered");
    await mkdir(destination, { recursive: true });

    const files = await readdir(__dirname);
    for (const file of files.filter(name => name.endsWith(".svg"))) {
        const source = await readFile(join(__dirname, file), "utf8");
        // Keep the paths and preserve contrast between the primary shapes and their inset details.
        const themed = source.replace(/#E2DFDA/gi, "#635D53").replace(/#2C2722/gi, "#EAE7E0")
            .replace(/<svg\b/, '<svg fill="#EAE7E0"');
        await sharp(Buffer.from(themed))
            .resize(96, 96, { fit: "contain", background: "#00000000" })
            .png()
            .toFile(join(destination, file.replace(/\.svg$/, ".png")));
    }
}

renderIcons().catch(error => {
    console.error(error);
    process.exitCode = 1;
});
