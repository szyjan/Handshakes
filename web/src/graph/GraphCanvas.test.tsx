import { cleanup, render } from "@testing-library/react";
import { afterEach, expect, test, vi } from "vitest";
import type { GraphAround } from "../api/client";
import { GraphCanvas } from "./GraphCanvas";

const show = vi.hoisted(() => vi.fn());
vi.mock("./drawing", () => ({
  Drawing: class {
    show = show;
    close() {}
  },
}));

afterEach(cleanup);

test("tells the drawing how to light up a path, and again when that changes", () => {
  const graph: GraphAround = { main: null, orbits: [], links: [], uncharted: { total: 0, people: [] }, path: null };
  const onSelect = () => {};
  const { rerender } = render(<GraphCanvas graph={graph} gradually onSelect={onSelect} />);
  expect(show).toHaveBeenLastCalledWith(graph, true);
  rerender(<GraphCanvas graph={graph} gradually={false} onSelect={onSelect} />);
  expect(show).toHaveBeenLastCalledWith(graph, false);
});
