import { expect, test } from "vitest";
import { entryReducer, hasUnsaved, newEntry, type Entry, type EntryAction, type Kind } from "./entry";

const run = (actions: EntryAction[], from = newEntry) => actions.reduce(entryReducer, from);
const type = (name: string): EntryAction => ({ do: "type", change: { name } });
const pick = (kind: Kind): EntryAction => ({ do: "type", change: { kind } });
const enter: EntryAction = { do: "enter", round: -1 };
const send: EntryAction = { do: "send" };
const failed: EntryAction = { do: "failed", problem: "No." };
const finished: EntryAction = { do: "finished", outcome: { text: "Done." } };
const back = (id: number): EntryAction => ({ do: "takeBack", id });

/** Every name that is still somewhere, in the order of the alphabet. */
const names = ({ draft, sent, waiting, aside }: Entry) =>
  [draft, sent?.draft, ...waiting.map((item) => item.draft), ...aside.map((one) => one.draft)]
    .flatMap((one) => (one?.name ? [one.name] : []))
    .sort();

test("a second failure after going back loses nobody", () => {
  const entry = run([
    type("Dan"),
    enter,
    send,
    type("Finn"),
    enter,
    type("Eve"),
    failed,
    back(0),
    send,
    failed,
    back(1),
  ]);
  expect(names(entry)).toEqual(["Dan", "Eve", "Finn"]);
  expect(entry.draft.name).toBe("Eve");
});

test("a name that fails never lands in the fields by itself, where the next one may be typed already", () => {
  const entry = run([type("Dan"), enter, send, failed]);
  expect(entry.draft.name).toBe("");
  expect(entry.aside).toMatchObject([{ draft: { name: "Dan" }, tried: true }]);
});

test("a name stays tried when it is looked at or changed", () => {
  const change: EntryAction = { do: "type", change: { about: "me" } };
  const entry = run([
    type("Dan"),
    enter,
    send,
    type("Eve"),
    failed,
    back(0),
    change,
    { do: "say", message: "Hm." },
    back(1),
  ]);
  expect(entry.draft.name).toBe("Eve");
  expect(entry.tried).toBe(false);
  expect(entry.aside).toMatchObject([{ draft: { name: "Dan" }, tried: true }]);
});

test("adding on purpose counts only for the matches that were on the screen", () => {
  const typed = run([type("Dan")]);
  const asNew = (round: number): EntryAction => ({ do: "enter", round, choice: "new" });
  expect(run([asNew(typed.round)], typed).waiting[0]?.choice).toBe("new");
  expect(run([{ do: "recheck" }, asNew(typed.round)], typed).waiting[0]?.choice).toBeUndefined();
});

test("no order of events loses or repeats a name that was not finished or discarded", () => {
  // Made-up random numbers that are the same in every run.
  let seed = 7;
  const random = (below: number) => {
    seed = (seed * 48271) % 2147483647;
    return seed % below;
  };
  for (let round = 0; round < 300; round++) {
    let entry = newEntry;
    let expected: string[] = [];
    for (let step = 0; step < 40; step++) {
      const name = `n${round}-${step}`;
      const options: [boolean, EntryAction, (() => void)?][] = [
        [entry.draft.name === "", type(name), () => expected.push(name)],
        [entry.draft.name !== "", enter],
        [!entry.sent && entry.waiting.length > 0, send],
        [Boolean(entry.sent), failed],
        [Boolean(entry.sent), finished, () => (expected = expected.filter((one) => one !== entry.sent!.draft.name))],
        [entry.aside.length > 0, { do: "takeBack", id: entry.aside[random(entry.aside.length || 1)]?.id ?? -1 }],
        [true, { do: "recheck" }],
        [true, { do: "say", message: "Hm." }],
        [entry.draft.name !== "", { do: "type", change: { about: `about ${step}` } }],
        [true, pick(random(2) ? "met" : "handshake")],
      ];
      const possible = options.filter(([allowed]) => allowed);
      const [, action, before] = possible[random(possible.length)]!;
      before?.();
      entry = entryReducer(entry, action);
      expect(names(entry)).toEqual([...expected].sort());
      expect(hasUnsaved(entry)).toBe(expected.length > 0);
    }
  }
});

test("a name that came back keeps its own kind, and the next person gets the kind chosen last", () => {
  const entry = run([type("Dan"), enter, send, pick("met"), failed, back(0)]);
  expect(entry.draft).toMatchObject({ name: "Dan", kind: "handshake" });
  // Also when the name is erased instead of saved.
  expect(run([type("")], entry).draft.kind).toBe("met");
  expect(run([enter], entry).draft.kind).toBe("met");
});

test("matches are looked up again whenever people may have changed", () => {
  const typed = run([type("Dan"), enter, send, type("Dan"), { do: "highlight", place: 1 }]);
  for (const action of [failed, finished, { do: "recheck" } as const]) {
    const entry = entryReducer(typed, action);
    expect(entry.round).toBeGreaterThan(typed.round);
    expect(entry.highlighted).toBe(-1);
  }
  const aside = run([failed], typed);
  expect(run([{ do: "discardAside", id: 0 }], aside).round).toBeGreaterThan(aside.round);
});
