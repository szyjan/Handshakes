import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import type { LinkKind } from "../api/client";
import { App } from "../App";

vi.mock("../graph/GraphCanvas", () => ({
  GraphCanvas: ({ onSelect }: { onSelect: (person: { id: string; name: string }) => void }) => (
    <button onClick={() => onSelect({ id: "cleo", name: "Cleo" })}>Star of Cleo</button>
  ),
}));

/** A small stand-in for the server that remembers changes. */
let people: Map<string, { name: string; description: string | null }>;
let links: { ends: [string, string]; kind: LinkKind }[];
/** Runs before a request is answered. It can wait, or answer something else. */
let before: (request: Request) => Promise<Response | undefined> | undefined;
let requests: string[];

const person = (id: string) => ({ id, name: people.get(id)!.name, photoId: null });
const linkBetween = (one: string, two: string) => links.find(({ ends }) => ends.includes(one) && ends.includes(two));
const missing = () => new Response(null, { status: 404 });

async function work(request: Request): Promise<Response> {
  const { pathname, searchParams } = new URL(request.url);
  if (pathname === "/api/graph") {
    const main = searchParams.get("mainPersonId") ?? [...people.keys()][0];
    const target = searchParams.get("targetPersonId");
    if (main !== undefined && !people.has(main)) return missing();
    return Response.json({
      main: main === undefined ? null : person(main),
      orbits: [],
      links: [],
      uncharted: { total: 0, people: [] },
      path: target && people.has(target) ? { target: person(target), people: [], links: [], othersExist: false } : null,
    });
  }
  const [, , , id, part, otherId] = pathname.split("/");
  if (id === undefined && request.method === "GET") {
    const words = searchParams.get("name")!.toLowerCase().split(" ");
    const found = [...people.keys()].filter((one) =>
      words.every((word) => people.get(one)!.name.toLowerCase().includes(word)),
    );
    return Response.json({
      total: found.length,
      people: found
        .slice(0, Number(searchParams.get("limit")))
        .map((one) => ({ id: one, ...people.get(one)!, linkCount: links.filter((l) => l.ends.includes(one)).length })),
    });
  }
  if (id === undefined) {
    const { firstLink, name, description } = await request.json();
    if (firstLink && !people.has(firstLink.personId)) {
      const errors = { "firstLink.personId": ["The person to link to is not in the graph any more."] };
      return Response.json({ errors }, { status: 400 });
    }
    let added = name.toLowerCase();
    while (people.has(added)) added += "+";
    people.set(added, { name, description });
    if (firstLink) links.push({ ends: [added, firstLink.personId], kind: firstLink.kind });
    return Response.json(person(added), { status: 201 });
  }
  if (!people.has(id)) return missing();
  if (part === "merge") {
    const other = person(otherId!);
    if (request.method === "GET") {
      const side = (one: string) => ({ ...person(one), description: null, links: 0 });
      const sides = { kept: side(id), removed: side(other.id) };
      return Response.json({ ...sides, movedLinks: 0, shared: [], between: null, version: "1" });
    }
    people.delete(other.id);
    links = links.map((link) => ({
      ...link,
      ends: link.ends.map((end) => (end === other.id ? id : end)) as [string, string],
    }));
    return Response.json(person(id));
  }
  if (otherId !== undefined) {
    const link = linkBetween(id, otherId);
    if (request.method === "GET") return link ? Response.json({ kind: link.kind, evidence: [] }) : missing();
    if (!people.has(otherId)) return missing();
    links = links.filter((one) => one !== link);
    links.push({ ends: [id, otherId], kind: (await request.json()).kind });
    return new Response(null, { status: 204 });
  }
  if (request.method === "PUT") {
    people.set(id, await request.json());
    return Response.json(person(id));
  }
  if (request.method === "DELETE") {
    people.delete(id);
    links = links.filter(({ ends }) => !ends.includes(id));
    return new Response(null, { status: 204 });
  }
  const known = links.filter(({ ends }) => ends.includes(id));
  return Response.json({
    ...person(id),
    description: people.get(id)!.description,
    links: known.map(({ ends, kind }) => {
      const other = ends[0] === id ? ends[1] : ends[0];
      return { personId: other, name: people.get(other)!.name, kind, evidenceCount: 0 };
    }),
  });
}

beforeEach(() => {
  requests = [];
  before = () => undefined;
  people = new Map(["Ada", "Ben", "Cleo"].map((name) => [name.toLowerCase(), { name, description: null }]));
  links = [{ ends: ["ada", "ben"], kind: "met" }];
  window.localStorage.clear();
  window.history.replaceState(null, "", "/");
  vi.stubGlobal("fetch", async (request: Request) => {
    requests.push(`${request.method} ${new URL(request.url).pathname}`);
    return (await before(request)) ?? work(request);
  });
});

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

const press = (name: string | RegExp) => fireEvent.click(screen.getByRole("button", { name }));
const field = () => screen.getByRole<HTMLInputElement>("combobox", { name: "Name" });
const type = (value: string) => fireEvent.change(field(), { target: { value } });
const key = (name: string, more = {}) => fireEvent.keyDown(field(), { key: name, ...more });
const option = (name: RegExp) => screen.findByRole("option", { name });
const pick = (kind: string) => fireEvent.click(screen.getByRole("radio", { name: kind }));

async function start() {
  render(<App />);
  fireEvent.click(await screen.findByRole("button", { name: "Add people linked to Ada" }));
}

/** Waits until a name is put aside, and gets it back with ↑ in the empty field. */
async function takeBack(name: string, why: RegExp) {
  const row = await screen.findByText((text) => text.startsWith(`“${name}” is not added yet`));
  expect(row.textContent).toMatch(why);
  expect(field().value).toBe("");
  key("ArrowUp");
  expect(field().value).toBe(name);
}

async function add(name: string) {
  type(name);
  key("Enter");
  await screen.findByText(`${name} is added.`);
}

/** Holds back the answers to these requests until it is called. */
function hold(method: string, path: string, answer = work) {
  let release = () => {};
  const waiting = new Promise<void>((done) => (release = done));
  before = (request) =>
    request.method === method && new URL(request.url).pathname === path
      ? waiting.then(() => answer(request))
      : undefined;
  return release;
}

test("adds one person after another, all linked to the same one", async () => {
  await start();
  await add("Dan");
  expect(field().value).toBe("");
  // Neither saving nor a click on the graph changes who the next person is linked to.
  press("Star of Cleo");
  pick("Met");
  fireEvent.change(screen.getByLabelText(/^Description/), { target: { value: "from work" } });
  await add("Eve");
  await add("Finn");

  expect(["dan", "eve", "finn"].map((id) => linkBetween("ada", id)?.kind)).toEqual(["handshake", "met", "met"]);
  expect(linkBetween("dan", "eve")).toBeUndefined();
  expect(people.get("eve")?.description).toBe("from work");
  expect(people.get("finn")?.description).toBe("");
  screen.getByRole("heading", { name: "Added now (3)" });
  press("Done");
  await screen.findByRole("region", { name: "Main person" });
});

test("starts with the first person in an empty graph, and links the next ones to them", async () => {
  people.clear();
  links = [];
  render(<App />);
  await screen.findByText("There is nobody in this graph yet.");
  press("Add the first person");
  expect(screen.queryByRole("radio")).toBeNull();
  await add("Dan");
  expect(links).toHaveLength(0);
  await screen.findByText("Main person");
  await add("Eve");
  expect(linkBetween("dan", "eve")?.kind).toBe("handshake");
});

test("adds somebody without a link", async () => {
  await start();
  pick("No link yet");
  await add("Dan");
  expect(links).toHaveLength(1);
  type("cleo");
  fireEvent.click(await option(/^Cleo/));
  screen.getByText(/Cleo is in the graph already/);
  expect(links).toHaveLength(1);
});

test("asks when the name is in the graph, and links the chosen person", async () => {
  await start();
  type("cle");
  await option(/^Cleo/);
  key("Enter");
  screen.getByText(/^1 person matches/);
  expect(links).toHaveLength(1);

  key("ArrowDown");
  expect(screen.getByRole("option", { selected: true }).textContent).toMatch(/^Cleo/);
  key("Enter");
  await screen.findByText("Cleo is linked.");
  expect(linkBetween("ada", "cleo")?.kind).toBe("handshake");
  expect(people.size).toBe(3);
});

test("also asks when Enter comes before the search has answered", async () => {
  await start();
  type("cleo");
  key("Enter");
  await takeBack("cleo", /1 person matches “cleo”/);
  // Before the matches are on the screen, Ctrl+Enter is only another check.
  key("Enter", { ctrlKey: true });
  await takeBack("cleo", /1 person matches “cleo”/);
  expect(people.size).toBe(3);

  await option(/^Add “cleo” as a new person/);
  key("Enter", { ctrlKey: true });
  await screen.findByText("Added another cleo. A description helps to tell them apart: choose Edit.");
  expect(people.size).toBe(4);

  type("cleo");
  fireEvent.change(screen.getByLabelText(/^Description/), { target: { value: "from work" } });
  fireEvent.click(await option(/^Add “cleo” as a new person/));
  await screen.findByText("Added another cleo.");
  expect(people.size).toBe(5);
});

test("upgrades met to handshake, but never the other way", async () => {
  await start();
  type("ben");
  fireEvent.click(await option(/^BenLinked as met/));
  await screen.findByText("Changed from met to handshake with Ada");
  expect(linkBetween("ada", "ben")?.kind).toBe("handshake");

  pick("Met");
  type("ben");
  fireEvent.click(await option(/^BenAlready linked: handshake/));
  await screen.findByText(/already linked \(handshake\)\. Nothing changed/);
  expect(linkBetween("ada", "ben")?.kind).toBe("handshake");
  expect(requests.filter((one) => one.startsWith("PUT"))).toHaveLength(1);
});

test("notices a handshake that another window added a moment ago", async () => {
  await start();
  pick("Met");
  type("cleo");
  const cleo = await option(/^Cleo/);
  links.push({ ends: ["cleo", "ada"], kind: "handshake" });
  fireEvent.click(cleo);
  await screen.findByText(/Nothing changed/);
  expect(linkBetween("ada", "cleo")?.kind).toBe("handshake");
});

test("lets the next name be typed while one is saved, and adds it when Enter was pressed", async () => {
  await start();
  const release = hold("POST", "/api/people");
  type("Dan");
  key("Enter");
  await screen.findByText("Saving “Dan”…");
  type("Eve");
  key("Enter");
  expect(screen.getByRole<HTMLButtonElement>("button", { name: "Done" }).disabled).toBe(true);
  release();
  await screen.findByText("Eve is added.");
  expect(linkBetween("ada", "dan")).toBeDefined();
  expect(linkBetween("ada", "eve")).toBeDefined();
  expect(people.size).toBe(5);
});

test("adds a name only once when it is typed twice quickly", async () => {
  await start();
  const release = hold("POST", "/api/people");
  type("Dan");
  key("Enter");
  await screen.findByText("Saving “Dan”…");
  type("Dan");
  key("Enter");
  release();
  await takeBack("Dan", /1 person matches “Dan”/);
  expect(people.size).toBe(4);
});

test("keeps both names when saving fails while the next one is typed", async () => {
  await start();
  const release = hold("POST", "/api/people", async () => new Response(null, { status: 500 }));
  type("Dan");
  key("Enter");
  await screen.findByText("Saving “Dan”…");
  type("Eve");
  release();
  await screen.findByText(/“Dan” is not added yet\. It is not clear/);
  expect(people.size).toBe(3);

  before = () => undefined;
  press("Go back to Dan");
  expect(field().value).toBe("Dan");
  screen.getByText(/“Eve” is not added yet/);
  key("Enter");
  await screen.findByText("Dan is added.");
  press("Go back to Eve");
  expect(field().value).toBe("Eve");
  key("Enter");
  await screen.findByText("Eve is added.");
});

test("does not add a second copy when only the answer to a save was lost", async () => {
  await start();
  before = async (request) => {
    if (request.method !== "POST") return undefined;
    await work(request);
    throw new TypeError("connection lost");
  };
  type("Dan");
  key("Enter");
  await takeBack("Dan", /It is not clear whether “Dan” was saved/);
  before = () => undefined;
  key("Enter", { ctrlKey: true });
  await takeBack("Dan", /1 person matches “Dan”/);
  expect(people.size).toBe(4);
});

test("a failed search is never taken for nobody found", async () => {
  await start();
  before = async (request) => (request.url.includes("/api/people?") ? new Response(null, { status: 500 }) : undefined);
  type("Dan");
  key("Enter");
  await takeBack("Dan", /Could not check whether “Dan” is in the graph already/);
  expect(people.size).toBe(3);
});

test("keeps the name and says why when the server refuses it", async () => {
  await start();
  before = async (request) =>
    request.method === "POST"
      ? Response.json({ errors: { name: ["A name needs at least one letter or digit."] } }, { status: 400 })
      : undefined;
  type("!");
  key("Enter");
  await takeBack("!", /A name needs at least one letter or digit\./);
});

test("does not call a person unsaved when only the graph could not be read again", async () => {
  await start();
  before = async (request) => (request.url.includes("/api/graph") ? new Response(null, { status: 500 }) : undefined);
  await add("Dan");
  await screen.findByText(/The graph could not be loaded/);
  expect(field().value).toBe("");
});

test("asks for somebody else when the person at the top was deleted in another window", async () => {
  render(<App />);
  fireEvent.click(await screen.findByRole("button", { name: "Star of Cleo" }));
  fireEvent.click(await screen.findByRole("button", { name: "Add people linked to Cleo" }));
  people.delete("cleo");
  type("Dan");
  key("Enter");
  await screen.findByText(/is not in the graph any more/);
  expect(people.has("dan")).toBe(false);
  fireEvent.change(screen.getByLabelText("Who do you want to add people to?"), { target: { value: "ben" } });
  fireEvent.click(await screen.findByRole("button", { name: /^Ben/ }));
  await takeBack("Dan", /not saved yet/);
  key("Enter");
  await screen.findByText("Dan is added.");
  expect(linkBetween("ben", "dan")).toBeDefined();
});

test("continues from somebody just added, but asks first when a name is not added yet", async () => {
  await start();
  await add("Dan");
  type("Eve");
  press("Add people linked to Dan");
  screen.getByText(/Leave without it/);
  press("Keep typing");
  expect(field().value).toBe("Eve");
  key("Enter");
  await screen.findByText("Eve is added.");
  expect(linkBetween("ada", "eve")).toBeDefined();

  press("Add people linked to Dan");
  await add("Finn");
  expect(linkBetween("dan", "finn")).toBeDefined();
  screen.getByRole("heading", { name: "Added now (3)" });

  type("Gus");
  press("Done");
  press("Discard it");
  within(await screen.findByRole("region", { name: "Selected person" })).getByText("Dan");
  expect(people.has("gus")).toBe(false);
});

test("comes back from Edit with the text and the new name, and drops who was deleted", async () => {
  await start();
  await add("Dan");
  type("Ev");
  press("Edit Dan");
  await screen.findByRole("heading", { name: "Edit Dan" });
  fireEvent.change(screen.getByRole("textbox", { name: "Name" }), { target: { value: "Daniel" } });
  press("Save");
  await screen.findByText("Saved");
  press("Close");
  expect(field().value).toBe("Ev");

  press("Edit Daniel");
  await screen.findByRole("heading", { name: "Edit Daniel" });
  press("Delete this person");
  press("Delete");
  await waitFor(() => expect(screen.queryByText("Daniel")).toBeNull());
  expect(field().value).toBe("Ev");
});

test("refuses several lines and names that are too long, instead of changing them", async () => {
  await start();
  const paste = (text: string) => fireEvent.paste(field(), { clipboardData: { getData: () => text } });
  expect(paste("Dan\nEve")).toBe(false);
  screen.getByText(/Add one name at a time/);
  expect(paste("Dan\n")).toBe(true);
  type("x".repeat(101));
  screen.getByText(/up to 100 characters/);
  expect(field().value).toBe("");
});

test("warns before the tab is closed with a name that is not added", async () => {
  await start();
  const close = () => window.dispatchEvent(new Event("beforeunload", { cancelable: true }));
  expect(close()).toBe(true);
  type("Dan");
  expect(close()).toBe(false);
  type("");
  expect(close()).toBe(true);
});

test("adds every name when several are entered during a slow save", async () => {
  await start();
  const release = hold("POST", "/api/people");
  for (const name of ["Dan", "Eve", "Finn"]) {
    type(name);
    key("Enter");
    expect(field().value).toBe("");
  }
  screen.getByText("Next: “Eve”, “Finn”");
  type("Gu");
  release();
  await screen.findByText("Finn is added.");
  expect(["dan", "eve", "finn"].every((id) => linkBetween("ada", id))).toBe(true);
  expect(field().value).toBe("Gu");
  expect(people.size).toBe(6);
});

test("links names entered quickly to the first person of an empty graph", async () => {
  people.clear();
  links = [];
  render(<App />);
  fireEvent.click(await screen.findByRole("button", { name: "Add the first person" }));
  const release = hold("POST", "/api/people");
  type("Dan");
  key("Enter");
  await screen.findByText("Saving “Dan”…");
  type("Eve");
  key("Enter");
  // It cannot be linked to anybody before Dan is there, and must not become the first person itself.
  screen.getByText(/“Dan” comes first/);
  expect(field().value).toBe("Eve");
  release();
  await screen.findByText("Dan is added.");
  key("Enter");
  type("Finn");
  key("Enter");
  await screen.findByText("Finn is added.");
  expect(links.map(({ ends }) => ends[1])).toEqual(["dan", "dan"]);
});

test("a name that waits needs its own choice, whatever is highlighted for the next one", async () => {
  await start();
  const release = hold("POST", "/api/people");
  type("Dan");
  key("Enter");
  type("cleo");
  key("Enter");
  type("ben");
  await option(/^Ben/);
  key("ArrowDown");
  release();
  await screen.findByText(/“cleo” is not added yet\. 1 person matches/);
  expect(links).toHaveLength(2);
  expect(linkBetween("ada", "ben")?.kind).toBe("met");
});

test("does not link the highlighted person when Enter is pressed in the description", async () => {
  await start();
  type("cleo");
  await option(/^Cleo/);
  key("ArrowDown");
  const description = screen.getByLabelText<HTMLInputElement>(/^Description/);
  fireEvent.keyDown(description, { key: "Enter" });
  screen.getByText(/^1 person matches/);
  fireEvent.change(description, { target: { value: "from work" } });
  fireEvent.keyDown(description, { key: "Enter" });
  expect(description.value).toBe("from work");
  expect(links).toHaveLength(1);

  fireEvent.click(await option(/^Cleo/));
  await screen.findByText(/^Cleo is linked\. The description was not used/);
});

test("keeps the next name when the first person turns out to be saved already", async () => {
  people.clear();
  links = [];
  render(<App />);
  fireEvent.click(await screen.findByRole("button", { name: "Add the first person" }));
  before = async (request) => {
    if (request.method !== "POST") return undefined;
    await work(request);
    throw new TypeError("connection lost");
  };
  type("Dan");
  key("Enter");
  type("Eve");
  await screen.findByText(/“Dan” is not added yet/);
  before = () => undefined;
  key("Enter");
  screen.getByText(/“Dan” comes first/);
  press("Go back to Dan");
  fireEvent.change(screen.getByLabelText(/^Description/), { target: { value: "me" } });
  fireEvent.click(await option(/^Dan/));
  screen.getByText(/Now add the people they know\. The description was not used/);
  press("Go back to Eve");
  expect(field().value).toBe("Eve");
  // The graph shows them too.
  await screen.findByText("Main person");
  key("Enter");
  await screen.findByText("Eve is added.");
  expect(linkBetween("dan", "eve")).toBeDefined();
});

test("looks for matches again after a save, before a name can be added on purpose", async () => {
  people.set("daniel", { name: "Daniel", description: null });
  await start();
  type("Dan");
  await option(/^Daniel/);
  const release = hold("POST", "/api/people");
  key("Enter", { ctrlKey: true });
  type("Dan");
  await option(/^Daniel/);
  release();
  await screen.findByText("Dan is added.");
  key("Enter", { ctrlKey: true });
  await takeBack("Dan", /2 people match/);
  await waitFor(() => expect(screen.getAllByRole("option")).toHaveLength(3));
  expect(people.size).toBe(5);
});

test("keeps the kind chosen for the next person when the last one needs a choice", async () => {
  await start();
  const release = hold("GET", "/api/people");
  type("cleo");
  key("Enter");
  pick("Met");
  release();
  await takeBack("cleo", /1 person matches/);
  expect(screen.getByRole<HTMLInputElement>("radio", { name: "Handshake" }).checked).toBe(true);
  fireEvent.click(await option(/^Cleo/));
  await screen.findByText("Cleo is linked.");
  expect(linkBetween("ada", "cleo")?.kind).toBe("handshake");
  expect(screen.getByRole<HTMLInputElement>("radio", { name: "Met" }).checked).toBe(true);
});

test("explains a refused list also while another name is saved", async () => {
  await start();
  const release = hold("POST", "/api/people");
  type("Dan");
  key("Enter");
  await screen.findByText("Saving “Dan”…");
  fireEvent.paste(field(), { clipboardData: { getData: () => "Eve\nFinn" } });
  screen.getByText(/Add one name at a time/);
  release();
  await screen.findByText("Dan is added.");
  screen.getByText(/Add one name at a time/);
});

test("never shows matches for a text that has changed since", async () => {
  await start();
  const release = hold("GET", "/api/people");
  type("cleo");
  await waitFor(() => expect(requests.at(-1)).toBe("GET /api/people"));
  type("Dan");
  release();
  await new Promise((done) => setTimeout(done, 300));
  expect(screen.queryByRole("option")).toBeNull();
});

test("follows the person at the top when they are merged into somebody else, and keeps the text", async () => {
  await start();
  await add("Adela");
  press("Add people linked to Adela");
  await add("Dan");
  type("Eve");
  press("Edit Adela");
  await screen.findByRole("heading", { name: "Edit Adela" });
  press("Merge with another entry");
  fireEvent.change(await screen.findByRole("searchbox"), { target: { value: "cleo" } });
  fireEvent.click(await screen.findByRole("button", { name: /^Cleo/ }));
  fireEvent.click(await screen.findByRole("button", { name: "Keep the other one instead" }));
  await waitFor(() => expect(screen.getByRole<HTMLButtonElement>("button", { name: "Merge" }).disabled).toBe(false));
  press("Merge");
  await screen.findByRole("heading", { name: "Edit Cleo" });
  press("Close");
  expect(field().value).toBe("Eve");
  key("Enter");
  await screen.findByText("Eve is added.");
  expect(linkBetween("cleo", "eve")).toBeDefined();
});

test("comes back from the evidence of a link with the text", async () => {
  await start();
  await add("Dan");
  type("Ev");
  press("Edit Dan");
  await screen.findByRole("heading", { name: "Edit Dan" });
  press("Evidence for the link with Ada");
  await screen.findByRole("heading", { name: "Dan and Ada" });
  press("Close");
  await screen.findByRole("heading", { name: "Edit Dan" });
  press("Close");
  expect(field().value).toBe("Ev");
});

test("goes on with the waiting names when one needs a choice, and keeps what the owner should know", async () => {
  await start();
  const release = hold("POST", "/api/people");
  type("Dan");
  key("Enter");
  type("cleo");
  await option(/^Cleo/);
  fireEvent.change(screen.getByLabelText(/^Description/), { target: { value: "from work" } });
  fireEvent.click(await option(/^Cleo/));
  for (const name of ["ben", "Eve"]) {
    type(name);
    key("Enter");
  }
  type("Fi");
  release();
  await screen.findByText("Eve is added.");
  screen.getByText(/^Cleo is linked\. The description was not used/);
  screen.getByText(/“ben” is not added yet/);
  expect(["dan", "cleo", "eve"].every((id) => linkBetween("ada", id))).toBe(true);
  press("Discard ben");
  expect(screen.queryByText(/is not added yet/)).toBeNull();
  expect(field().value).toBe("Fi");
});

test("checks again before adding on purpose while another name is on its way", async () => {
  people.set("daniel", { name: "Daniel", description: null });
  await start();
  const release = hold("POST", "/api/people");
  type("Dan");
  await option(/^Daniel/);
  key("Enter", { ctrlKey: true });
  type("Dan");
  await option(/^Daniel/);
  key("Enter", { ctrlKey: true });
  release();
  await takeBack("Dan", /2 people match “Dan”/);
  expect(people.size).toBe(5);
});

test("does not make the next name the first person after looking at the one that failed", async () => {
  people.clear();
  links = [];
  render(<App />);
  fireEvent.click(await screen.findByRole("button", { name: "Add the first person" }));
  before = async (request) => (request.method === "POST" ? new Response(null, { status: 500 }) : undefined);
  type("Dan");
  key("Enter");
  type("Eve");
  await screen.findByText(/“Dan” is not added yet/);
  before = () => undefined;
  press("Go back to Dan");
  fireEvent.change(screen.getByLabelText(/^Description/), { target: { value: "me" } });
  press("Go back to Eve");
  key("Enter");
  screen.getByText(/“Dan” comes first/);
  expect(people.size).toBe(0);
});

test("can be left when the person at the top is gone and other names wait", async () => {
  await start();
  press("Star of Cleo");
  press("Done");
  press("Star of Cleo");
  fireEvent.click(await screen.findByRole("button", { name: "Add people linked to Cleo" }));
  const release = hold("POST", "/api/people");
  for (const name of ["Dan", "Eve"]) {
    type(name);
    key("Enter");
  }
  await screen.findByText("Saving “Dan”…");
  people.delete("cleo");
  release();
  await screen.findByText(/will be linked to the person you choose: “Eve”, “Dan”/);
  press("Done");
  press("Discard it");
  await screen.findByRole("region", { name: "Main person" });
  expect(people.size).toBe(2);
});

test("pressing Enter or clicking twice by accident does not bring back or discard another name", async () => {
  await start();
  for (const name of ["ben", "cleo"]) {
    type(name);
    key("Enter");
    await screen.findByText((text) => text.startsWith(`“${name}” is not added yet`));
  }
  key("Enter");
  fireEvent.click(screen.getByRole("button", { name: "Add" }), { detail: 2 });
  screen.getByText("Press ↑ to go back to “ben”.");
  expect(field().value).toBe("");

  const twice = (name: string) => {
    const button = screen.getByRole("button", { name });
    // Refused by the page, so the browser keeps the focus where it is.
    expect(fireEvent.mouseDown(button, { detail: 1 })).toBe(true);
    expect(fireEvent.mouseDown(button, { detail: 2 })).toBe(false);
    fireEvent.click(button, { detail: 2 });
  };
  twice("Discard cleo");
  twice("Go back to cleo");
  expect(field().value).toBe("");
  screen.getByText(/“ben” is not added yet/);
  screen.getByText(/“cleo” is not added yet/);

  // The box can also appear under the second click of a double click that began in a field.
  fireEvent.mouseDown(field(), { detail: 1 });
  fireEvent.click(screen.getByRole("button", { name: "Discard cleo" }), { detail: 2 });
  screen.getByText(/“cleo” is not added yet/);

  // When the last one goes, the fields move up, under the second click.
  press("Discard cleo");
  fireEvent.mouseDown(screen.getByRole("button", { name: "Discard ben" }), { detail: 1 });
  press("Discard ben");
  const description = screen.getByLabelText(/^Description/);
  expect(fireEvent.mouseDown(description, { detail: 2 })).toBe(false);
  // A double click that begins in a field still selects a word there.
  expect(fireEvent.mouseDown(description, { detail: 1 })).toBe(true);
  expect(fireEvent.mouseDown(description, { detail: 2 })).toBe(true);
});
