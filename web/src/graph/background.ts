import type { LinkKind } from "../api/client";

export interface Point {
  x: number;
  y: number;
}

export interface PathLine {
  from: Point;
  to: Point;
  kind: LinkKind;
}

export const LINK_COLORS: Record<LinkKind, string> = { handshake: "#ffd166", met: "#5cc8ff" };

const length = ({ from, to }: PathLine) => Math.hypot(to.x - from.x, to.y - from.y);

/** The part of the path that is drawn when the light has come this far, from 0 to 1, at the same speed on every line. */
export function traced(path: PathLine[], progress: number): PathLine[] {
  let left = path.reduce((sum, line) => sum + length(line), 0) * progress;
  const drawn: PathLine[] = [];
  for (const line of path) {
    if (progress < 1 && left <= 0) {
      break;
    }
    const part = progress >= 1 ? 1 : Math.min(1, left / length(line));
    drawn.push({
      ...line,
      to: { x: line.from.x + (line.to.x - line.from.x) * part, y: line.from.y + (line.to.y - line.from.y) * part },
    });
    left -= length(line);
  }
  return drawn;
}

/** Draws a line of light: a wide faint glow, a narrower one, and a thin bright line in the middle. */
export function drawLight(context: CanvasRenderingContext2D, { from, to, kind }: PathLine) {
  context.lineCap = "round";
  context.setLineDash([]);
  for (const [width, color] of [
    [14, `${LINK_COLORS[kind]}14`],
    [7, `${LINK_COLORS[kind]}30`],
    [3, `${LINK_COLORS[kind]}90`],
    [1.2, "#fffaf0"],
  ] as const) {
    context.lineWidth = width;
    context.strokeStyle = color;
    context.beginPath();
    context.moveTo(from.x, from.y);
    context.lineTo(to.x, to.y);
    context.stroke();
  }
}

/** Fills the window with a night sky: two faint clouds and tiny specks, always in the same places. */
export function drawSky(context: CanvasRenderingContext2D, width: number, height: number) {
  context.fillStyle = "#070b17";
  context.fillRect(0, 0, width, height);
  for (const [x, y, radius, color] of [
    [0.2, 0.25, 0.65, "70, 62, 150"],
    [0.85, 0.8, 0.6, "24, 92, 120"],
  ] as const) {
    const cloud = context.createRadialGradient(
      x * width,
      y * height,
      0,
      x * width,
      y * height,
      radius * Math.max(width, height),
    );
    cloud.addColorStop(0, `rgba(${color}, 0.2)`);
    cloud.addColorStop(1, `rgba(${color}, 0)`);
    context.fillStyle = cloud;
    context.fillRect(0, 0, width, height);
  }

  // A simple fixed series of numbers from 0 to 1 that look random.
  let seed = 7;
  const next = () => (seed = (seed * 48271) % 2147483647) / 2147483647;
  const specks = Math.round((width * height) / 2200);
  for (let i = 0; i < specks; i++) {
    context.fillStyle = `rgba(205, 218, 255, ${(0.12 + 0.6 * next() ** 3).toFixed(2)})`;
    context.beginPath();
    context.arc(next() * width, next() * height, 0.35 + 0.55 * next(), 0, 2 * Math.PI);
    context.fill();
  }
}
