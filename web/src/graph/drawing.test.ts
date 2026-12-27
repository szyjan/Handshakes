import type Graph from "graphology";
import { beforeEach, expect, test, vi } from "vitest";
import type { GraphAround } from "../api/client";
import { Drawing } from "./drawing";

// The test browser has no WebGL. This stand-in for sigma keeps the graph, so that the tests can look at it.
const screen = vi.hoisted(() => ({
  graph: undefined as unknown as Graph,
  size: { width: 1200, height: 900 },
  listeners: new Map<string, () => void>(),
}));
vi.mock("sigma", () => ({
  default: class {
    constructor(graph: Graph) {
      screen.graph = graph;
    }
    setCustomBBox() {}
    createCanvas = () => document.createElement("canvas");
    on = (event: string, listener: () => void) => screen.listeners.set(event, listener);
    getCamera = () => ({ animate: async () => {} });
    getDimensions = () => screen.size;
    kill() {}
  },
}));

beforeEach(() => {
  screen.size = { width: 1200, height: 900 };
  vi.stubGlobal("matchMedia", () => ({ matches: true }));
});

const around = (main: string, others: string[]): GraphAround => ({
  main: { id: main, name: main },
  orbits: [{ distance: 1, total: others.length, people: others.map((id) => ({ id, name: id })) }],
  links: others.map((to) => ({ from: main, to, kind: "met" })),
  uncharted: { total: 0, people: [] },
});

const named = () => screen.graph.filterNodes((_, person) => person.labelVisibility === "visible");

test("always shows the names of the main and the selected person, and of nobody else", () => {
  const drawing = new Drawing(document.createElement("div"), () => {});
  drawing.show(around("Ada", ["Ben", "Cleo"]));
  expect(named()).toEqual(["Ada"]);

  drawing.select("Ben");
  expect(named()).toEqual(["Ada", "Ben"]);

  drawing.select(undefined);
  drawing.show(around("Ben", ["Ada", "Cleo"]));
  expect(named()).toEqual(["Ben"]);
  expect(screen.graph.getNodeAttributes("Ben")).toMatchObject({ x: 0, y: 0 });
});

test("makes the dots of a crowded orbit smaller when the window gets smaller", () => {
  const drawing = new Drawing(document.createElement("div"), () => {});
  drawing.show(around("Ada", Array.from({ length: 100 }, (_, i) => `Person ${i}`)));
  const before = screen.graph.getNodeAttribute("Person 5", "size");

  screen.size = { width: 700, height: 450 };
  screen.listeners.get("resize")!();
  expect(screen.graph.getNodeAttribute("Person 5", "size")).toBeLessThan(before / 1.5);
});
