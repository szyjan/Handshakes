import type Graph from "graphology";
import { afterEach, beforeEach, expect, test, vi } from "vitest";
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

afterEach(() => vi.useRealTimers());

const person = (id: string) => ({ id, name: id });
const around = (main: string, others: string[], path: GraphAround["path"] = null): GraphAround => ({
  path,
  main: { id: main, name: main },
  orbits: [{ distance: 1, total: others.length, people: others.map((id) => ({ id, name: id })) }],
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
const lit = () => screen.graph.filterEdges((_, link) => link.depth === "topEdges").map((link) => screen.graph.extremities(link));

test("always shows the name of the main person, and of nobody from before", () => {
  const drawing = new Drawing(document.createElement("div"), () => {});
  drawing.show(around("Ada", ["Ben", "Cleo"]));
  expect(named()).toEqual(["Ada"]);

  drawing.show(around("Ben", ["Ada", "Cleo"]));
  expect(named()).toEqual(["Ben"]);
  expect(screen.graph.getNodeAttributes("Ben")).toMatchObject({ x: 0, y: 0 });
});

test("lights up a path without gaps, and fades everyone else", () => {
  const drawing = new Drawing(document.createElement("div"), () => {});
  drawing.show(around("Ada", ["Ben", "Cleo", "Dan"], pathToCleo));

  expect(lit()).toEqual([["Ada", "Ben"], ["Ben", "Cleo"]]);
  expect(named()).toEqual(["Ada", "Ben", "Cleo"]);
  expect(screen.graph.getNodeAttribute("Ben", "opacity")).toBe(1);
  // Ben stands below Ada, so her name moves out of the way.
  expect(screen.graph.getNodeAttribute("Ben", "y")).toBeLessThan(0);
  expect(screen.graph.getNodeAttribute("Ada", "labelPosition")).toBe("above");
  // Only a transparent background leaves the dots and links of the path bright.
  expect(screen.graph.getNodeAttribute("Ben", "labelBackground")).toBe("#0a0f1c00");
  expect(screen.graph.getNodeAttribute("Dan", "opacity")).toBeLessThan(0.5);

  drawing.show(around("Ada", ["Ben", "Cleo", "Dan"]));
  expect(lit()).toEqual([]);
  expect(screen.graph.getNodeAttribute("Dan", "opacity")).toBe(1);
  expect(screen.graph.getNodeAttribute("Ben", "labelBackground")).toBe("#0a0f1c99");
});

test("lights up the links one after another, and stops when something else is shown", () => {
  vi.useFakeTimers();
  vi.stubGlobal("matchMedia", () => ({ matches: false }));
  const drawing = new Drawing(document.createElement("div"), () => {});
  drawing.show(around("Ada", ["Ben", "Cleo"], pathToCleo));
  expect(lit()).toHaveLength(1);
  vi.advanceTimersByTime(300);
  expect(lit()).toHaveLength(2);

  drawing.show(around("Ada", ["Ben", "Cleo"], pathToCleo));
  drawing.show(around("Ada", ["Ben", "Cleo"]));
  vi.advanceTimersByTime(5000);
  expect(lit()).toEqual([]);
});

test("does not take long to light up a long path", () => {
  vi.useFakeTimers();
  vi.stubGlobal("matchMedia", () => ({ matches: false }));
  const names = Array.from({ length: 41 }, (_, i) => `Person ${i}`);
  const links = names.slice(1).map((to, i) => ({ from: names[i]!, to, kind: "met" as const }));
  const drawing = new Drawing(document.createElement("div"), () => {});
  drawing.show(
    around(names[0]!, names.slice(1), { target: person(names[40]!), people: names.map(person), links, othersExist: false }),
  );
  vi.advanceTimersByTime(1500);
  expect(lit()).toHaveLength(40);
});

test("makes the dots of a crowded orbit smaller when the window gets smaller", () => {
  const drawing = new Drawing(document.createElement("div"), () => {});
  drawing.show(around("Ada", Array.from({ length: 100 }, (_, i) => `Person ${i}`)));
  const before = screen.graph.getNodeAttribute("Person 5", "size");

  screen.size = { width: 700, height: 450 };
  screen.listeners.get("resize")!();
  expect(screen.graph.getNodeAttribute("Person 5", "size")).toBeLessThan(before / 1.5);
});
