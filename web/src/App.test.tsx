import { act, cleanup, fireEvent, render, screen, within } from "@testing-library/react";
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import type { GraphAround, PeoplePage } from "./api/client";
import { App } from "./App";

// The test browser has no WebGL, so the drawing is replaced by a list of the names it would draw.
vi.mock("./graph/GraphCanvas", () => ({
  GraphCanvas: ({
    graph,
    gradually,
    onSelect,
  }: {
    graph: GraphAround;
    gradually: boolean;
    onSelect: (person: { id: string; name: string }) => void;
  }) => (
    <div data-testid="graph" data-gradually={gradually}>
      {[...graph.orbits.flatMap((orbit) => orbit.people), ...graph.uncharted.people].map((person) => (
        <button key={person.id} onClick={() => onSelect(person)}>
          {person.name}
        </button>
      ))}
    </div>
  ),
}));

let requests: URL[] = [];

const everyone = { ada: "Ada", ben: "Ben", cleo: "Cleo" };

/** Ada and Ben know each other. Cleo has no path to them. */
function answer(address: URL): Response {
  if (address.pathname === "/api/people") {
    const people = Object.entries(everyone)
      .filter(([id]) => id.includes(address.searchParams.get("name")!))
      .map(([id, name]) => ({ id, name, description: null, linkCount: 1 }));
    return Response.json({ total: people.length, people } satisfies PeoplePage);
  }
  requests.push(address);
  const id = (address.searchParams.get("mainPersonId") ?? "ada") as keyof typeof everyone;
  if (!(id in everyone)) {
    return new Response(null, { status: id === ("junk" as string) ? 400 : 404 });
  }
  const other = id === "ada" ? "ben" : "ada";
  const target = address.searchParams.get("targetPersonId") as keyof typeof everyone | null;
  const uncharted =
    address.searchParams.get("showUncharted") === "true" ? [{ id: "cleo", name: "Cleo", photoId: null }] : [];
  return Response.json({
    main: { id, name: everyone[id], photoId: null },
    orbits: [1, 2, 3, 4, 5, 6, 7].map((distance) => ({
      distance,
      total: distance === 1 ? 1200 : 0,
      people: distance === 1 ? [{ id: other, name: everyone[other], photoId: null }] : [],
    })),
    links: [{ from: id, to: other, kind: "handshake" }],
    uncharted: { total: 1, people: uncharted },
    path:
      target && target in everyone
        ? {
            target: { id: target, name: everyone[target], photoId: null },
            people:
              target === "cleo" ? [] : [id, target].map((one) => ({ id: one, name: everyone[one], photoId: null })),
            links: target === "cleo" ? [] : [{ from: id, to: target, kind: "met" }],
            othersExist: true,
          }
        : null,
  } satisfies GraphAround);
}

const centerSection = () => screen.findByRole("region", { name: "Center" });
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
  within(await centerSection()).getByText("Ada");
  screen.getByRole("row", { name: "Orbit 1 showing 1 of 1,200" });
  screen.getByRole("row", { name: "Distant orbit, 7+ 0" });
  screen.getByRole("row", { name: "Uncharted 1, hidden" });
});

test("makes a selected person the center, and Back undoes it", async () => {
  render(<App />);
  fireEvent.click(await screen.findByRole("button", { name: "Ben" }));
  fireEvent.click(screen.getByRole("button", { name: "Center on this person" }));

  await screen.findByRole("button", { name: "Ada" });
  within(await centerSection()).getByText("Ben");
  expect(window.location.search).toBe("?main=ben");
  expect(window.localStorage.getItem("handshakes.main")).toBe("ben");
  expect(screen.queryByRole("region", { name: "Selected person" })).toBeNull();

  act(() => window.history.back());
  await screen.findByRole("button", { name: "Ben" });
  within(await centerSection()).getByText("Ada");
});

test("shows the path to a person found by search, and clears it", async () => {
  render(<App />);
  fireEvent.change(await screen.findByRole("searchbox"), { target: { value: "ben" } });
  fireEvent.click(await screen.findByRole("button", { name: "Ben 1 link" }));

  await screen.findByText("Shortest known path: 1 link");
  expect(screen.getAllByRole("listitem").map((item) => item.textContent)).toEqual(["Ada ", "Ben met"]);
  screen.getByText("Other paths of the same length exist.");

  fireEvent.click(screen.getByRole("button", { name: "Clear" }));
  await vi.waitFor(() => expect(lastRequest().has("targetPersonId")).toBe(false));
  expect(screen.queryByRole("region", { name: "Selected person" })).toBeNull();
});

test("remembers whether paths light up gradually", async () => {
  render(<App />);
  const name = "Light up paths gradually";
  fireEvent.click(await screen.findByRole("checkbox", { name, checked: true }));
  cleanup();

  render(<App />);
  const checkbox = await screen.findByRole("checkbox", { name, checked: false });
  expect(screen.getByTestId("graph").dataset.gradually).toBe("false");
  fireEvent.click(checkbox);
  expect(screen.getByTestId("graph").dataset.gradually).toBe("true");
  cleanup();

  render(<App />);
  await screen.findByRole("checkbox", { name, checked: true });
});

test("says so when no path is known", async () => {
  render(<App />);
  fireEvent.change(await screen.findByRole("searchbox"), { target: { value: "cleo" } });
  fireEvent.click(await screen.findByRole("button", { name: "Cleo 1 link" }));
  await screen.findByText("No path is known between Ada and Cleo.");
});

test("starts with the last center", async () => {
  window.localStorage.setItem("handshakes.main", "ben");
  render(<App />);
  within(await centerSection()).getByText("Ben");
});

test.each(["junk", "deleted"])("falls back when the center is %s", async (id) => {
  window.localStorage.setItem("handshakes.main", id);
  render(<App />);
  within(await centerSection()).getByText("Ada");
  expect(window.location.search).toBe("?main=ada");
  expect(window.localStorage.getItem("handshakes.main")).toBe("ada");
});

test("the switches ask for a new graph", async () => {
  render(<App />);
  fireEvent.click(await screen.findByRole("checkbox", { name: "Show uncharted people" }));
  await screen.findByRole("button", { name: "Cleo" });

  fireEvent.click(screen.getByRole("checkbox", { name: "Handshakes only" }));
  await vi.waitFor(() => expect(lastRequest().get("handshakesOnly")).toBe("true"));
  within(await centerSection()).getByText("Ada");
});

test("says so when there is nobody yet", async () => {
  vi.stubGlobal("fetch", async () =>
    Response.json({
      main: null,
      orbits: [],
      links: [],
      uncharted: { total: 0, people: [] },
      path: null,
    } satisfies GraphAround),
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
  within(await centerSection()).getByText("Ada");
  expect(screen.queryByRole("alert")).toBeNull();
});
