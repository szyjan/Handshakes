import type { LinkKind, PeoplePage } from "../api/client";

export type Kind = LinkKind | "none";
export type Match = PeoplePage["people"][number];

/** What is typed for one person. */
export interface Draft {
  name: string;
  about: string;
  kind: Kind;
}

/** A name on its way to being saved. */
export interface Item {
  draft: Draft;
  /** Without one, it is a new person if nobody matches. */
  choice?: Match | "new";
  /** Whether somebody with exactly this name was among the matches. */
  hasNamesake?: boolean;
}

interface Aside {
  id: number;
  draft: Draft;
  /** Whether it was sent before. Reading or changing it does not undo that. */
  tried: boolean;
  /** Why it was not saved. Missing when it was never tried. */
  problem?: string;
}

/**
 * Typing goes on while names are checked and saved. Every name is in exactly one place: the fields, the queue, or
 * aside. So it cannot get lost: it only leaves when it is dealt with or the owner discards it.
 */
export interface Entry {
  /** What the fields show. */
  draft: Draft;
  /** Whether the fields show a name that came back. Its kind of link says nothing about the next person. */
  cameBack: boolean;
  /** Whether that name was sent before. */
  tried: boolean;
  /** The kind of link for the next person. */
  kind: Kind;
  /** A new number whenever the matches for the name in the field have to be looked up again. */
  round: number;
  /** The place in the list of matches, or -1. */
  highlighted: number;
  /** Being checked and saved now. Only one at a time, so that a check sees everybody added before. */
  sent?: Item;
  /** They follow in this order. */
  waiting: Item[];
  /**
   * Failed, needs a choice, or made room in the fields for another one. The queue goes on without them. They come back
   * only when the owner asks, because the next name may be half typed by then.
   */
  aside: Aside[];
  /** For the next one that goes aside. */
  asideId: number;
  /** What happened to the names that were sent: the last one, and earlier ones that the owner should not miss. */
  outcomes: Outcome[];
  /** An answer to the last thing the owner did in the fields. */
  message?: string;
  problem?: string;
}

export interface Outcome {
  text: string;
  /** Not to be replaced by what happens to the next name in the queue. */
  keep?: boolean;
}

export type EntryAction =
  | { do: "type"; change: Partial<Draft> }
  | { do: "highlight"; place: number }
  | { do: "say"; message: string }
  /** People may have changed, so the matches may be out of date. */
  | { do: "recheck" }
  /** Puts what is in the fields in the queue. The round says which matches the owner saw. */
  | { do: "enter"; round: number; choice?: Match | "new"; hasNamesake?: boolean }
  /** Takes the first one from the queue. */
  | { do: "send" }
  /** The name that was sent is dealt with, also when nothing had to change. */
  | { do: "finished"; outcome: Outcome }
  /** What is in the fields is dealt with without sending it. */
  | { do: "settled"; outcome: Outcome }
  | { do: "failed"; problem: string }
  /** Puts one that is aside back in the fields. What was there goes aside. */
  | { do: "takeBack"; id: number }
  | { do: "discardAside"; id: number }
  | { do: "discardAll" };

const empty = (kind: Kind): Draft => ({ name: "", about: "", kind });

const isEmpty = ({ name, about }: Draft) => name.trim() === "" && about.trim() === "";

export const newEntry: Entry = {
  draft: empty("handshake"),
  cameBack: false,
  tried: false,
  kind: "handshake",
  round: 0,
  highlighted: -1,
  waiting: [],
  aside: [],
  asideId: 0,
  outcomes: [],
};

export const isBusy = ({ sent, waiting }: Entry) => sent !== undefined || waiting.length > 0;

/** Whether something typed would be lost by leaving. */
export const hasUnsaved = (entry: Entry) => isBusy(entry) || entry.aside.length > 0 || !isEmpty(entry.draft);

const recheck = (entry: Entry): Entry => ({ ...entry, round: entry.round + 1, highlighted: -1 });

const clearFields = (entry: Entry): Entry =>
  recheck({
    ...entry,
    draft: empty(entry.kind),
    cameBack: false,
    tried: false,
    message: undefined,
    problem: undefined,
  });

const setAside = (entry: Entry, one: Omit<Aside, "id">): Entry => ({
  ...entry,
  aside: [...entry.aside, { ...one, id: entry.asideId }],
  asideId: entry.asideId + 1,
});

const withoutAside = (entry: Entry, id: number): Entry => ({
  ...entry,
  aside: entry.aside.filter((one) => one.id !== id),
});

export function entryReducer(entry: Entry, action: EntryAction): Entry {
  switch (action.do) {
    case "type": {
      const draft = { ...entry.draft, ...action.change };
      if (entry.cameBack && isEmpty(draft)) return clearFields(entry);
      const changed = {
        ...entry,
        draft,
        kind: entry.cameBack ? entry.kind : draft.kind,
        highlighted: -1,
        message: undefined,
        problem: undefined,
      };
      return action.change.name === undefined ? changed : recheck(changed);
    }
    case "highlight":
      return { ...entry, highlighted: action.place };
    case "say":
      return { ...entry, message: action.message, problem: undefined };
    case "recheck":
      return recheck(entry);
    case "enter": {
      const { choice, hasNamesake, round } = action;
      const busy = isBusy(entry);
      // "New" was chosen without seeing everybody who is there now, so then it is checked again.
      const outdated = busy || round !== entry.round;
      const item: Item = { draft: entry.draft, choice: outdated && choice === "new" ? undefined : choice, hasNamesake };
      return { ...clearFields(entry), waiting: [...entry.waiting, item], outcomes: busy ? entry.outcomes : [] };
    }
    case "send":
      return { ...entry, sent: entry.waiting[0], waiting: entry.waiting.slice(1) };
    case "finished":
      // The matches on the screen were found before this name was saved.
      return {
        ...recheck(entry),
        sent: undefined,
        outcomes: [...entry.outcomes.filter(({ keep }) => keep), action.outcome],
      };
    case "settled":
      return { ...clearFields(entry), outcomes: [action.outcome] };
    case "failed":
      if (!entry.sent) return entry;
      return setAside(
        { ...recheck(entry), sent: undefined },
        { draft: entry.sent.draft, tried: true, problem: action.problem },
      );
    case "takeBack": {
      const back = entry.aside.find((one) => one.id === action.id);
      if (!back) return entry;
      const { draft, tried, problem } = entry;
      const rest = withoutAside(entry, back.id);
      return recheck({
        ...(isEmpty(draft) ? rest : setAside(rest, { draft, tried, problem })),
        draft: back.draft,
        tried: back.tried,
        problem: back.problem,
        cameBack: true,
        message: undefined,
      });
    }
    case "discardAside":
      return { ...recheck(withoutAside(entry, action.id)), message: undefined };
    case "discardAll":
      return { ...newEntry, round: entry.round + 1, draft: empty(entry.kind), kind: entry.kind };
  }
}
