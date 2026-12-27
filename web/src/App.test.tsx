import { act, cleanup, fireEvent, render, screen, within } from "@testing-library/react";
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import type { GraphAround } from "./api/client";
import { App } from "./App";

// The test browser has no WebGL, so the drawing is replaced by a list of the names it would draw.
vi.mock("./graph/GraphCanvas", () => ({
  GraphCanvas: ({ graph, onSelect }: { graph: GraphAround; onSelect: (person: { id: string; name: string }) => void }) => (
    <div data-testid="graph">
      {[...graph.orbits.flatMap((orbit) => orbit.people), ...graph.uncharted.people].map((person) => (
        <button key={person.id} onClick={() => onSelect(person)}>
          {person.name}
        </button>
      ))}
    </div>
  ),
}));

let requests: URL[] = [];

/** Ada and Ben know each other. Cleo has no path to them. */
function answer(address: URL): Response {
  requests.push(address);
  const everyone = { ada: "Ada", ben: "Ben", cleo: "Cleo" };
  const id = (address.searchParams.get("mainPersonId") ?? "ada") as keyof typeof everyone;
  if (!(id in everyone)) {
    return new Response(null, { status: id === ("junk" as string) ? 400 : 404 });
  }
  const other = id === "ada" ? "ben" : "ada";
  const uncharted = address.searchParams.get("showUncharted") === "true" ? [{ id: "cleo", name: "Cleo" }] : [];
  return Response.json({
    main: { id, name: everyone[id] },
    orbits: [1, 2, 3, 4, 5, 6, 7].map((distance) => ({
      distance,
      total: distance === 1 ? 1200 : 0,
      people: distance === 1 ? [{ id: other, name: everyone[other] }] : [],
    })),
    links: [{ from: id, to: other, kind: "handshake" }],
    uncharted: { total: 1, people: uncharted },
  } satisfies GraphAround);
}

const mainPerson = () => screen.findByRole("region", { name: "Main person" });
const lastRequest = () => requests.at(-1)!.searchParams;

beforeEach(() => {
  requests = [];
  window.localStorage.clear();
  window.history.replaceState(null, "", "/");
  vi.stubGlobal("fetch", async (request: Request) => answer(new URL(request.url)));
});

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

test("shows how many people each orbit has and shows", async () => {
  render(<App />);
  within(await mainPerson()).getByText("Ada");
  screen.getByRole("row", { name: "Orbit 1 showing 1 of 1,200" });
  screen.getByRole("row", { name: "Distant orbit, 7+ 0" });
  screen.getByRole("row", { name: "Uncharted 1, hidden" });
});

test("makes a selected person the main person, and Back undoes it", async () => {
  render(<App />);
  fireEvent.click(await screen.findByRole("button", { name: "Ben" }));
  fireEvent.click(screen.getByRole("button", { name: "Make main person" }));

  await screen.findByRole("button", { name: "Ada" });
  within(await mainPerson()).getByText("Ben");
  expect(window.location.search).toBe("?main=ben");
  expect(window.localStorage.getItem("handshakes.main")).toBe("ben");
  expect(screen.queryByRole("region", { name: "Selected person" })).toBeNull();

  act(() => window.history.back());
  await screen.findByRole("button", { name: "Ben" });
  within(await mainPerson()).getByText("Ada");
});

test("starts with the last main person", async () => {
  window.localStorage.setItem("handshakes.main", "ben");
  render(<App />);
  within(await mainPerson()).getByText("Ben");
});

test.each(["junk", "deleted"])("falls back when the main person is %s", async (id) => {
  window.localStorage.setItem("handshakes.main", id);
  render(<App />);
  within(await mainPerson()).getByText("Ada");
  expect(window.location.search).toBe("?main=ada");
  expect(window.localStorage.getItem("handshakes.main")).toBe("ada");
});

test("the switches ask for a new graph", async () => {
  render(<App />);
  fireEvent.click(await screen.findByRole("checkbox", { name: "Show uncharted people" }));
  await screen.findByRole("button", { name: "Cleo" });

  fireEvent.click(screen.getByRole("checkbox", { name: "Handshakes only" }));
  await vi.waitFor(() => expect(lastRequest().get("handshakesOnly")).toBe("true"));
  within(await mainPerson()).getByText("Ada");
});

test("says so when there is nobody yet", async () => {
  vi.stubGlobal("fetch", async () =>
    Response.json({ main: null, orbits: [], links: [], uncharted: { total: 0, people: [] } } satisfies GraphAround),
  );
  render(<App />);
  await screen.findByText("There is nobody in this graph yet.");
});

test("can try again after a failure", async () => {
  vi.stubGlobal("fetch", async () => new Response(null, { status: 500 }));
  render(<App />);
  await screen.findByRole("alert");
  vi.stubGlobal("fetch", async (request: Request) => answer(new URL(request.url)));
  fireEvent.click(screen.getByRole("button", { name: "Try again" }));
  within(await mainPerson()).getByText("Ada");
  expect(screen.queryByRole("alert")).toBeNull();
});
