import { expect, test } from "vitest";
import { traced, type PathLine } from "./background";

// The first line is 30 long, the second 10.
const path: PathLine[] = [
  { from: { x: 0, y: 0 }, to: { x: 30, y: 0 }, kind: "handshake" },
  { from: { x: 30, y: 0 }, to: { x: 30, y: 10 }, kind: "met" },
];

test("the light moves at the same speed on every line", () => {
  expect(traced(path, 0)).toEqual([]);
  expect(traced(path, 0.5)).toEqual([{ ...path[0], to: { x: 20, y: 0 } }]);
  expect(traced(path, 0.875)).toEqual([path[0], { ...path[1], to: { x: 30, y: 5 } }]);
  expect(traced(path, 1)).toEqual(path);
});

test("there is nothing to light without a path", () => {
  expect(traced([], 1)).toEqual([]);
});
