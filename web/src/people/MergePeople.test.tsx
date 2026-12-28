import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import type { MergePreview } from "../api/client";
import { App } from "../App";

vi.mock("../graph/GraphCanvas", () => ({ GraphCanvas: () => null }));

const NAMES: Record<string, string> = { ada: "Ada", adela: "Adela", ben: "Ben" };
let gone: string[];
let extra: Partial<MergePreview>;
let sent: { path: string; body: unknown }[];
let refusal: Response | undefined;
let asked: (string | null)[];

const person = (id: string) => ({ id, name: NAMES[id]!, photoId: null });

async function answer(request: Request): Promise<Response> {
  const { pathname, searchParams } = new URL(request.url);
  if (pathname === "/api/graph") {
    const main = searchParams.get("mainPersonId") ?? "ben";
    const target = searchParams.get("targetPersonId");
    asked.push(main);
    if (gone.includes(main)) return new Response(null, { status: 404 });
    return Response.json({
      main: person(main),
      orbits: [],
      links: [],
      uncharted: { total: 0, people: [] },
      path:
        target && !gone.includes(target) ? { target: person(target), people: [], links: [], othersExist: false } : null,
    });
  }
  const [, , , id, part, otherId] = pathname.split("/");
  if (id === undefined) {
    const found = Object.keys(NAMES).filter((one) => one.startsWith(searchParams.get("name")!));
    return Response.json({
      total: found.length,
      people: found.map((one) => ({ ...person(one), description: null, linkCount: 0 })),
    });
  }
  if (part !== "merge") return Response.json({ ...person(id), description: null, links: [] });
  if (request.method === "GET") {
    const side = (one: string) => ({ ...person(one), description: `About ${NAMES[one]}`, links: 3 });
    return Response.json({
      kept: side(id),
      removed: side(otherId!),
      movedLinks: 2,
      shared: [],
      between: null,
      version: `${id} ${otherId}`,
      ...extra,
    });
  }
  sent.push({ path: pathname, body: await request.json() });
  if (refusal) return refusal;
  gone.push(otherId!);
  return Response.json(person(id));
}

beforeEach(() => {
  gone = [];
  sent = [];
  asked = [];
  extra = {};
  refusal = undefined;
  window.localStorage.clear();
  window.history.replaceState(null, "", "/?main=ada");
  vi.stubGlobal("fetch", answer);
});

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

const press = async (name: string) => fireEvent.click(await screen.findByRole("button", { name }));
const field = (label: string) => screen.getByLabelText<HTMLInputElement>(label);

async function choose(name: string) {
  render(<App />);
  await press("Edit Ada");
  await press("Merge with another entry");
  fireEvent.change(screen.getByLabelText("Who is the same person?"), { target: { value: name } });
}

test("shows what will change and merges after that", async () => {
  extra = {
    kept: { ...person("ada"), description: null, photoId: "p1", links: 1 },
    removed: { ...person("adela"), description: "Baker", photoId: "p2", links: 3 },
    movedLinks: 1,
    shared: [{ id: "ben", name: "Ben", keptKind: "met", removedKind: "handshake", kind: "handshake" }],
    between: {
      kind: "met",
      evidence: [
        {
          id: "e1",
          type: "note",
          facts: {
            text: "A lost note",
            quotedPerson: null,
            eventDate: null,
            url: null,
            title: null,
            siteName: null,
            summary: null,
          },
          pictureId: null,
          addedAt: "2026-12-27T15:33:00Z",
        },
      ],
    },
  };
  await choose("adela");
  await press("Adela 0 links");

  within(await screen.findByRole("group", { name: "This entry stays" })).getByText("Ada");
  within(screen.getByRole("group", { name: "This entry goes away" })).getByText("Baker");
  screen.getByText("1 link of the other entry moves to the one that stays.");
  screen.getByText("The photo of the entry that goes away is deleted.");
  screen.getByText(/^1 person is linked to both/);
  screen.getByText("Ben: handshake (the other link is “met”)");
  screen.getByText(/That link is deleted, with 1 piece of evidence\./);
  within(screen.getByRole("group", { name: "Evidence that is deleted" })).getByText("A lost note");
  expect(sent).toEqual([]);

  // The entry that stays has no description, so it gets the other one, like the photo.
  expect(field("Description (optional)").value).toBe("Baker");
  expect(screen.queryByText(/is not kept/)).toBeNull();
  await press("Merge");
  await screen.findByRole("heading", { name: "Edit Ada" });
  expect(sent).toEqual([
    { path: "/api/people/ada/merge/adela", body: { name: "Ada", description: "Baker", version: "ada adela" } },
  ]);
});

test("can keep the other one, who then becomes the main person", async () => {
  await choose("adela");
  await press("Adela 0 links");
  await screen.findByRole("group", { name: "This entry stays" });
  fireEvent.change(field("Name"), { target: { value: "Something typed" } });
  await press("Keep the other one instead");
  await waitFor(() => expect(field("Name").value).toBe("Adela"));
  expect(field("Description (optional)").value).toBe("About Adela");

  screen.getByText("The description of the entry that goes away is not kept: “About Ada”");
  fireEvent.change(field("Description (optional)"), { target: { value: "About Adela, About Ada" } });
  expect(screen.queryByText(/is not kept/)).toBeNull();

  await press("Merge");
  await screen.findByRole("heading", { name: "Edit Adela" });
  expect(sent[0]!.path).toBe("/api/people/adela/merge/ada");
  await waitFor(() => expect(asked.at(-1)).toBe("adela"));
  expect(window.location.search).toBe("?main=adela");
  expect(asked).not.toContain("ben");
});

test("does not offer to merge somebody with themselves", async () => {
  await choose("ada");
  await press("Ada 0 links");
  screen.getByText("That is the same entry. Choose the other one.");
  expect(screen.queryByRole("button", { name: "Merge" })).toBeNull();
});

test("a refused merge says why, and the preview can be read again", async () => {
  refusal = Response.json({ errors: { version: ["Look at the preview again."] } }, { status: 400 });
  await choose("adela");
  await press("Adela 0 links");
  await screen.findByRole("group", { name: "This entry stays" });
  fireEvent.change(field("Description (optional)"), { target: { value: "Typed" } });
  await press("Merge");
  await screen.findByText("Look at the preview again.");
  extra = { version: "newer", kept: { ...person("ada"), name: "Ada Newer", description: "Newer", links: 3 } };
  refusal = undefined;
  await press("Look at the preview again");
  await waitFor(() => expect(screen.queryByRole("alert")).toBeNull());
  await press("Merge");
  await screen.findByRole("heading", { name: "Edit Ada" });
  // What was typed stays, and the rest follows the new preview.
  expect(sent.map(({ body }) => body)).toEqual([
    { name: "Ada", description: "Typed", version: "ada adela" },
    { name: "Ada Newer", description: "Typed", version: "newer" },
  ]);
});
