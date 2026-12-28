import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import type { LinkKind } from "../api/client";
import { App } from "../App";

vi.mock("../graph/GraphCanvas", () => ({
  GraphCanvas: ({ onSelect }: { onSelect: (person: undefined) => void }) => (
    <button onClick={() => onSelect(undefined)}>Empty sky</button>
  ),
}));

vi.mock("../picture", async (original) => ({ ...(await original<object>()), shrink: async () => "small" }));

/** A small stand-in for the server that remembers changes. */
let people: Map<string, { name: string; description: string | null }>;
let links: { ends: [string, string]; kind: LinkKind; evidenceCount?: number }[];
let photos: Map<string, string>;
let failing: number | undefined;

const other = (ends: [string, string], id: string) => (ends[0] === id ? ends[1] : ends[0]);
const person = (id: string) => ({ id, name: people.get(id)!.name, photoId: photos.get(id) ?? null });
const linkBetween = (one: string, two: string) => links.find(({ ends }) => ends.includes(one) && ends.includes(two));

async function answer(request: Request): Promise<Response> {
  const { pathname, searchParams } = new URL(request.url);
  if (request.method !== "GET" && failing) {
    const errors = failing === 400 ? { name: ["A name needs at least one letter or digit."] } : undefined;
    return Response.json({ errors }, { status: failing });
  }
  if (pathname === "/api/graph") {
    const count = (id: string) => links.filter(({ ends }) => ends.includes(id)).length;
    const main = searchParams.get("mainPersonId") ?? [...people.keys()].sort((a, b) => count(b) - count(a))[0];
    const target = searchParams.get("targetPersonId");
    if (main === undefined) {
      return Response.json({ main: null, orbits: [], links: [], uncharted: { total: 0, people: [] }, path: null });
    }
    if (!people.has(main)) return new Response(null, { status: 404 });
    return Response.json({
      main: person(main),
      orbits: [],
      links: [],
      uncharted: { total: 0, people: [] },
      path: target && people.has(target) ? { target: person(target), people: [], links: [], othersExist: false } : null,
    });
  }
  const [, , , id, part, otherId] = pathname.split("/");
  if (part === "photo") {
    if (request.method === "PUT") photos.set(id!, (await request.json()).picture);
    else photos.delete(id!);
    return new Response(null, { status: 204 });
  }
  if (id === undefined) {
    if (request.method === "GET") {
      const found = [...people.keys()].filter((one) => one.includes(searchParams.get("name")!));
      return Response.json({
        total: found.length,
        people: found.map((one) => ({ ...person(one), description: null, linkCount: 0 })),
      });
    }
    const body = await request.json();
    const added = body.name.toLowerCase();
    people.set(added, body);
    if (body.firstLink) links.push({ ends: [added, body.firstLink.personId], kind: body.firstLink.kind });
    return Response.json(person(added), { status: 201 });
  }
  if (!people.has(id)) return new Response(null, { status: 404 });
  if (otherId !== undefined && request.method === "GET") return Response.json({ kind: "met", evidence: [] });
  if (otherId !== undefined) {
    links = links.filter((link) => link !== linkBetween(id, otherId));
    if (request.method === "PUT") links.push({ ends: [id, otherId], kind: (await request.json()).kind });
    return new Response(null, { status: 204 });
  }
  if (request.method === "GET") {
    const known = links.filter(({ ends }) => ends.includes(id));
    return Response.json({
      ...person(id),
      description: people.get(id)!.description,
      links: known.map(({ ends, kind, evidenceCount = 0 }) => ({
        personId: other(ends, id),
        name: person(other(ends, id)).name,
        kind,
        evidenceCount,
      })),
    });
  }
  if (request.method === "PUT") {
    people.set(id, await request.json());
    return Response.json(person(id));
  }
  people.delete(id);
  links = links.filter(({ ends }) => !ends.includes(id));
  return new Response(null, { status: 204 });
}

beforeEach(() => {
  failing = undefined;
  photos = new Map();
  people = new Map(["Ada", "Ben", "Cleo"].map((name) => [name.toLowerCase(), { name, description: null }]));
  links = [{ ends: ["ada", "ben"], kind: "met" }];
  window.localStorage.clear();
  window.history.replaceState(null, "", "/");
  vi.stubGlobal("fetch", answer);
});

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

const type = (label: string, value: string) => fireEvent.change(screen.getByLabelText(label), { target: { value } });
const press = (name: string) => fireEvent.click(screen.getByRole("button", { name }));
const mainPerson = () => screen.findByRole("region", { name: "Main person" });

async function edit(name: string) {
  fireEvent.click(await screen.findByRole("button", { name: `Edit ${name}` }));
  await screen.findByRole("heading", { name: `Edit ${name}` });
}

test("adds a person linked to the main person, and selects them", async () => {
  render(<App />);
  await mainPerson();
  press("Add a person");
  type("Name", "Dan");
  type("Description (optional)", "from work");
  fireEvent.click(screen.getByRole("radio", { name: "They met" }));
  press("Add");

  within(await screen.findByRole("region", { name: "Selected person" })).getByText("Dan");
  expect(people.get("dan")).toMatchObject({ name: "Dan", description: "from work" });
  expect(linkBetween("dan", "ada")?.kind).toBe("met");
});

test("adds a person without a link, also as the first one", async () => {
  people.clear();
  links = [];
  render(<App />);
  await screen.findByText("There is nobody in this graph yet.");
  press("Add a person");
  expect(screen.queryByRole("radio")).toBeNull();
  type("Name", "Dan");
  press("Add");
  within(await mainPerson()).getByText("Dan");
  expect(links).toHaveLength(0);
});

test("keeps what was typed when the server refuses it, and says why", async () => {
  render(<App />);
  await mainPerson();
  press("Add a person");
  type("Name", "!");
  failing = 400;
  press("Add");
  await screen.findByText("A name needs at least one letter or digit.");
  failing = 500;
  press("Add");
  await screen.findByText(/This did not work/);
  expect(screen.getByLabelText<HTMLInputElement>("Name").value).toBe("!");
});

test("changes a name, and shows it in the graph's details too", async () => {
  render(<App />);
  await edit("Ada");
  type("Name", "Ada Falk");
  press("Save");
  await screen.findByText("Saved");
  press("Close");
  await waitFor(async () => within(await mainPerson()).getByText("Ada Falk"));
});

test("adds, upgrades and removes links", async () => {
  render(<App />);
  await edit("Ada");
  fireEvent.change(screen.getByLabelText("Kind of link with Ben"), { target: { value: "handshake" } });
  await waitFor(() => expect(linkBetween("ada", "ben")?.kind).toBe("handshake"));

  type("Link to someone", "cleo");
  fireEvent.click(await screen.findByRole("button", { name: "Cleo 0 links" }));
  await screen.findByText(/^2 links/);
  expect(linkBetween("ada", "cleo")?.kind).toBe("handshake");

  await waitFor(() => press("Remove the link with Ben"));
  await screen.findByText(/^1 link\./);
  expect(linkBetween("ada", "ben")).toBeUndefined();
});

test("says what else goes before deleting, and then moves on to another main person", async () => {
  render(<App />);
  await edit("Ada");
  press("Delete this person");
  screen.getByText(/Delete Ada\? This also deletes their only link\./);
  press("Keep");
  expect(people.has("ada")).toBe(true);

  press("Delete this person");
  press("Delete");
  await waitFor(async () => within(await mainPerson()).getByText("Ben"));
  expect(people.has("ada")).toBe(false);
});

test("keeps the main person when somebody else gets the most links", async () => {
  render(<App />);
  await mainPerson();
  links.push({ ends: ["ben", "cleo"], kind: "met" });
  await edit("Ada");
  type("Name", "Ada Falk");
  press("Save");
  await screen.findByText("Saved");
  press("Close");
  await waitFor(async () => within(await mainPerson()).getByText("Ada Falk"));
});

test("shows an edited person again after a click on the empty sky", async () => {
  render(<App />);
  type("Search for a person", await mainPerson().then(() => "cleo"));
  fireEvent.click(await screen.findByRole("button", { name: "Cleo 0 links" }));
  await edit("Cleo");
  press("Empty sky");
  type("Name", "Cleo Falk");
  press("Save");
  await screen.findByText("Saved");
  press("Close");
  within(await screen.findByRole("region", { name: "Selected person" })).getByText("Cleo Falk");
});

test("shows some of many links, and finds the others by name", async () => {
  for (let i = 100; i < 160; i++) {
    people.set(`p${i}`, { name: `Łukasz ${i}`, description: null });
    links.push({ ends: ["ada", `p${i}`], kind: "met" });
  }
  render(<App />);
  await edit("Ada");
  expect(screen.getAllByRole("combobox")).toHaveLength(50);
  screen.getByText(/Showing 50 of 61/);
  type("Find in these links", "lukasz 159");
  expect(screen.getAllByRole("combobox")).toHaveLength(1);
  screen.getByLabelText("Kind of link with Łukasz 159");
});

test("says that a change is saved when only loading it again fails", async () => {
  render(<App />);
  await edit("Ada");
  vi.stubGlobal("fetch", async (request: Request) =>
    request.method === "GET" && request.url.endsWith("/api/people/ada")
      ? new Response(null, { status: 500 })
      : answer(request),
  );
  type("Name", "Ada Falk");
  press("Save");
  await screen.findByText(/The change is saved, but/);
  press("Close");
  await waitFor(async () => within(await mainPerson()).getByText("Ada Falk"));
});

test("does not call text saved that was typed later, and says when someone is already linked", async () => {
  render(<App />);
  await edit("Ada");
  press("Save");
  await screen.findByText("Saved");
  type("Description (optional)", "more");
  expect(screen.queryByText("Saved")).toBeNull();

  type("Link to someone", "ben");
  fireEvent.click(await screen.findByRole("button", { name: "Ben 0 links" }));
  await screen.findByText("Ben is already linked.");
  expect(linkBetween("ada", "ben")?.kind).toBe("met");
});

test("adds, shows and removes a photo", async () => {
  render(<App />);
  await edit("Ada");
  fireEvent.change(screen.getByLabelText("Choose a photo (optional)"), {
    target: { files: [new File(["x"], "ada.png")] },
  });
  const photo = await screen.findByAltText("Photo of Ada");
  expect(photo.getAttribute("src")).toBe("/api/pictures/small");
  press("Close");
  within(await mainPerson()).getByAltText("Photo of Ada");

  await edit("Ada");
  press("Remove photo");
  await waitFor(() => expect(screen.queryByAltText("Photo of Ada")).toBeNull());
  expect(photos.size).toBe(0);
});

test("asks before removing a link that has evidence", async () => {
  links[0]!.evidenceCount = 2;
  render(<App />);
  await edit("Ada");
  press("Delete this person");
  screen.getByText(/also deletes their only link and 2 pieces of evidence/);
  press("Keep");
  press("Remove the link with Ben");
  screen.getByText(/also deletes 2 pieces of evidence/);
  expect(links).toHaveLength(1);
  press("Remove the link");
  await waitFor(() => expect(links).toHaveLength(0));
  // The question must not come back when they are linked again.
  type("Link to someone", "ben");
  fireEvent.click(await screen.findByRole("button", { name: /^Ben/ }));
  await waitFor(() => expect(links).toHaveLength(1));
  await screen.findByRole("button", { name: "Remove the link with Ben" });
  expect(screen.queryByRole("group", { name: "Confirm removing the link" })).toBeNull();
});

test("says that a photo is deleted too", async () => {
  photos.set("cleo", "p1");
  window.history.replaceState(null, "", "/?main=cleo");
  render(<App />);
  await edit("Cleo");
  press("Delete this person");
  screen.getByText("Delete Cleo? This also deletes their photo. You cannot undo this.");
});

test("opens the evidence of a link and comes back, but not before the name is saved", async () => {
  render(<App />);
  await edit("Ada");
  const open = () => screen.getByRole<HTMLButtonElement>("button", { name: "Evidence for the link with Ben" });
  type("Name", "Ada L");
  expect(open().disabled).toBe(true);
  type("Name", "Ada");
  fireEvent.click(open());
  await screen.findByRole("heading", { name: "Ada and Ben" });
  await screen.findByText("They met, not documented yet");
  press("Close");
  await screen.findByRole("heading", { name: "Edit Ada" });
});
