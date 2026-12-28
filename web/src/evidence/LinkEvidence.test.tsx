import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import type { EvidenceFacts, EvidenceItem, EvidenceType } from "../api/client";
import { LinkEvidence } from "./LinkEvidence";

const shrink = vi.hoisted(() => vi.fn());
vi.mock("../picture", async (original) => ({ ...(await original<object>()), shrink }));

let evidence: EvidenceItem[];
let sent: { method: string; path: string; body: unknown }[];
let refusal: Response | undefined;
let preview: object | undefined;

const all = (facts: Partial<EvidenceFacts>): EvidenceFacts => ({
  text: null,
  quotedPerson: null,
  eventDate: null,
  url: null,
  title: null,
  siteName: null,
  summary: null,
  ...facts,
});
const item = (type: EvidenceType, facts: Partial<EvidenceFacts>, pictureId: string | null = null): EvidenceItem => ({
  id: type,
  type,
  facts: all(facts),
  pictureId,
  addedAt: "2026-12-27T15:33:00Z",
});

beforeEach(() => {
  evidence = [];
  sent = [];
  refusal = preview = undefined;
  shrink.mockReset().mockResolvedValue("c21hbGw=");
  vi.stubGlobal("fetch", async (request: Request) => {
    const path = new URL(request.url).pathname;
    if (request.method === "GET") return Response.json({ kind: "handshake", evidence });
    sent.push({ method: request.method, path, body: request.method === "DELETE" ? undefined : await request.json() });
    if (path === "/api/article-preview") {
      return preview ? Response.json(preview) : Response.json({ errors: { url: ["No preview."] } }, { status: 400 });
    }
    return refusal ?? new Response(null, { status: 204 });
  });
});

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

const show = () =>
  render(<LinkEvidence one={{ id: "ada", name: "Ada" }} other={{ id: "ben", name: "Ben" }} onClose={() => {}} />);
const press = async (name: string) => fireEvent.click(await screen.findByRole("button", { name }));
const type = (label: string, value: string) => fireEvent.change(screen.getByLabelText(label), { target: { value } });
const pick = (label: string) =>
  fireEvent.change(screen.getByLabelText(label), { target: { files: [new File(["x"], "x.png")] } });

test("shows every type of evidence", async () => {
  evidence = [
    item("photo", { text: "At a party", eventDate: "2016-02" }, "p1"),
    item("quote", { text: "We met.", quotedPerson: "Jan" }),
    item("article", { url: "https://example.com/a", title: "A title", siteName: "The Paper", summary: "Short" }),
    item("note", { text: "Two\nlines" }),
  ];
  show();
  await screen.findByText("They shook hands, documented");
  screen.getByText("Photo, 2016-02");
  expect(screen.getByAltText("At a party").getAttribute("src")).toBe("/api/pictures/p1");
  const link = screen.getByRole("link", { name: "A title" });
  expect(link.getAttribute("href")).toBe("https://example.com/a");
  expect(link.getAttribute("rel")).toBe("noreferrer");
  screen.getByText("Jan");
});

test("adds a quote with only what belongs to a quote", async () => {
  show();
  await press("Add evidence");
  type("Type", "article");
  type("Title (optional)", "Not for a quote");
  type("Type", "quote");
  type("Quote", "We met.");
  type("Date of the event (optional)", "2015");
  await press("Add");
  await waitFor(() => expect(screen.queryByRole("form")).toBeNull());
  expect(sent).toEqual([
    {
      method: "POST",
      path: "/api/people/ada/links/ben/evidence",
      body: { type: "quote", facts: all({ text: "We met.", eventDate: "2015" }), picture: null },
    },
  ]);
});

test("needs a picture for a photo, and keeps what was typed after a refusal", async () => {
  show();
  await press("Add evidence");
  type("Type", "photo");
  const add = () => screen.getByRole<HTMLButtonElement>("button", { name: "Add" });
  expect(add().disabled).toBe(true);
  type("Caption (optional)", "At a party");
  pick("Photo");
  await screen.findByAltText("Chosen picture");
  refusal = Response.json({ errors: { eventDate: ["Not a date."] } }, { status: 400 });
  await waitFor(() => expect(add().disabled).toBe(false));
  await press("Add");
  await screen.findByText("Not a date.");
  expect(screen.getByLabelText<HTMLTextAreaElement>("Caption (optional)").value).toBe("At a party");
  expect(sent[0]!.body).toMatchObject({ type: "photo", picture: "c21hbGw=" });
});

test("makes a picture small for the type it is saved with", async () => {
  show();
  await press("Add evidence");
  type("Type", "article");
  let finish: (small: string) => void = () => {};
  shrink.mockReturnValueOnce(new Promise<string>((resolve) => (finish = resolve)));
  pick("Picture (optional)");
  const locked = () => screen.getByLabelText<HTMLSelectElement>("Type").disabled;
  await waitFor(() => expect(shrink).toHaveBeenLastCalledWith(expect.anything(), 800));
  expect(locked()).toBe(true);
  finish("c21hbGw=");
  await screen.findByAltText("Chosen picture");
  await waitFor(() => expect(locked()).toBe(false));
  type("Type", "photo");
  screen.getByText("Choose the picture again for this type.");
  expect(screen.queryByAltText("Chosen picture")).toBeNull();
  pick("Photo");
  await screen.findByAltText("Chosen picture");
  expect(shrink).toHaveBeenLastCalledWith(expect.anything(), 1600);
  expect(screen.queryByText("Choose the picture again for this type.")).toBeNull();
});

test("fills in a preview, which can be changed before saving", async () => {
  preview = { title: "Found", siteName: "The Paper", summary: null, picture: "eA==" };
  show();
  await press("Add evidence");
  type("Type", "article");
  type("Web address", "https://example.com/a");
  await press("Get preview");
  await screen.findByDisplayValue("Found");
  await screen.findByAltText("Chosen picture");
  type("Title (optional)", "Better");
  await waitFor(() => expect(screen.getByRole<HTMLButtonElement>("button", { name: "Add" }).disabled).toBe(false));
  await press("Add");
  await waitFor(() => expect(sent).toHaveLength(2));
  expect(sent[1]!.body).toEqual({
    type: "article",
    facts: all({ url: "https://example.com/a", title: "Better", siteName: "The Paper" }),
    picture: "c21hbGw=",
  });
});

test("saves an article without a preview", async () => {
  show();
  await press("Add evidence");
  type("Type", "article");
  type("Web address", "https://example.com/a");
  await press("Get preview");
  await screen.findByText("No preview.");
  await press("Add");
  await waitFor(() => expect(sent).toHaveLength(2));
  expect(sent[1]!.body).toEqual({ type: "article", facts: all({ url: "https://example.com/a" }), picture: null });
});

test("changes an item, and removes one after a question", async () => {
  evidence = [item("article", { url: "https://example.com/a" }, "p1"), item("note", { text: "x" })];
  show();
  await press("Change this article");
  type("Date of the event (optional)", "2015");
  await press("Save");
  await waitFor(() => expect(sent).toHaveLength(1));
  expect(sent[0]).toEqual({
    method: "PUT",
    path: "/api/evidence/article",
    body: { facts: all({ url: "https://example.com/a", eventDate: "2015" }), keepPicture: true, picture: null },
  });
  await press("Remove this note");
  expect(sent).toHaveLength(1);
  await press("Remove");
  await waitFor(() => expect(sent[1]).toMatchObject({ method: "DELETE", path: "/api/evidence/note" }));
});
