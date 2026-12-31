// Requires ffmpeg on the PATH.
import { spawnSync } from 'node:child_process';
import { existsSync, statSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const folder = fileURLToPath(new URL('../../.docs/images/', import.meta.url));
const SCREENS = ['home', 'entries', 'cards', 'cashflow', 'budget'];
const SHOWN = 2.8; // seconds a screen stays still
const FADE = 0.5; // seconds from one screen to the next
const WIDTH = 960;
const FPS = 12;

// The palette would lose the least used colors: a box of each is added to the frame that generates it.
const RARE = ['#f08a8a', '#ff9c8f', '#dc4a4b', '#7fd3a0', '#4fae7a'];
const rare = RARE.map((colour, index) => `drawbox=${index * 40}:0:40:40:${colour}:fill`).join(',');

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
