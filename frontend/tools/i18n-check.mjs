// Checks the dictionaries against each other and against the source:
//   - pt-BR and en-US must have exactly the same keys and the same {{placeholders}};
//   - every translation key written in the source must exist;
//   - every dictionary entry must be used somewhere.
// Run with `npm run i18n:check`. Pass --list to print the keys found in the source.
import { readFileSync, readdirSync, statSync } from 'node:fs';
import { dirname, extname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const LANGUAGES = ['pt-BR', 'en-US'];
const NAMESPACES = new Set(Object.keys(read('pt-BR')));

function read(language) {
  return JSON.parse(readFileSync(join(root, 'public', 'i18n', `${language}.json`), 'utf8'));
}

function flatten(node, prefix = '', out = new Map()) {
  for (const [key, value] of Object.entries(node)) {
    const path = prefix ? `${prefix}.${key}` : key;
    if (value && typeof value === 'object') flatten(value, path, out);
    else out.set(path, String(value));
  }
  return out;
}

function sources(directory, out = []) {
  for (const name of readdirSync(directory)) {
    const path = join(directory, name);
    if (statSync(path).isDirectory()) sources(path, out);
    else if (['.ts', '.html'].includes(extname(name)) && !name.endsWith('.spec.ts')) out.push(path);
  }
  return out;
}

const placeholders = (text) =>
  [...text.matchAll(/{{\s*(\w+)\s*}}/g)]
    .map((match) => match[1])
    .sort()
    .join(',');

// A key is a quoted dotted path whose first segment is a namespace of the dictionary.
// One that ends in a dot ('roles.' + role) is a prefix completed at run time.
const used = new Set();
const prefixes = new Set();
for (const file of sources(join(root, 'src', 'app'))) {
  for (const match of readFileSync(file, 'utf8').matchAll(
    /['"`]([a-z][A-Za-z]*(?:\.[A-Za-z0-9-]+)*\.?)['"`]/g,
  )) {
    const text = match[1];
    if (!NAMESPACES.has(text.split('.')[0]) || !text.includes('.')) continue;
    if (text.endsWith('.')) prefixes.add(text);
    else used.add(text);
  }
}

if (process.argv.includes('--list')) {
  console.log([...used].sort().join('\n'));
  console.log(
    [...prefixes]
      .sort()
      .map((prefix) => `${prefix}*`)
      .join('\n'),
  );
  process.exit(0);
}

const [base, other] = LANGUAGES.map((language) => flatten(read(language)));
const problems = [];

for (const key of base.keys())
  if (!other.has(key)) problems.push(`${LANGUAGES[1]} is missing "${key}"`);
for (const key of other.keys())
  if (!base.has(key)) problems.push(`${LANGUAGES[0]} is missing "${key}"`);
for (const [key, text] of base) {
  if (other.has(key) && placeholders(text) !== placeholders(other.get(key))) {
    problems.push(`"${key}" has different placeholders in each language`);
  }
}

// A used key may also be the stem of a group, such as the confirmation texts
// ("x.confirmDelete" stands for .title, .message and .confirm).
const isGroup = (key) => [...base.keys()].some((entry) => entry.startsWith(`${key}.`));
for (const key of used) {
  if (!base.has(key) && !isGroup(key))
    problems.push(`the source uses "${key}", which is not in the dictionary`);
}
for (const prefix of prefixes) {
  if (!isGroup(prefix.slice(0, -1)))
    problems.push(`the source builds keys under "${prefix}", which has no entries`);
}

const groups = [...used]
  .filter(isGroup)
  .map((key) => `${key}.`)
  .concat([...prefixes]);
for (const key of base.keys()) {
  if (!used.has(key) && !groups.some((group) => key.startsWith(group))) {
    problems.push(`"${key}" is in the dictionary but nothing uses it`);
  }
}

if (problems.length > 0) {
  console.error(problems.join('\n'));
  console.error(`\n${problems.length} problem(s) in the dictionaries.`);
  process.exit(1);
}
console.log(`Dictionaries are consistent: ${base.size} entries in ${LANGUAGES.join(' and ')}.`);
