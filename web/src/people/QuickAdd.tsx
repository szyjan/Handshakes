import {
  useEffect,
  useEffectEvent,
  useId,
  useReducer,
  useRef,
  useState,
  type KeyboardEvent,
  type MouseEvent,
} from "react";
import {
  addPerson,
  findLinkKind,
  findPeople,
  getPerson,
  Gone,
  Refused,
  saveLink,
  type LinkKind,
  type Named,
} from "../api/client";
import { amountOf, number } from "../format";
import {
  entryReducer,
  hasUnsaved,
  isBusy,
  newEntry,
  type Draft,
  type Item,
  type Kind,
  type Match,
  type Outcome,
} from "./entry";
import { PersonSearch } from "./PersonSearch";
import { usePeopleSearch } from "./usePeopleSearch";

const MATCHES_SHOWN = 6;
/** The longest text that the search accepts. */
const MAX_NAME_LENGTH = 100;
/** The same as on the server. */
const MAX_ABOUT_LENGTH = 300;

const KINDS = [
  ["handshake", "Handshake"],
  ["met", "Met"],
  ["none", "No link yet"],
] as const satisfies readonly (readonly [Kind, string])[];

/**
 * Who the new people are linked to. "first" while the graph is empty: then the first person gets no link, and the next
 * ones are linked to them. "gone" when that person was deleted, so that nobody is linked to the wrong one.
 */
export type Anchor = Named | "first" | "gone";

/** Somebody who was added or linked, and what happened. */
export interface Added {
  person: Named;
  what: string;
}

interface Props {
  /** While another panel is open. Everything typed is kept. */
  hidden: boolean;
  anchor: Anchor;
  isMain: boolean;
  /** Newest first. */
  added: Added[];
  handshakesOnly: boolean;
  onAnchor: (anchor: Anchor) => void;
  onAdded: (added: Added) => void;
  onEdit: (person: Named) => void;
  onClose: () => void;
}

const same = (one: string, two: string) =>
  one.trim().localeCompare(two.trim(), undefined, { sensitivity: "accent" }) === 0;

const nameOf = ({ name }: Draft) => name.trim() || "a description without a name";

const notUsed = (about: string) =>
  about.trim() === "" ? "" : " The description was not used. You can add it with Edit.";

const peopleMatch = (count: number) => amountOf(count, "person matches", "people match");

/** Adds people one after another, all linked to the same person. */
export function QuickAdd({ hidden, anchor, isMain, added, handshakesOnly, onAnchor, onAdded, onEdit, onClose }: Props) {
  const ids = useId();
  const field = useRef<HTMLInputElement>(null);
  const asideBox = useRef<HTMLDivElement>(null);
  const clickBeganAside = useRef(false);
  const [entry, dispatch] = useReducer(entryReducer, newEntry);
  /** What to do once the owner agrees to lose what is typed. */
  const [leaving, setLeaving] = useState<{ go: () => void }>();
  /** How people are linked to the anchor already, as far as we know. Only a hint, checked again before saving. */
  const [known, setKnown] = useState<{ id: string; kinds: Map<string, LinkKind> }>();
  const { draft, sent, waiting, aside, highlighted } = entry;
  const busy = isBusy(entry);
  /** While a name is on its way, leaving would lose it. Without an anchor the queue stands still. */
  const locked = anchor === "gone" ? sent !== undefined : busy;
  const { result, retry } = usePeopleSearch({ name: draft.name, offset: 0, limit: MATCHES_SHOWN, round: entry.round });
  const matches = result?.page?.people ?? [];
  const total = result?.page?.total ?? 0;
  const text = draft.name.trim();
  /** The matches, and after them "Add as a new person". */
  const options: (Match | "new")[] = matches.length > 0 ? [...matches, "new"] : [];
  const anchorId = typeof anchor === "object" ? anchor.id : undefined;
  const unsaved = hasUnsaved(entry);

  useEffect(() => {
    if (hidden) return;
    field.current?.focus();
    // Somebody may have been added, renamed or merged in the other panel.
    dispatch({ do: "recheck" });
  }, [hidden, anchorId]);

  useEffect(() => {
    if (hidden || anchorId === undefined) return;
    const abort = new AbortController();
    getPerson(anchorId, abort.signal).then(
      ({ links }) => {
        if (abort.signal.aborted) return;
        setKnown({ id: anchorId, kinds: new Map(links.map((link) => [link.personId, link.kind])) });
      },
      () => undefined,
    );
    return () => abort.abort();
  }, [hidden, anchorId]);

  useEffect(() => {
    if (!unsaved) return;
    const ask = (event: BeforeUnloadEvent) => event.preventDefault();
    window.addEventListener("beforeunload", ask);
    return () => window.removeEventListener("beforeunload", ask);
  }, [unsaved]);

  const say = (message: string) => dispatch({ do: "say", message });

  /** Saves one name. Returns what to tell the owner. */
  const save = async ({ draft: { name: typed, about, kind }, choice = "new", hasNamesake }: Item): Promise<Outcome> => {
    const name = typed.trim();
    const target = typeof anchor === "object" ? anchor : undefined;
    const hiddenLink =
      kind === "met" && handshakesOnly ? ' "Handshakes only" is on, so the graph hides this link.' : "";
    const remember = (id: string, linked: LinkKind) =>
      setKnown((last) => last && { ...last, kinds: new Map(last.kinds).set(id, linked) });

    if (choice === "new") {
      const firstLink = target && kind !== "none" ? { personId: target.id, kind } : null;
      const person = await addPerson({ name, description: about, firstLink });
      if (firstLink) remember(person.id, firstLink.kind);
      onAdded({
        person: { id: person.id, name: person.name },
        what: firstLink ? `New person, ${firstLink.kind} with ${target!.name}` : "New person, no link",
      });
      if (!target) onAnchor({ id: person.id, name: person.name });
      const hint = firstLink ? hiddenLink : "";
      return hasNamesake
        ? {
            text: `Added another ${person.name}.${about.trim() === "" ? " A description helps to tell them apart: choose Edit." : ""}${hint}`,
            keep: true,
          }
        : { text: `${person.name} is added.${hint}` };
    }

    const person = { id: choice.id, name: choice.name };
    if (!target || kind === "none")
      return { text: `${person.name} is in the graph already. Nothing changed.`, keep: true };
    const unused = notUsed(about);
    const before = await findLinkKind(target.id, person.id);
    // A handshake is never lowered to "met" here. That would be a correction, and belongs in Edit.
    if (before === kind || before === "handshake") {
      remember(person.id, before);
      return {
        text: `${person.name} and ${target.name} are already linked (${before}). Nothing changed.${unused}`,
        keep: true,
      };
    }
    await saveLink(target.id, person.id, kind);
    remember(person.id, kind);
    onAdded({
      person,
      what: before
        ? `Changed from met to handshake with ${target.name}`
        : `Was already in the graph. Linked now, ${kind} with ${target.name}`,
    });
    return { text: `${person.name} is linked.${unused}${hiddenLink}`, keep: unused !== "" };
  };

  /** Checks and saves the name that was just sent. Without a choice, the check for matches is always a fresh one. */
  const process = async (item: Item) => {
    const name = item.draft.name.trim();
    if (item.choice === undefined) {
      try {
        const page = await findPeople(name, 0, 1, new AbortController().signal);
        if (page.total > 0) {
          dispatch({ do: "failed", problem: `${peopleMatch(page.total)} “${name}”. Choose one, or add a new person.` });
          return;
        }
      } catch {
        dispatch({
          do: "failed",
          problem: `Could not check whether “${name}” is in the graph already, so nothing was saved. Check that the app is still running, then press Enter again.`,
        });
        return;
      }
    }
    try {
      dispatch({ do: "finished", outcome: await save(item) });
    } catch (error) {
      if (error instanceof Refused && anchorId !== undefined && (await isGone(anchorId))) {
        dispatch({ do: "failed", problem: "This is not saved yet." });
        onAnchor("gone");
        return;
      }
      dispatch({
        do: "failed",
        problem:
          error instanceof Refused
            ? error.message
            : `It is not clear whether “${name}” was saved. Check that the app is still running, then press Enter to look for them.`,
      });
    }
  };

  const first = sent || anchor === "gone" ? undefined : waiting[0];
  const send = useEffectEvent((item: Item) => {
    dispatch({ do: "send" });
    void process(item);
  });
  useEffect(() => {
    if (first) send(first);
  }, [first]);

  /** Everybody after the first person of a graph is linked to them, so that one has to be settled first. */
  const waitsForFirst = () => {
    const unsettled = anchor === "first" && (sent ?? waiting[0] ?? aside.find(({ tried }) => tried));
    if (unsettled) say(`“${nameOf(unsettled.draft)}” comes first. Finish that name, then press Enter again.`);
    return Boolean(unsettled);
  };

  const add = (choice?: Match | "new") =>
    dispatch({ do: "enter", round: entry.round, choice, hasNamesake: matches.some((match) => same(match.name, text)) });

  const choose = (option: Match | "new") => {
    if (waitsForFirst()) return;
    if (option === "new") return add("new");
    if (anchor === "first") {
      onAnchor({ id: option.id, name: option.name });
      return dispatch({
        do: "settled",
        outcome: {
          text: `${option.name} is in the graph already. Now add the people they know.${notUsed(draft.about)}`,
          keep: true,
        },
      });
    }
    if (option.id === anchorId) return say("A person cannot be linked to themselves.");
    if (draft.kind === "none") {
      return say(`${option.name} is in the graph already. To link them, choose “Handshake” or “Met” first.`);
    }
    add(option);
  };

  /** The one that ↑ in the empty fields brings back. */
  const oldest = text === "" && draft.about.trim() === "" ? aside[0] : undefined;

  const enter = (asNew: boolean, chosen?: Match | "new") => {
    // Enter never brings a name back by itself: pressed twice by accident, it would mix that name with the next one.
    if (oldest) return say(`Press ↑ to go back to “${nameOf(oldest.draft)}”.`);
    if (text === "") return say("Type a name first.");
    // Only when the matches are on the screen, so that nobody is added twice without seeing them.
    if (asNew && options.length > 0) return choose("new");
    if (chosen) return choose(chosen);
    if (options.length > 0) return say(`${peopleMatch(total)}. Choose with ↓ and Enter, or click.`);
    if (!waitsForFirst()) add();
  };

  const onEnter = (event: KeyboardEvent, chosen?: Match | "new") => {
    if (event.key === "Enter" && !event.nativeEvent.isComposing) {
      event.preventDefault();
      enter(event.ctrlKey, chosen);
      field.current?.focus();
    }
  };

  const onNameKey = (event: KeyboardEvent) => {
    if (event.nativeEvent.isComposing) return;
    if ((event.key === "ArrowDown" || event.key === "ArrowUp") && options.length > 0) {
      event.preventDefault();
      const last = options.length - 1;
      const place =
        event.key === "ArrowDown"
          ? highlighted < last
            ? highlighted + 1
            : 0
          : highlighted > 0
            ? highlighted - 1
            : last;
      dispatch({ do: "highlight", place });
    } else if (event.key === "ArrowUp" && oldest) {
      event.preventDefault();
      if (!event.repeat) dispatch({ do: "takeBack", id: oldest.id });
    } else if (event.key === "Escape") {
      if (highlighted >= 0) dispatch({ do: "highlight", place: -1 });
      else dispatch({ do: "type", change: { name: "" } });
    } else {
      onEnter(event, options[highlighted]);
    }
  };

  /** A text field would silently join the lines into one name. */
  const refuseLines = (event: { preventDefault: () => void }, data: DataTransfer) => {
    if (/[\r\n]/.test(data.getData("text").trim())) {
      event.preventDefault();
      say("Add one name at a time. A list with several lines does not work here.");
    }
  };

  /**
   * After one click on a name that is aside, everything below it moves. The second click of a double click would hit
   * something else, such as another name, or take the focus from the name field. The other way round, a name that goes
   * aside during a double click must not be discarded by it.
   */
  const ignoreSecondClick = (event: MouseEvent) => {
    const isAside = asideBox.current?.contains(event.target as Node) ?? false;
    if (event.type === "mousedown" && event.detail <= 1) clickBeganAside.current = isAside;
    if (event.detail > 1 && (isAside || clickBeganAside.current)) {
      event.preventDefault();
      event.stopPropagation();
    }
  };

  const leave = (go: () => void) => (unsaved ? setLeaving({ go }) : go());

  const about = (match: Match) => {
    if (match.id === anchorId) return "The person you are adding people to";
    const linked = known?.id === anchorId ? known?.kinds.get(match.id) : undefined;
    if (linked === "met" && draft.kind === "handshake") return "Linked as met. Choose to change it to handshake";
    if (linked) return `Already linked: ${linked}`;
    return [match.description, amountOf(match.linkCount, "link")].filter(Boolean).join(", ");
  };

  return (
    <section
      aria-label="Add people"
      hidden={hidden}
      onMouseDownCapture={ignoreSecondClick}
      onClickCapture={ignoreSecondClick}
    >
      {anchor === "gone" ? (
        <>
          <h2>Add people</h2>
          <p role="alert">The person you were adding people to is not in the graph any more.</p>
          {unsaved && (
            <p className="quiet">
              Names that are not saved yet are kept, and will be linked to the person you choose:{" "}
              {[...(text === "" ? [] : [draft]), ...[...waiting, ...aside].map((one) => one.draft)]
                .map((one) => `“${nameOf(one)}”`)
                .join(", ")}
            </p>
          )}
          <PersonSearch label="Who do you want to add people to?" onSelect={onAnchor} />
        </>
      ) : (
        <>
          <h2>{anchor === "first" ? "Add the first person" : "Add people linked to"}</h2>
          {anchor === "first" ? (
            <p className="quiet">Start with yourself. Everyone you add next is linked to this person.</p>
          ) : (
            <>
              <p className="person">{anchor.name}</p>
              {isMain && <p className="quiet">Main person</p>}
              <div role="radiogroup" aria-label="Kind of link" className="kinds">
                {KINDS.map(([kind, label]) => (
                  <label key={kind}>
                    <input
                      type="radio"
                      name={`${ids}kind`}
                      checked={draft.kind === kind}
                      onChange={() => dispatch({ do: "type", change: { kind } })}
                    />
                    {label}
                  </label>
                ))}
              </div>
            </>
          )}
          <div role="alert" ref={asideBox}>
            {aside.length > 0 && (
              <ul className="question aside" aria-label="Not added yet">
                {aside.map((one) => (
                  <li key={one.id}>
                    “{nameOf(one.draft)}” is not added yet. {one.problem}
                    <div className="buttons">
                      <button
                        className="small"
                        aria-label={`Go back to ${nameOf(one.draft)}`}
                        onClick={() => {
                          dispatch({ do: "takeBack", id: one.id });
                          field.current?.focus();
                        }}
                      >
                        Go back to it
                      </button>
                      <button
                        className="small"
                        aria-label={`Discard ${nameOf(one.draft)}`}
                        onClick={() => {
                          dispatch({ do: "discardAside", id: one.id });
                          field.current?.focus();
                        }}
                      >
                        Discard it
                      </button>
                    </div>
                  </li>
                ))}
              </ul>
            )}
          </div>
          <label>
            Name
            <input
              ref={field}
              type="text"
              role="combobox"
              autoComplete="off"
              aria-autocomplete="list"
              aria-expanded={options.length > 0}
              aria-controls={`${ids}matches`}
              aria-activedescendant={highlighted >= 0 ? `${ids}match${highlighted}` : undefined}
              value={draft.name}
              onChange={(event) => {
                const name = event.target.value;
                if (name.length > MAX_NAME_LENGTH) say(`A name can have up to ${MAX_NAME_LENGTH} characters here.`);
                else dispatch({ do: "type", change: { name } });
              }}
              onKeyDown={onNameKey}
              onPaste={(event) => refuseLines(event, event.clipboardData)}
              onDrop={(event) => refuseLines(event, event.dataTransfer)}
            />
          </label>
          <ul id={`${ids}matches`} role="listbox" aria-label="People with this name" className="matches">
            {options.map((option, place) => (
              <li
                key={option === "new" ? "new" : option.id}
                id={`${ids}match${place}`}
                role="option"
                aria-selected={place === highlighted}
                // The field keeps the focus, so that typing can go on.
                onMouseDown={(event) => event.preventDefault()}
                onClick={() => choose(option)}
              >
                {option === "new" ? (
                  `Add “${text}” as a new person`
                ) : (
                  <>
                    {option.name}
                    <small>{about(option)}</small>
                  </>
                )}
              </li>
            ))}
          </ul>
          {total > matches.length && (
            <p className="quiet">
              Showing {number(matches.length)} of {number(total)}. Type more of the name to see others.
            </p>
          )}
          {result && !result.page && (
            <div role="alert">
              <p>The search did not work. Check that the app is still running, then try again.</p>
              <button onClick={retry}>Try again</button>
            </div>
          )}
          <label>
            Description (optional, for a new person)
            <input
              type="text"
              autoComplete="off"
              value={draft.about}
              onChange={(event) => {
                const about = event.target.value;
                if (about.length > MAX_ABOUT_LENGTH) {
                  say(`A description can have up to ${MAX_ABOUT_LENGTH} characters.`);
                } else {
                  dispatch({ do: "type", change: { about } });
                }
              }}
              // A description is for a new person, so Enter does not choose a match here.
              onKeyDown={(event) => onEnter(event)}
            />
          </label>
          {entry.problem && <p role="alert">{entry.problem}</p>}
          <p role="status">{entry.message}</p>
          <div role="status">
            {entry.outcomes.map(({ text }, place) => (
              <p key={place}>{text}</p>
            ))}
            {sent && <p>Saving “{nameOf(sent.draft)}”…</p>}
          </div>
          {waiting.length > 0 && (
            <p className="quiet">Next: {waiting.map((item) => `“${nameOf(item.draft)}”`).join(", ")}</p>
          )}
        </>
      )}
      {leaving && (
        <div role="group" aria-label="Confirm leaving" className="question">
          <p>Something you typed is not added yet. Leave without it?</p>
          <div className="buttons">
            <button
              autoFocus
              onClick={() => {
                setLeaving(undefined);
                field.current?.focus();
              }}
            >
              Keep typing
            </button>
            <button
              disabled={locked}
              onClick={() => {
                setLeaving(undefined);
                dispatch({ do: "discardAll" });
                leaving.go();
              }}
            >
              Discard it
            </button>
          </div>
        </div>
      )}
      <div className="buttons">
        {anchor !== "gone" && (
          <button
            onClick={() => {
              enter(false, options[highlighted]);
              field.current?.focus();
            }}
          >
            Add
          </button>
        )}
        <button disabled={locked} onClick={() => leave(onClose)}>
          Done
        </button>
      </div>
      {added.length > 0 && (
        <>
          <h2>Added now ({number(added.length)})</h2>
          <ul className="added">
            {added.map(({ person, what }, place) => (
              <li key={added.length - place}>
                {person.name}
                <small>{what}</small>
                <div className="buttons">
                  <button
                    className="small"
                    aria-label={`Add people linked to ${person.name}`}
                    disabled={locked || person.id === anchorId}
                    onClick={() => leave(() => onAnchor(person))}
                  >
                    Add their people
                  </button>
                  <button
                    className="small"
                    aria-label={`Edit ${person.name}`}
                    disabled={locked}
                    onClick={() => onEdit(person)}
                  >
                    Edit
                  </button>
                </div>
              </li>
            ))}
          </ul>
        </>
      )}
    </section>
  );
}

/** Whether a person was deleted. If that is not certain, they are not. */
async function isGone(id: string) {
  try {
    await getPerson(id);
    return false;
  } catch (error) {
    return error instanceof Gone;
  }
}
