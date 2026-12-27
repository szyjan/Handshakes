import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import type { BackupList } from "./api/client";
import { Backups } from "./Backups";

const FILE = "handshakes-20261227-163300-manual.zip";
let requests: string[];
let sent: string | undefined;
let list: BackupList;
let refusal: Response | undefined;

beforeEach(() => {
  requests = [];
  refusal = undefined;
  list = {
    folder: "D:\\data\\backups",
    people: 3,
    links: 1,
    backups: [
      {
        fileName: FILE,
        bytes: 2 * 1024 * 1024,
        added: true,
        createdAt: "2026-12-27T15:33:00Z",
        reason: "manual",
        people: 1200,
        links: 5000,
      },
      { fileName: "broken.zip", bytes: 5, added: false, createdAt: null, reason: null, people: null, links: null },
    ],
  };
  vi.stubGlobal("fetch", async (request: Request) => {
    const { pathname } = new URL(request.url);
    if (request.method === "GET") return Response.json(list);
    requests.push(pathname);
    if (refusal) return refusal;
    if (request.method === "DELETE") return new Response(null, { status: 204 });
    if (pathname.endsWith("/restore")) return new Response(null, { status: 204 });
    if (pathname.endsWith("/upload")) sent = `${request.headers.get("Content-Type")}: ${await request.text()}`;
    return Response.json(list.backups[0]);
  });
});

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

const press = async (name: string) => fireEvent.click(await screen.findByRole("button", { name }));
const show = (onRestored = () => {}) => render(<Backups onRestored={onRestored} onClose={() => {}} />);

test("lists backups, with one that cannot be read", async () => {
  show();
  await screen.findByText("1,200 people and 5,000 links, 2 MB, made by hand, added from elsewhere");
  screen.getByText("broken.zip");
  expect(screen.getAllByRole("button", { name: /^Restore/ })).toHaveLength(1);
  expect(screen.getByRole("link", { name: `Download ${FILE}` }).getAttribute("href")).toBe(`/api/backups/${FILE}`);
});

test("asks before restoring, and says what will change", async () => {
  const onRestored = vi.fn();
  show(onRestored);
  await press(`Restore ${FILE}`);
  screen.getByText(
    /goes back to 1,200 people and 5,000 links\. It has 3 people and 1 link now, and backs those up first/,
  );
  await press("Cancel");
  expect(requests).toEqual([]);

  await press(`Restore ${FILE}`);
  await press("Restore");
  await screen.findByText(/^Restored the backup of/);
  expect(requests).toEqual([`/api/backups/${FILE}/restore`]);
  expect(onRestored).toHaveBeenCalledOnce();
});

test("deletes all backups made before a merge, after one question", async () => {
  const before = (fileName: string, added = false) =>
    ({ ...list.backups[0]!, fileName, added, reason: "beforeMerge" }) as const;
  list.backups.push(before("one.zip"), before("two.zip"), before("elsewhere.zip", true));
  show();
  await press("Delete all 2 made before a merge");
  screen.getByText(/^Delete the 2 backups made before a merge \(4 MB\)\? You can then no longer undo those merges/);
  await press("Keep");
  expect(requests).toEqual([]);

  await press("Delete all 2 made before a merge");
  await press("Delete");
  await screen.findByText("2 backups deleted.");
  expect(requests).toEqual(["/api/backups/one.zip", "/api/backups/two.zip"]);
});

test("says why a backup is refused", async () => {
  const onRestored = vi.fn();
  refusal = Response.json({ detail: "The file may be damaged." }, { status: 400 });
  show(onRestored);
  await press(`Restore ${FILE}`);
  await press("Restore");
  await screen.findByText("The file may be damaged.");
  expect(onRestored).not.toHaveBeenCalled();
});

test("makes a backup, and adds a file from elsewhere", async () => {
  show();
  await press("Back up now");
  await screen.findByText("Backup made.");
  fireEvent.change(screen.getByLabelText("Add a backup file from elsewhere"), {
    // The file of the test browser cannot be sent by the fetch of Node.js, but this can.
    target: { files: ["zip content"] },
  });
  await screen.findByText(/^Added the backup of/);
  expect(requests).toEqual(["/api/backups", "/api/backups/upload"]);
  expect(sent).toBe("application/zip: zip content");
});

test("deletes a backup only after a question", async () => {
  show();
  await press(`Delete ${FILE}`);
  await press("Keep");
  expect(requests).toEqual([]);
  await press("Delete broken.zip");
  screen.getByText("Delete the backup broken.zip? You cannot undo this.");
  await press("Delete");
  await screen.findByText("Backup deleted.");
  expect(requests).toEqual(["/api/backups/broken.zip"]);
});
