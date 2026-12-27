import type Graph from "graphology";
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import type { GraphAround } from "../api/client";
import { Drawing } from "./drawing";

// The test browser has no WebGL. This stand-in for sigma keeps the graph, so that the tests can look at it.
const toScreen = vi.hoisted(() => ({ x, y }: { x: number; y: number }) => ({ x: 600 + x / 2, y: 450 - y / 2 }));
const screen = vi.hoisted(() => ({
  graph: undefined as unknown as Graph,
  options: undefined as unknown as { styles: { nodes: Record<string, unknown>[] } },
  size: { width: 1200, height: 900 },
  listeners: new Map<string, () => void>(),
}));
vi.mock("sigma/rendering", () => ({ sdfCircle: () => ({}) }));
vi.mock("sigma", () => ({
  default: class {
    constructor(graph: Graph, _: HTMLElement, options: typeof screen.options) {
      screen.graph = graph;
      screen.options = options;
    }
    setCustomBBox() {}
    createCanvas = () => document.createElement("canvas");
    on = (event: string, listener: () => void) => screen.listeners.set(event, listener);
    getCamera = () => ({ animate: async () => {} });
    getDimensions = () => screen.size;
    graphToViewport = toScreen;
    scaleSize = (size: number) => size;
    kill() {}
  },
}));

beforeEach(() => {
  screen.size = { width: 1200, height: 900 };
  vi.stubGlobal("matchMedia", () => ({ matches: true }));
  vi.stubGlobal("WebGL2RenderingContext", { UNSIGNED_BYTE: 5121 });
  vi.spyOn(HTMLCanvasElement.prototype, "getContext").mockReturnValue(canvasContext() as unknown as null);
});

afterEach(() => vi.useRealTimers());

const person = (id: string) => ({ id, name: id, photoId: null });
const around = (main: string, others: string[], path: GraphAround["path"] = null): GraphAround => ({
  path,
  main: person(main),
  orbits: [{ distance: 1, total: others.length, people: others.map(person) }],
  links: others.map((to) => ({ from: main, to, kind: "met" })),
  uncharted: { total: 0, people: [] },
});

const named = () => screen.graph.filterNodes((_, person) => person.labelVisibility === "visible");

/** Ada knows Ben, and Ben knows Cleo. */
const pathToCleo: GraphAround["path"] = {
  target: person("Cleo"),
  people: ["Ada", "Ben", "Cleo"].map(person),
  links: [
    { from: "Ada", to: "Ben", kind: "handshake" },
    { from: "Ben", to: "Cleo", kind: "met" },
  ],
  othersExist: false,
};
interface Point {
  x: number;
  y: number;
}

/** The thin bright lines in the last picture. */
let lit: { from: Point; to: Point }[] = [];

/** Stands in for the canvas, which the test browser cannot draw on. */
function canvasContext() {
  let from = { x: 0, y: 0 };
  let to = from;
  return {
    setTransform() {},
    clearRect: () => (lit = []),
    fillRect() {},
    createRadialGradient: () => ({ addColorStop() {} }),
    setLineDash() {},
    beginPath() {},
    arc() {},
    fill() {},
    fillText() {},
    moveTo: (x: number, y: number) => (from = { x, y }),
    lineTo: (x: number, y: number) => (to = { x, y }),
    lineWidth: 1,
    stroke() {
      if (this.lineWidth === 1.2) lit.push({ from, to });
    },
  };
}

/** The person whose star is closest to this point. */
function nearest(point: Point) {
  const distance = (id: string) => {
    const star = toScreen(screen.graph.getNodeAttributes(id) as Point);
    return Math.hypot(star.x - point.x, star.y - point.y);
  };
  return screen.graph.nodes().sort((a, b) => distance(a) - distance(b))[0];
}

test("always shows the name of the main person, and of nobody from before", () => {
  const drawing = new Drawing(document.createElement("div"), () => {});
  drawing.show(around("Ada", ["Ben", "Cleo"]), true);
  expect(named()).toEqual(["Ada"]);

  drawing.show(around("Ben", ["Ada", "Cleo"]), true);
  expect(named()).toEqual(["Ben"]);
  expect(screen.graph.getNodeAttributes("Ben")).toMatchObject({ x: 0, y: 0 });
});

test("lights up a path without gaps, and fades everyone else", () => {
  const drawing = new Drawing(document.createElement("div"), () => {});
  drawing.show(around("Ada", ["Ben", "Cleo", "Dan"], pathToCleo), true);

  expect(lit.map(({ from, to }) => [nearest(from), nearest(to)])).toEqual([
    ["Ada", "Ben"],
    ["Ben", "Cleo"],
  ]);
  expect(named()).toEqual(["Ada", "Ben", "Cleo"]);
  expect(screen.graph.getNodeAttribute("Ben", "opacity")).toBe(1);
  // Ben stands below Ada, so her name moves out of the way.
  expect(screen.graph.getNodeAttribute("Ben", "y")).toBeLessThan(0);
  expect(screen.graph.getNodeAttribute("Ada", "labelPosition")).toBe("above");
  // Only a transparent background leaves the dots and links of the path bright.
  expect(screen.graph.getNodeAttribute("Ben", "labelBackground")).toBe("#0a0f1c00");
  expect(screen.graph.getNodeAttribute("Dan", "opacity")).toBeLessThan(0.5);

  drawing.show(around("Ada", ["Ben", "Cleo", "Dan"]), true);
  expect(lit).toHaveLength(0);
  expect(screen.graph.getNodeAttribute("Dan", "opacity")).toBe(1);
  expect(screen.graph.getNodeAttribute("Ben", "labelBackground")).toBe("#0a0f1c99");
});

test("lets the light run along the path, and stops when something else is shown", () => {
  vi.useFakeTimers();
  vi.stubGlobal("matchMedia", () => ({ matches: false }));
  const drawing = new Drawing(document.createElement("div"), () => {});
  drawing.show(around("Ada", ["Ben", "Cleo"], pathToCleo), true);
  expect(lit).toHaveLength(0);
  vi.advanceTimersByTime(200);
  expect(lit).toHaveLength(1);
  const { y } = lit[0]!.to;
  vi.advanceTimersByTime(50);
  expect(lit[0]!.to.y).not.toBe(y);
  vi.advanceTimersByTime(600);
  expect(lit).toHaveLength(2);

  drawing.show(around("Ada", ["Ben", "Cleo"], pathToCleo), true);
  drawing.show(around("Ada", ["Ben", "Cleo"]), true);
  vi.advanceTimersByTime(5000);
  expect(lit).toHaveLength(0);
});

test("can light up the whole path at once", () => {
  vi.useFakeTimers();
  vi.stubGlobal("matchMedia", () => ({ matches: false }));
  const drawing = new Drawing(document.createElement("div"), () => {});
  drawing.show(around("Ada", ["Ben", "Cleo"], pathToCleo), false);
  expect(lit).toHaveLength(2);
});

test("does not take long to light up a long path", () => {
  vi.useFakeTimers();
  vi.stubGlobal("matchMedia", () => ({ matches: false }));
  const names = Array.from({ length: 41 }, (_, i) => `Person ${i}`);
  const links = names.slice(1).map((to, i) => ({ from: names[i]!, to, kind: "met" as const }));
  const drawing = new Drawing(document.createElement("div"), () => {});
  const path = { target: person(names[40]!), people: names.map(person), links, othersExist: false };
  drawing.show(around(names[0]!, names.slice(1), path), true);
  vi.advanceTimersByTime(2100);
  expect(lit).toHaveLength(40);
});

test("makes the dots of a crowded orbit smaller when the window gets smaller", () => {
  const drawing = new Drawing(document.createElement("div"), () => {});
  drawing.show(
    around(
      "Ada",
      Array.from({ length: 100 }, (_, i) => `Person ${i}`),
    ),
    true,
  );
  const before = screen.graph.getNodeAttribute("Person 5", "size");

  screen.size = { width: 700, height: 450 };
  screen.listeners.get("resize")!();
  expect(screen.graph.getNodeAttribute("Person 5", "size")).toBeLessThan(before / 1.5);
});

test("does not light up the same path again after an edit elsewhere", () => {
  vi.useFakeTimers();
  vi.stubGlobal("matchMedia", () => ({ matches: false }));
  const drawing = new Drawing(document.createElement("div"), () => {});
  drawing.show(around("Ada", ["Ben", "Cleo"], pathToCleo), true);
  vi.advanceTimersByTime(200);
  drawing.show(around("Ada", ["Ben", "Cleo", "Eve"], pathToCleo), true);
  // Still on its way.
  expect(lit).toHaveLength(1);
  vi.advanceTimersByTime(3000);
  drawing.show(around("Ada", ["Ben", "Cleo", "Dan"], pathToCleo), true);
  expect(lit).toHaveLength(2);

  drawing.show(around("Ada", ["Ben", "Cleo", "Dan"]), true);
  drawing.show(around("Ada", ["Ben", "Cleo", "Dan"], pathToCleo), true);
  expect(lit).toHaveLength(0);
});

test("pointing at a star shows its name, also when it has faded", () => {
  new Drawing(document.createElement("div"), () => {});
  expect(screen.options.styles.nodes[0]).toMatchObject({
    labelVisibility: { whenState: "isHovered", then: "visible" },
    opacity: { whenState: "isHovered", then: 1 },
  });
});
