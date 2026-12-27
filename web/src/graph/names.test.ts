import { expect, test } from "vitest";
import { placeNames, type NamedStar } from "./names";

const star = (name: string, x: number, y: number): NamedStar => ({ id: name, name, x, y, radius: 10 });
const sides = (...path: NamedStar[]) => Object.fromEntries(placeNames(path));

test("keeps the name of the main person away from the first line", () => {
  expect(sides(star("Ada", 0, 0), star("Ben", 0, 100)).Ada).toBe("above");
  expect(sides(star("Ada", 0, 0), star("Ben", 0, -100)).Ada).toBe("below");
});

test("puts names outwards when nothing is in the way", () => {
  expect(sides(star("Ada", 0, 0), star("Ben", 200, 0)).Ben).toBe("right");
  expect(sides(star("Ada", 0, 0), star("Ben", -200, 0)).Ben).toBe("left");
});

test("moves a name off the line that goes on outwards", () => {
  const { Ben } = sides(star("Ada", 0, 0), star("Ben", 200, 0), star("Cleo", 400, 0));
  expect(["above", "below"]).toContain(Ben);
});

test("does not put names over each other or over a star", () => {
  const path = [star("Ada", 0, 0), star("Benedict", 100, 0), star("Cleopatra", 140, 0), star("Daniel", 180, 0)];
  const found = sides(...path);
  expect(found.Benedict).not.toBe("right");
  expect(found.Benedict).not.toBe(found.Cleopatra);
});

test("a long path takes no noticeable time", () => {
  const path = Array.from({ length: 200 }, (_, i) => star(`Person ${i}`, Math.cos(i) * i, Math.sin(i) * i));
  const start = performance.now();
  expect(placeNames(path).size).toBe(200);
  expect(performance.now() - start).toBeLessThan(500);
});
