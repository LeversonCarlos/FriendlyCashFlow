// Puts the pictures taken by capture.spec.ts and the words of guide.pt-BR.json together in one
// page, and prints that page to PDF with the same browser the tests use.

import { chromium } from '@playwright/test';
import { existsSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const evidence = join(here, '..', 'evidence');
const envFile = join(here, '..', '.env.local');
if (existsSync(envFile)) process.loadEnvFile(envFile);

const guide = JSON.parse(readFileSync(join(here, 'guide.pt-BR.json'), 'utf8'));
const missing = [];

const escape = (text) =>
  text.replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' })[c]);

const paragraphs = (lines = []) => lines.map((line) => `<p>${escape(line)}</p>`).join('\n');

function picture(name, kind) {
  if (!existsSync(join(evidence, 'screens', `${name}.png`))) {
    missing.push(name);
    return '';
  }
  return `<img class="${kind}" src="screens/${name}.png" alt="">`;
}

function section(item, index) {
  const points = item.points?.length
    ? `<ul>${item.points.map((point) => `<li>${escape(point)}</li>`).join('')}</ul>`
    : '';
  const phone = item.phone?.length
    ? `<div class="phones">${item.phone.map((name) => picture(name, 'phone')).join('')}</div>`
    : '';
  return `
    <section>
      <h2><span class="number">${index + 1}</span>${escape(item.title)}</h2>
      ${paragraphs(item.text)}
      ${points}
      ${item.screens.map((name) => picture(name, 'screen')).join('\n')}
      ${phone}
    </section>`;
}

const html = `<!doctype html>
<html lang="pt-BR">
<head>
<meta charset="utf-8">
<title>${escape(guide.title)}: ${escape(guide.subtitle)}</title>
<style>
  @font-face { font-family: 'Archivo Variable'; src: url('../../frontend/node_modules/@fontsource-variable/archivo/files/archivo-latin-wdth-normal.woff2'); font-weight: 100 900; font-stretch: 62% 125%; }
  @page { size: A4; margin: 16mm 15mm 18mm; }
  * { box-sizing: border-box; }
  body { margin: 0; color: #1c1a12; font: 10.5pt/1.5 'Archivo Variable', 'Segoe UI', system-ui, sans-serif; }
  h1, h2 { font-stretch: 74%; font-weight: 750; word-spacing: 0.13em; margin: 0; }
  p { margin: 0 0 7pt; max-width: 72ch; }
  ul { margin: 0 0 8pt; padding-left: 15pt; max-width: 72ch; }
  li { margin-bottom: 2pt; }

  .cover { height: 262mm; display: flex; flex-direction: column; justify-content: center; page-break-after: always; }
  .cover .label { width: 120mm; padding: 5pt; background: #fff; }
  .cover .frame { padding: 17pt 17pt 13pt; }
  .cover h1 { font-size: 30pt; line-height: 1.05; padding-bottom: 12pt; border-bottom: 1px solid #1c1a12; }
  .cover .subtitle { margin: 12pt 0 0; font-size: 13pt; }
  .cover .date { margin: 4pt 0 0; color: #5e5b4f; }
  .cloth { background: #f6b91b; padding: 40mm 22mm; height: 100%; display: flex; align-items: center; print-color-adjust: exact; -webkit-print-color-adjust: exact; }

  .intro { page-break-after: always; }
  .intro h2, .closing h2 { font-size: 16pt; margin-bottom: 8pt; }
  .contents { margin: 12pt 0 0; padding: 0; list-style: none; columns: 2; max-width: none; border-top: 1px solid #1c1a12; padding-top: 8pt; }
  .contents li { break-inside: avoid; }
  .contents .n { display: inline-block; width: 18pt; color: #5e5b4f; font-variant-numeric: tabular-nums; }

  section { page-break-before: always; }
  section h2 { font-size: 16pt; margin-bottom: 8pt; padding-top: 6pt; border-top: 1px solid #1c1a12; }
  .number { display: inline-block; min-width: 20pt; color: #5e5b4f; font-variant-numeric: tabular-nums; }
  img.screen { display: block; width: 100%; margin: 8pt 0 0; border: 1px solid #bdb9a8; break-inside: avoid; }
  .phones { display: flex; gap: 10pt; margin-top: 8pt; break-inside: avoid; }
  img.phone { width: 30%; border: 1px solid #bdb9a8; }
  .closing { page-break-before: always; }
</style>
</head>
<body>
  <div class="cover"><div class="cloth"><div class="label"><div class="frame">
    <h1>${escape(guide.title)}</h1>
    <p class="subtitle">${escape(guide.subtitle)}</p>
    <p class="date">${new Intl.DateTimeFormat('pt-BR', { dateStyle: 'long' }).format(new Date())}</p>
  </div></div></div></div>

  <div class="intro">
    <h2>O que é</h2>
    ${paragraphs(guide.intro)}
    <ol class="contents">
      ${guide.sections.map((item, index) => `<li><span class="n">${index + 1}</span>${escape(item.title)}</li>`).join('')}
    </ol>
  </div>

  ${guide.sections.map(section).join('\n')}

  <div class="closing">
    <h2>${escape(guide.closing.title)}</h2>
    ${paragraphs(guide.closing.text)}
  </div>
</body>
</html>`;

const page = join(evidence, 'guia.html');
const pdf = join(evidence, 'Friendly Cash Flow - Guia.pdf');
writeFileSync(page, html, 'utf8');

const browser = await chromium.launch({ channel: process.env.FCF_BROWSER_CHANNEL || undefined });
try {
  const tab = await browser.newPage();
  await tab.goto(pathToFileURL(page).href, { waitUntil: 'load' });
  await tab.pdf({ path: pdf, format: 'A4', printBackground: true, preferCSSPageSize: true });
} finally {
  await browser.close();
}

if (missing.length > 0) console.warn(`Pictures not found, left out of the guide: ${missing.join(', ')}`);
console.log(`Guide written to ${pdf}`);
