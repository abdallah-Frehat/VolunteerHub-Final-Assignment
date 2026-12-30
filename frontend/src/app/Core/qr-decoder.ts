/**
 * Reads one QR code from camera pixels. Browsers without BarcodeDetector (Safari, Firefox, desktop
 * Chrome) need this; it has no dependency and is only downloaded with the check-in page.
 */
type Point = { x: number; y: number };
type Finder = Point & { size: number; hits: number };
/** One bit per pixel: 1 is dark. */
type Bitmap = { bits: Uint8Array; width: number; height: number };

export function decodeQr(rgba: Uint8ClampedArray, width: number, height: number): string | null {
  const gray = new Uint8Array(width * height);
  for (let i = 0, p = 0; i < gray.length; i++, p += 4) {
    gray[i] = (rgba[p] * 77 + rgba[p + 1] * 150 + rgba[p + 2] * 29) >> 8;
  }
  return read(localThreshold(gray, width, height)) ?? read(globalThreshold(gray, width, height));
}

// ---- Black and white -------------------------------------------------------------------------

/** Compares each pixel with the mean around it, so a shadow over half the code does not matter. */
function localThreshold(gray: Uint8Array, width: number, height: number): Bitmap {
  const stride = width + 1;
  const sums = new Uint32Array(stride * (height + 1));
  for (let y = 0; y < height; y++) {
    let row = 0;
    for (let x = 0; x < width; x++) {
      row += gray[y * width + x];
      sums[(y + 1) * stride + x + 1] = sums[y * stride + x + 1] + row;
    }
  }
  const bits = new Uint8Array(gray.length);
  const radius = Math.max(8, Math.round(Math.max(width, height) / 12));
  for (let y = 0; y < height; y++) {
    const top = Math.max(0, y - radius);
    const bottom = Math.min(height, y + radius);
    for (let x = 0; x < width; x++) {
      const left = Math.max(0, x - radius);
      const right = Math.min(width, x + radius);
      const sum =
        sums[bottom * stride + right] -
        sums[top * stride + right] -
        sums[bottom * stride + left] +
        sums[top * stride + left];
      const mean = sum / ((right - left) * (bottom - top));
      bits[y * width + x] = gray[y * width + x] < mean * 0.9 ? 1 : 0;
    }
  }
  return { bits, width, height };
}

function globalThreshold(gray: Uint8Array, width: number, height: number): Bitmap {
  let low = 255;
  let high = 0;
  for (const value of gray) {
    if (value < low) low = value;
    if (value > high) high = value;
  }
  const middle = (low + high) / 2;
  return { bits: gray.map((value) => (value < middle ? 1 : 0)), width, height };
}

// ---- Locating --------------------------------------------------------------------------------

function read(image: Bitmap): string | null {
  for (const [a, b, c] of triples(findFinders(image))) {
    const text = readAt(image, ...orient(a, b, c));
    if (text !== null) return text;
  }
  return null;
}

/** The total length of dark-light-dark-light-dark runs in a 1:1:3:1:1 ratio, or 0. */
function finderLength(runs: number[]): number {
  const total = runs[0] + runs[1] + runs[2] + runs[3] + runs[4];
  if (total < 7) return 0;
  const unit = total / 7;
  const slack = unit * 0.65;
  return Math.abs(runs[0] - unit) < slack &&
    Math.abs(runs[1] - unit) < slack &&
    Math.abs(runs[2] - 3 * unit) < 3 * slack &&
    Math.abs(runs[3] - unit) < slack &&
    Math.abs(runs[4] - unit) < slack
    ? total
    : 0;
}

/** Measures the finder pattern through a point along one axis: its center and total length. */
function crossCheck(image: Bitmap, x: number, y: number, dx: number, dy: number) {
  const dark = (step: number) => {
    const px = x + dx * step;
    const py = y + dy * step;
    if (px < 0 || py < 0 || px >= image.width || py >= image.height) return -1;
    return image.bits[py * image.width + px];
  };
  if (dark(0) !== 1) return null;
  const runs = [0, 0, 1, 0, 0];
  const ends = [0, 0];
  for (const side of [-1, 1]) {
    let step = side;
    for (; dark(step) === 1; step += side) runs[2]++;
    ends[side < 0 ? 0 : 1] = step;
    for (; dark(step) === 0; step += side) runs[2 + side]++;
    for (; dark(step) === 1; step += side) runs[2 + 2 * side]++;
  }
  const length = finderLength(runs);
  return length ? { offset: (ends[0] + ends[1]) / 2, length } : null;
}

function findFinders(image: Bitmap): Finder[] {
  const { bits, width, height } = image;
  const found: Finder[] = [];
  for (let y = 1; y < height; y += 2) {
    const runs = [0, 0, 0, 0, 0];
    let color = 0;
    for (let x = 0; x <= width; x++) {
      const bit = x < width ? bits[y * width + x] : 1 - color;
      if (bit === color) {
        runs[4]++;
        continue;
      }
      // A dark run just ended: do the last five runs look like a finder pattern?
      if (color === 1 && finderLength(runs)) {
        const cx = Math.floor(x - runs[4] - runs[3] - runs[2] / 2);
        const vertical = crossCheck(image, cx, y, 0, 1);
        if (vertical) {
          const cy = Math.round(y + vertical.offset);
          const horizontal = crossCheck(image, cx, cy, 1, 0);
          if (horizontal) {
            add(found, {
              x: cx + horizontal.offset,
              y: y + vertical.offset,
              size: (vertical.length + horizontal.length) / 14,
              hits: 1,
            });
          }
        }
      }
      runs.shift();
      runs.push(1);
      color = bit;
    }
  }
  return found.sort((a, b) => b.hits - a.hits).slice(0, 9);
}

function add(found: Finder[], next: Finder): void {
  const same = found.find(
    (item) => Math.hypot(item.x - next.x, item.y - next.y) < 3 * Math.max(item.size, next.size),
  );
  if (!same) {
    found.push(next);
    return;
  }
  const total = same.hits + 1;
  same.x += (next.x - same.x) / total;
  same.y += (next.y - same.y) / total;
  same.size += (next.size - same.size) / total;
  same.hits = total;
}

/** Sets of three finders, the most square-looking first. */
function triples(finders: Finder[]): [Finder, Finder, Finder][] {
  const sets: { set: [Finder, Finder, Finder]; error: number }[] = [];
  for (let i = 0; i < finders.length; i++) {
    for (let j = i + 1; j < finders.length; j++) {
      for (let k = j + 1; k < finders.length; k++) {
        const set: [Finder, Finder, Finder] = [finders[i], finders[j], finders[k]];
        const sizes = set.map((item) => item.size);
        const ratio = Math.max(...sizes) / Math.min(...sizes);
        const sides = [distance(set[0], set[1]), distance(set[1], set[2]), distance(set[0], set[2])];
        const [short, long, diagonal] = sides.sort((a, b) => a - b);
        const error =
          Math.abs(1 - long / short) +
          Math.abs(1 - diagonal / Math.hypot(short, long)) * 2 +
          (ratio - 1) * 0.5;
        if (ratio < 2.2 && error < 1.2) sets.push({ set, error });
      }
    }
  }
  return sets
    .sort((a, b) => a.error - b.error)
    .slice(0, 5)
    .map((item) => item.set);
}

const distance = (a: Point, b: Point) => Math.hypot(a.x - b.x, a.y - b.y);

/** Top left (opposite the longest side), top right, bottom left. */
function orient(a: Finder, b: Finder, c: Finder): [Finder, Finder, Finder] {
  const ab = distance(a, b);
  const bc = distance(b, c);
  const ac = distance(a, c);
  const [corner, p, q] = bc >= ab && bc >= ac ? [a, b, c] : ac >= ab ? [b, a, c] : [c, a, b];
  const cross = (p.x - corner.x) * (q.y - corner.y) - (p.y - corner.y) * (q.x - corner.x);
  return cross > 0 ? [corner, p, q] : [corner, q, p];
}

function readAt(image: Bitmap, tl: Finder, tr: Finder, bl: Finder): string | null {
  // The size was measured along rows and columns, which cross a turned square on a longer line.
  const side = distance(tl, tr);
  const turn = Math.max(Math.abs(tr.x - tl.x), Math.abs(tr.y - tl.y)) / side;
  const size = ((tl.size + tr.size + bl.size) / 3) * turn;
  const estimate = (side + distance(tl, bl)) / 2 / size + 7;
  const nearest = Math.round((estimate - 17) / 4);
  for (const version of [nearest, nearest + 1, nearest - 1, nearest + 2, nearest - 2]) {
    if (version < 1 || version > MAX_VERSION) continue;
    const dimension = version * 4 + 17;
    const corner = { x: tr.x + bl.x - tl.x, y: tr.y + bl.y - tl.y };
    for (const target of version === 1 ? [null] : [findAlignment(image, tl, tr, bl, dimension), null]) {
      const far = dimension - 3.5;
      const map = perspective(
        [
          [3.5, 3.5],
          [far, 3.5],
          [3.5, far],
          target ? [far - 3, far - 3] : [far, far],
        ],
        [tl, tr, bl, target ?? corner],
      );
      const text = map && decodeGrid(sample(image, map, dimension), dimension);
      if (text !== null) return text;
    }
  }
  return null;
}

/** Looks for the small square near the fourth corner, which corrects a tilted view. */
function findAlignment(
  image: Bitmap,
  tl: Point,
  tr: Point,
  bl: Point,
  dimension: number,
): Point | null {
  const span = dimension - 7;
  const u = { x: (tr.x - tl.x) / span, y: (tr.y - tl.y) / span };
  const v = { x: (bl.x - tl.x) / span, y: (bl.y - tl.y) / span };
  const at = (a: number, b: number): Point => ({
    x: tl.x + u.x * a + v.x * b,
    y: tl.y + u.y * a + v.y * b,
  });
  const dark = ({ x, y }: Point) => {
    const px = Math.floor(x);
    const py = Math.floor(y);
    return px >= 0 && py >= 0 && px < image.width && py < image.height
      ? image.bits[py * image.width + px]
      : 0;
  };
  const expected = dimension - 10;
  const reach = Math.max(4, dimension * 0.14);
  let best = 0;
  let sum = { x: 0, y: 0, count: 0 };
  for (let a = expected - reach; a <= expected + reach; a += 0.25) {
    for (let b = expected - reach; b <= expected + reach; b += 0.25) {
      if (!dark(at(a, b))) continue;
      let score = 0;
      for (let i = -2; i <= 2; i++) {
        for (let j = -2; j <= 2; j++) {
          const ring = Math.max(Math.abs(i), Math.abs(j));
          if (dark(at(a + i, b + j)) === (ring === 1 ? 0 : 1)) score++;
        }
      }
      // Prefer the match closest to where a flat code would have it.
      const value = score - Math.hypot(a - expected, b - expected) * 0.05;
      const point = at(a, b);
      if (score < 21 || value < best - 0.3) continue;
      if (value > best + 0.3) sum = { x: 0, y: 0, count: 0 };
      best = Math.max(best, value);
      sum = { x: sum.x + point.x, y: sum.y + point.y, count: sum.count + 1 };
    }
  }
  return sum.count ? { x: sum.x / sum.count, y: sum.y / sum.count } : null;
}

/** The projective map that takes four module positions to four image points. */
function perspective(from: number[][], to: Point[]): ((x: number, y: number) => Point) | null {
  const rows: number[][] = [];
  from.forEach(([x, y], i) => {
    rows.push([x, y, 1, 0, 0, 0, -x * to[i].x, -y * to[i].x, to[i].x]);
    rows.push([0, 0, 0, x, y, 1, -x * to[i].y, -y * to[i].y, to[i].y]);
  });
  for (let col = 0; col < 8; col++) {
    let pivot = col;
    for (let r = col + 1; r < 8; r++) {
      if (Math.abs(rows[r][col]) > Math.abs(rows[pivot][col])) pivot = r;
    }
    if (Math.abs(rows[pivot][col]) < 1e-9) return null;
    [rows[col], rows[pivot]] = [rows[pivot], rows[col]];
    for (let r = 0; r < 8; r++) {
      if (r === col) continue;
      const factor = rows[r][col] / rows[col][col];
      for (let c = col; c < 9; c++) rows[r][c] -= factor * rows[col][c];
    }
  }
  const h = rows.map((row, i) => row[8] / row[i]);
  return (x, y) => {
    const w = h[6] * x + h[7] * y + 1;
    return { x: (h[0] * x + h[1] * y + h[2]) / w, y: (h[3] * x + h[4] * y + h[5]) / w };
  };
}

function sample(
  image: Bitmap,
  map: (x: number, y: number) => Point,
  dimension: number,
): Uint8Array {
  const grid = new Uint8Array(dimension * dimension);
  for (let row = 0; row < dimension; row++) {
    for (let col = 0; col < dimension; col++) {
      let votes = 0;
      for (const [dx, dy] of [[0.5, 0.5], [0.3, 0.5], [0.7, 0.5], [0.5, 0.3], [0.5, 0.7]]) {
        const { x, y } = map(col + dx, row + dy);
        const px = Math.floor(x);
        const py = Math.floor(y);
        if (px >= 0 && py >= 0 && px < image.width && py < image.height) {
          votes += image.bits[py * image.width + px];
        }
      }
      grid[row * dimension + col] = votes >= 3 ? 1 : 0;
    }
  }
  return grid;
}

// ---- Decoding (ISO/IEC 18004) ----------------------------------------------------------------

/** A check-in link needs about version 10; larger codes than this are not read. */
const MAX_VERSION = 22;

/** Error correction words per block, then number of blocks, for each version and level. */
const WORDS: Record<Level, number[]> = {
  L: [7, 10, 15, 20, 26, 18, 20, 24, 30, 18, 20, 24, 26, 30, 22, 24, 28, 30, 28, 28, 28, 28],
  M: [10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26, 26, 28],
  Q: [13, 22, 18, 26, 18, 24, 18, 22, 20, 24, 28, 26, 24, 20, 30, 24, 28, 28, 26, 30, 28, 30],
  H: [17, 28, 22, 16, 22, 28, 26, 26, 24, 28, 24, 28, 22, 24, 24, 30, 28, 28, 26, 28, 30, 24],
};
const BLOCKS: Record<Level, number[]> = {
  L: [1, 1, 1, 1, 1, 2, 2, 2, 2, 4, 4, 4, 4, 4, 6, 6, 6, 6, 7, 8, 8, 9],
  M: [1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10, 11, 13, 14, 16, 17, 17],
  Q: [1, 1, 2, 2, 4, 4, 6, 6, 8, 8, 8, 10, 12, 16, 12, 17, 16, 18, 21, 20, 23, 23],
  H: [1, 1, 2, 4, 4, 4, 5, 6, 8, 8, 11, 11, 16, 16, 18, 16, 19, 21, 25, 25, 25, 34],
};
type Level = 'L' | 'M' | 'Q' | 'H';
const LEVELS: Level[] = ['M', 'L', 'H', 'Q'];

const MASKS: ((row: number, col: number) => boolean)[] = [
  (r, c) => (r + c) % 2 === 0,
  (r) => r % 2 === 0,
  (_, c) => c % 3 === 0,
  (r, c) => (r + c) % 3 === 0,
  (r, c) => (Math.floor(r / 2) + Math.floor(c / 3)) % 2 === 0,
  (r, c) => ((r * c) % 2) + ((r * c) % 3) === 0,
  (r, c) => (((r * c) % 2) + ((r * c) % 3)) % 2 === 0,
  (r, c) => (((r + c) % 2) + ((r * c) % 3)) % 2 === 0,
];

function decodeGrid(grid: Uint8Array, dimension: number): string | null {
  const format = readFormat(grid, dimension);
  if (!format) return null;
  const version = (dimension - 17) / 4;
  const words = readWords(grid, dimension, version, MASKS[format.mask]);
  const data = correct(words, version, format.level);
  return data && readSegments(data, version);
}

/** The level and mask, from whichever of the two copies is closest to a valid value. */
function readFormat(grid: Uint8Array, dimension: number): { level: Level; mask: number } | null {
  const at = (row: number, col: number) => grid[row * dimension + col];
  let first = 0;
  let second = 0;
  for (let i = 0; i < 15; i++) {
    const a =
      i < 6 ? at(i, 8) : i === 6 ? at(7, 8) : i === 7 ? at(8, 8) : i === 8 ? at(8, 7) : at(8, 14 - i);
    const b = i < 8 ? at(8, dimension - 1 - i) : at(dimension - 15 + i, 8);
    first |= a << i;
    second |= b << i;
  }
  let best = 4;
  let value = -1;
  for (let data = 0; data < 32; data++) {
    let rest = data;
    for (let i = 0; i < 10; i++) rest = (rest << 1) ^ ((rest >> 9) * 0x537);
    const code = ((data << 10) | rest) ^ 0x5412;
    for (const seen of [first, second]) {
      let diff = seen ^ code;
      let count = 0;
      for (; diff; diff &= diff - 1) count++;
      if (count < best) {
        best = count;
        value = data;
      }
    }
  }
  return value < 0 ? null : { level: LEVELS[value >> 3], mask: value & 7 };
}

function readWords(
  grid: Uint8Array,
  dimension: number,
  version: number,
  mask: (row: number, col: number) => boolean,
): number[] {
  const reserved = reservedModules(dimension, version);
  const words: number[] = [];
  let word = 0;
  let count = 0;
  let upward = true;
  for (let right = dimension - 1; right > 0; right -= 2) {
    if (right === 6) right--; // The timing column holds no data.
    for (let step = 0; step < dimension; step++) {
      const row = upward ? dimension - 1 - step : step;
      for (const col of [right, right - 1]) {
        const index = row * dimension + col;
        if (reserved[index]) continue;
        word = (word << 1) | (grid[index] ^ (mask(row, col) ? 1 : 0));
        if (++count === 8) {
          words.push(word);
          word = 0;
          count = 0;
        }
      }
    }
    upward = !upward;
  }
  return words;
}

function reservedModules(dimension: number, version: number): Uint8Array {
  const reserved = new Uint8Array(dimension * dimension);
  const fill = (row: number, col: number, height: number, width: number) => {
    for (let r = row; r < row + height; r++) {
      for (let c = col; c < col + width; c++) reserved[r * dimension + c] = 1;
    }
  };
  fill(0, 0, 9, 9);
  fill(0, dimension - 8, 9, 8);
  fill(dimension - 8, 0, 8, 9);
  fill(6, 0, 1, dimension);
  fill(0, 6, dimension, 1);
  if (version >= 7) {
    fill(0, dimension - 11, 6, 3);
    fill(dimension - 11, 0, 3, 6);
  }
  const centers = alignmentCenters(version);
  const last = centers.length - 1;
  centers.forEach((row, i) =>
    centers.forEach((col, j) => {
      const onFinder = (i === 0 && (j === 0 || j === last)) || (i === last && j === 0);
      if (!onFinder) fill(row - 2, col - 2, 5, 5);
    }),
  );
  return reserved;
}

function alignmentCenters(version: number): number[] {
  if (version === 1) return [];
  const count = Math.floor(version / 7) + 2;
  const step = Math.ceil((version * 4 + 4) / (count * 2 - 2)) * 2;
  const centers = Array.from({ length: count - 1 }, (_, i) => version * 4 + 10 - i * step);
  return [...centers, 6].reverse();
}

// GF(256) tables for Reed-Solomon.
const EXP = new Uint8Array(512);
const LOG = new Uint8Array(256);
for (let i = 0, value = 1; i < 255; i++) {
  EXP[i] = EXP[i + 255] = value;
  LOG[value] = i;
  value = (value << 1) ^ (value > 127 ? 0x11d : 0);
}
const times = (a: number, b: number) => (a && b ? EXP[LOG[a] + LOG[b]] : 0);

/** Splits the words into their blocks, repairs each one, and returns the data words. */
function correct(words: number[], version: number, level: Level): number[] | null {
  const blockCount = BLOCKS[level][version - 1];
  const parity = WORDS[level][version - 1];
  const shortLength = Math.floor(words.length / blockCount);
  const shortBlocks = blockCount - (words.length % blockCount);
  const shortData = shortLength - parity;
  const blocks = Array.from({ length: blockCount }, () => [] as number[]);
  let next = 0;
  for (let i = 0; i <= shortData; i++) {
    blocks.forEach((block, b) => {
      if (i < shortData || b >= shortBlocks) block.push(words[next++]);
    });
  }
  for (let i = 0; i < parity; i++) blocks.forEach((block) => block.push(words[next++]));

  const data: number[] = [];
  for (const block of blocks) {
    if (!repair(block, parity)) return null;
    data.push(...block.slice(0, block.length - parity));
  }
  return data;
}

/** Reed-Solomon correction in place (Berlekamp-Massey, Chien search, Forney). */
function repair(block: number[], parity: number): boolean {
  const syndromes = Array.from({ length: parity }, (_, i) =>
    block.reduce((sum, word) => times(sum, EXP[i]) ^ word, 0),
  );
  if (syndromes.every((value) => value === 0)) return true;

  let locator = [1];
  let previous = [1];
  let errors = 0;
  let shift = 1;
  let scale = 1;
  for (let n = 0; n < parity; n++) {
    let delta = syndromes[n];
    for (let i = 1; i <= errors; i++) delta ^= times(locator[i] ?? 0, syndromes[n - i]);
    if (delta === 0) {
      shift++;
      continue;
    }
    const factor = times(delta, EXP[255 - LOG[scale]]);
    const next = locator.slice();
    previous.forEach((value, i) => {
      next[i + shift] = (next[i + shift] ?? 0) ^ times(factor, value);
    });
    for (let i = 0; i < next.length; i++) next[i] ??= 0;
    if (2 * errors <= n) {
      previous = locator;
      errors = n + 1 - errors;
      scale = delta;
      shift = 1;
    } else {
      shift++;
    }
    locator = next;
  }
  if (errors * 2 > parity) return false;

  const evaluate = (poly: number[], x: number) =>
    poly.reduceRight((sum, value) => times(sum, x) ^ value, 0);
  const evaluator = Array.from({ length: parity }, (_, i) => {
    let sum = 0;
    for (let j = 0; j <= i; j++) sum ^= times(locator[j] ?? 0, syndromes[i - j]);
    return sum;
  });
  let fixed = 0;
  for (let position = 0; position < block.length; position++) {
    const inverse = EXP[(255 - (position % 255)) % 255];
    if (evaluate(locator, inverse) !== 0) continue;
    // The derivative keeps only the odd powers.
    let slope = 0;
    for (let i = 1; i < locator.length; i += 2) {
      slope ^= times(locator[i], EXP[((255 - (position % 255)) * (i - 1)) % 255]);
    }
    if (slope === 0) return false;
    const value = times(evaluate(evaluator, inverse), EXP[255 - LOG[slope]]);
    block[block.length - 1 - position] ^= times(value, EXP[position % 255]);
    fixed++;
  }
  return fixed === errors;
}

const ALPHANUMERIC = '0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ $%*+-./:';

function readSegments(data: number[], version: number): string | null {
  let position = 0;
  const left = () => data.length * 8 - position;
  const take = (count: number) => {
    let value = 0;
    for (let i = 0; i < count; i++, position++) {
      value = value * 2 + ((data[position >> 3] >> (7 - (position & 7))) & 1);
    }
    return value;
  };
  const wide = version > 9 ? 1 : 0;
  let text = '';
  while (left() >= 4) {
    const mode = take(4);
    if (mode === 0) break;
    if (mode === 7) {
      // Character set marker: this app's codes are plain UTF-8 links, so only skip it.
      const lead = take(8);
      take(lead < 128 ? 0 : lead < 192 ? 8 : 16);
    } else if (mode === 4) {
      const count = take(wide ? 16 : 8);
      if (count * 8 > left()) return null;
      text += new TextDecoder().decode(Uint8Array.from({ length: count }, () => take(8)));
    } else if (mode === 2) {
      let count = take(9 + wide * 2);
      if (count * 5.5 > left()) return null;
      for (; count > 1; count -= 2) {
        const pair = take(11);
        text += ALPHANUMERIC[Math.floor(pair / 45)] + ALPHANUMERIC[pair % 45];
      }
      if (count) text += ALPHANUMERIC[take(6)];
    } else if (mode === 1) {
      let count = take(10 + wide * 2);
      if (count * 3 > left()) return null;
      for (; count > 2; count -= 3) text += String(take(10)).padStart(3, '0');
      if (count) text += String(take(count === 2 ? 7 : 4)).padStart(count, '0');
    } else {
      return null;
    }
  }
  return text || null;
}
