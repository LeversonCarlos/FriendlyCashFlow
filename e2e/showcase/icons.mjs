// Draws every icon file of the application from the one drawing, frontend/public/icons/icon.svg:
// the favicon, the icons of the installed application (PWA) and the one of the README.
// Run it after changing the drawing: npm run icons
import { chromium } from '@playwright/test';
import { readFileSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const at = (path) => fileURLToPath(new URL(`../../${path}`, import.meta.url));
const ICONS = 'frontend/public/icons';
const source = readFileSync(at(`${ICONS}/icon.svg`), 'utf8');

// The same mark is written inside the application, where it is part of the page. It must not drift.
const logo = readFileSync(at('frontend/src/app/shared/logo.ts'), 'utf8');
for (const [, path] of source.matchAll(/ d="([^"]+)"/g)) {
  if (!logo.includes(`d="${path}"`)) {
    throw new Error(`shared/logo.ts does not draw "${path}": keep it equal to icons/icon.svg`);
  }
}

const tile = /<rect [^>]*\/>/;
if (!tile.test(source))
  throw new Error('icon.svg is expected to start with the <rect> of its tile');
const background = /<rect [^>]*fill="([^"]+)"/.exec(source)[1];

/**
 * The tile without round corners: whoever shows it cuts its own shape (Android, iOS). A round cut
 * only promises the middle 80%, so the lines are drawn a little smaller to keep air around them.
 */
const lines = source.replace(tile, '').replace(/<\/?svg[^>]*>/g, '');
const fullBleed =
  `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 48 48"><rect width="48" height="48" fill="${background}"/>` +
  `<g transform="translate(24 24) scale(.84) translate(-24 -24)">${lines}</g></svg>`;
/** Only the lines, in one colour and without the tile, for systems that tint the icon themselves. */
const monochrome = source.replace(tile, '').replace(/stroke="#[0-9a-fA-F]+"/g, 'stroke="#fff"');

const browser = await chromium.launch({
  channel: process.env.FCF_BROWSER_CHANNEL || undefined,
});

async function draw(svg, size) {
  const page = await browser.newPage({
    viewport: { width: size, height: size },
  });
  await page.setContent(
    `<style>html,body{margin:0;background:transparent}svg{display:block;width:${size}px;height:${size}px}</style>${svg}`,
  );
  const png = await page.screenshot({ omitBackground: true });
  await page.close();
  return png;
}

/** An .ico is a small directory followed by the pictures, which may be PNG as they are. */
function ico(pictures) {
  const header = Buffer.alloc(6 + 16 * pictures.length);
  header.writeUInt16LE(1, 2);
  header.writeUInt16LE(pictures.length, 4);
  let offset = header.length;
  pictures.forEach(({ size, png }, index) => {
    const entry = 6 + 16 * index;
    header.writeUInt8(size, entry);
    header.writeUInt8(size, entry + 1);
    header.writeUInt16LE(1, entry + 4);
    header.writeUInt16LE(32, entry + 6);
    header.writeUInt32LE(png.length, entry + 8);
    header.writeUInt32LE(offset, entry + 12);
    offset += png.length;
  });
  return Buffer.concat([header, ...pictures.map((picture) => picture.png)]);
}

const files = {
  [`${ICONS}/icon-192.png`]: await draw(source, 192),
  [`${ICONS}/icon-512.png`]: await draw(source, 512),
  [`${ICONS}/icon-maskable-192.png`]: await draw(fullBleed, 192),
  [`${ICONS}/icon-maskable-512.png`]: await draw(fullBleed, 512),
  [`${ICONS}/icon-monochrome-512.png`]: await draw(monochrome, 512),
  [`${ICONS}/apple-touch-icon.png`]: await draw(fullBleed, 180),
  'frontend/public/favicon.ico': ico(
    await Promise.all(
      [16, 32, 48].map(async (size) => ({
        size,
        png: await draw(source, size),
      })),
    ),
  ),
};
await browser.close();

for (const [path, content] of Object.entries(files)) {
  writeFileSync(at(path), content);
  console.log(path, content.length);
}
