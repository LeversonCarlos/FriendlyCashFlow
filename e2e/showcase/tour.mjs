// Joins the pictures of the showcase into one short animation for the top of the README.
// It needs ffmpeg on the PATH; the pictures come from `npm run showcase`, which runs this at the end.
import { spawnSync } from 'node:child_process';
import { existsSync, statSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const folder = fileURLToPath(new URL('../../.docs/images/', import.meta.url));
const SCREENS = ['home', 'entries', 'cards', 'cashflow', 'budget'];
const SHOWN = 2.8; // seconds a screen stays still
const FADE = 0.5; // seconds from one screen to the next
const WIDTH = 960;
const FPS = 12;

// A palette is made of what fills the screen, and the few words in red or green would be lost to
// the nearest brown. Whatever builds one sees a box of each of those colours, which is never drawn.
const RARE = ['#f08a8a', '#ff9c8f', '#dc4a4b', '#7fd3a0', '#4fae7a'];
const rare = RARE.map((colour, index) => `drawbox=${index * 40}:0:40:40:${colour}:fill`).join(',');

// The first screen comes again at the end, only as where the last fade goes: the loop has no jump.
const frames = [...SCREENS, SCREENS[0]];
const inputs = frames.flatMap((name, index) => [
  '-loop',
  '1',
  '-t',
  String(index === frames.length - 1 ? FADE : SHOWN + FADE),
  '-i',
  `${name}.png`,
]);

const steps = frames.map(
  (_, index) => `[${index}:v]scale=${WIDTH}:-2:flags=lanczos,fps=${FPS},format=rgb24[s${index}]`,
);
let last = 's0';
for (let index = 1; index < frames.length; index++) {
  steps.push(
    `[${last}][s${index}]xfade=transition=fade:duration=${FADE}:offset=${index * SHOWN}[x${index}]`,
  );
  last = `x${index}`;
}
// One palette for the whole animation keeps the flat colours of the screens steady between frames.
steps.push(
  `[${last}]split[a][b]`,
  `[a]${rare},palettegen=max_colors=255:stats_mode=full[p]`,
  '[b][p]paletteuse=dither=none:diff_mode=rectangle',
);

const run = spawnSync(
  'ffmpeg',
  ['-y', '-v', 'error', ...inputs, '-filter_complex', steps.join(';'), '-loop', '0', 'tour.gif'],
  {
    cwd: folder,
    stdio: 'inherit',
  },
);
if (run.error)
  throw new Error(
    `ffmpeg could not be started (${run.error.message}); the animation was not built`,
  );
if (run.status !== 0) process.exit(run.status ?? 1);
console.log(`tour.gif ${(statSync(`${folder}tour.gif`).size / 1024).toFixed(0)} KB`);

// The film of the phone: the frames the showcase collected, each shown for as long as it was on the screen.
const film = fileURLToPath(new URL('../test-results/film/', import.meta.url));
if (existsSync(`${film}frames.txt`)) {
  const look =
    `fps=10,scale=320:-2:flags=lanczos,split[a][b];[a]${rare},palettegen=max_colors=255:stats_mode=full[p];` +
    '[b][p]paletteuse=dither=none:diff_mode=rectangle';
  const phone = spawnSync(
    'ffmpeg',
    [
      '-y',
      '-v',
      'error',
      '-f',
      'concat',
      '-safe',
      '0',
      '-i',
      'frames.txt',
      '-filter_complex',
      look,
      '-loop',
      '0',
      `${folder}phone-tour.gif`,
    ],
    { cwd: film, stdio: 'inherit' },
  );
  if (phone.status !== 0) process.exit(phone.status ?? 1);
  console.log(`phone-tour.gif ${(statSync(`${folder}phone-tour.gif`).size / 1024).toFixed(0)} KB`);
} else {
  console.log('phone-tour.gif was left as it is: run the showcase to film the phone again');
}
