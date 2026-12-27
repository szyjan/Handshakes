export type Side = "left" | "right" | "above" | "below";

/** A person on the lit path, in pixels from the main person, with y going down. */
export interface NamedStar {
  id: string;
  name: string;
  x: number;
  y: number;
  /** From the middle of the star to where its name can start. */
  radius: number;
}

interface Box {
  left: number;
  right: number;
  top: number;
  bottom: number;
}

const LINE_HEIGHT = 20;
/** About the width of a letter. A little too wide is better than too narrow. */
const LETTER_WIDTH = 7;

/**
 * Chooses where the names on a path go, so that they cover the lines, the stars and each other as little as possible.
 * It takes the people one by one, because trying every combination would take far too long on a long path.
 */
export function placeNames(path: NamedStar[]): Map<string, Side> {
  const sides = new Map<string, Side>();
  const names: Box[] = [];
  for (const star of path) {
    const stars = path.filter((other) => other !== star).map(({ x, y, radius }) => around(x, y, radius, radius));
    let best: { side: Side; box: Box; covered: number } | undefined;
    for (const side of preferred(star)) {
      const box = nameBox(star, side);
      const lines = path.slice(1).reduce((sum, to, i) => sum + lengthInside(path[i]!, to, box), 0);
      const covered = lines + [...stars, ...names].reduce((sum, other) => sum + overlap(box, other) / LINE_HEIGHT, 0);
      if (!best || covered < best.covered) {
        best = { side, box, covered };
      }
    }
    sides.set(star.id, best!.side);
    names.push(best!.box);
  }
  return sides;
}

/** The first side is taken when several are equally good. Outwards looks calmest. */
function preferred({ x, y }: NamedStar): Side[] {
  if (x === 0 && y === 0) {
    return ["below", "above", "right", "left"];
  }
  return x < 0 ? ["left", "right", "above", "below"] : ["right", "left", "above", "below"];
}

function nameBox({ name, x, y, radius }: NamedStar, side: Side): Box {
  const width = name.length * LETTER_WIDTH;
  switch (side) {
    case "left":
      return around(x - radius - width / 2, y, width / 2, LINE_HEIGHT / 2);
    case "right":
      return around(x + radius + width / 2, y, width / 2, LINE_HEIGHT / 2);
    case "above":
      return around(x, y - radius - LINE_HEIGHT / 2, width / 2, LINE_HEIGHT / 2);
    case "below":
      return around(x, y + radius + LINE_HEIGHT / 2, width / 2, LINE_HEIGHT / 2);
  }
}

const around = (x: number, y: number, halfWidth: number, halfHeight: number): Box => ({
  left: x - halfWidth,
  right: x + halfWidth,
  top: y - halfHeight,
  bottom: y + halfHeight,
});

function overlap(one: Box, other: Box) {
  const width = Math.min(one.right, other.right) - Math.max(one.left, other.left);
  const height = Math.min(one.bottom, other.bottom) - Math.max(one.top, other.top);
  return width > 0 && height > 0 ? width * height : 0;
}

/** How many pixels of a line run through a box. */
function lengthInside(from: { x: number; y: number }, to: { x: number; y: number }, box: Box) {
  const [dx, dy] = [to.x - from.x, to.y - from.y];
  // The part of the line inside the box, as fractions of its length.
  let [start, end] = [0, 1];
  for (const [step, first, last] of [
    [dx, box.left - from.x, box.right - from.x],
    [dy, box.top - from.y, box.bottom - from.y],
  ] as const) {
    if (step === 0) {
      if (first > 0 || last < 0) return 0;
      continue;
    }
    start = Math.max(start, Math.min(first / step, last / step));
    end = Math.min(end, Math.max(first / step, last / step));
  }
  return end > start ? (end - start) * Math.hypot(dx, dy) : 0;
}
