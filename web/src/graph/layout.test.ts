import { expect, test } from "vitest";
import type { GraphAround } from "../api/client";
import { placePeople, UNCHARTED } from "./layout";

const people = (orbit: string, count: number) =>
  Array.from({ length: count }, (_, i) => ({ id: `${orbit}-${i}`, name: `Person ${i}`, photoId: null }));

const crowded: GraphAround = {
  main: { id: "main", name: "Main", photoId: null },
  orbits: [100, 150, 200, 250, 300, 300, 300].map((count, i) => ({
    distance: i + 1,
    total: 5000,
    people: people(`orbit-${i + 1}`, count),
  })),
  links: [],
  uncharted: { total: 5000, people: people("uncharted", 100) },
  path: null,
};

const distance = (person: { x: number; y: number }) => Math.hypot(person.x, person.y);

test("puts the main person in the centre and orbits further out, with a clear gap between them", () => {
  const placed = placePeople(crowded, 0.55);
  expect(placed).toHaveLength(1 + 1600 + 100);
  expect(placed[0]).toMatchObject({ id: "main", x: 0, y: 0 });

  for (let orbit = 1; orbit <= UNCHARTED; orbit++) {
    const inner = Math.max(...placed.filter((p) => p.orbit === orbit - 1).map(distance));
    const outer = Math.min(...placed.filter((p) => p.orbit === orbit).map(distance));
    // Wide enough to tell the orbits apart, and for the number of the orbit.
    expect(outer - inner, `between orbit ${orbit - 1} and ${orbit}`).toBeGreaterThanOrEqual(60);
  }
});

// From a small window (about 330 pixels) to a large screen (about 1,600 pixels).
test.each([0.2, 0.4, 0.55, 1])("keeps dots apart when every orbit is full, at %s pixels per unit", (pixelsPerUnit) => {
  const placed = placePeople(crowded, pixelsPerUnit);
  for (let orbit = 1; orbit <= UNCHARTED; orbit++) {
    const onOrbit = placed.filter((p) => p.orbit === orbit);
    const nearest = Math.min(
      ...onOrbit.flatMap((one, i) => onOrbit.slice(i + 1).map((other) => Math.hypot(one.x - other.x, one.y - other.y))),
    );
    expect(nearest * pixelsPerUnit, `orbit ${orbit}`).toBeGreaterThan(onOrbit[0]!.size * 2);
  }
});

test("draws nothing when there is nobody", () => {
  expect(
    placePeople({ main: null, orbits: [], links: [], uncharted: { total: 0, people: [] }, path: null }, 1),
  ).toEqual([]);
});
