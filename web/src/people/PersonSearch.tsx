import { useEffect, useId, useState } from "react";
import { findPeople, type GraphPerson, type PeoplePage } from "../api/client";
import { number } from "../format";

const PAGE_SIZE = 10;
const TYPING_PAUSE_MS = 200;

type State = { kind: "waiting" } | { kind: "failed" } | { kind: "ready"; page: PeoplePage; offset: number };

interface Props {
  label: string;
  onSelect: (person: GraphPerson) => void;
}

/** Finds people by part of their name, and shows the results page by page. */
export function PersonSearch({ label, onSelect }: Props) {
  const input = useId();
  const [name, setName] = useState("");
  const [offset, setOffset] = useState(0);
  const [attempt, setAttempt] = useState(0);
  const [state, setState] = useState<State>({ kind: "waiting" });
  const searching = name.trim() !== "";

  useEffect(() => {
    if (!searching) {
      return;
    }
    const abort = new AbortController();
    const timer = window.setTimeout(() => {
      findPeople(name, offset, PAGE_SIZE, abort.signal).then(
        (page) => {
          if (!abort.signal.aborted) setState({ kind: "ready", page, offset });
        },
        () => {
          if (!abort.signal.aborted) setState({ kind: "failed" });
        },
      );
    }, TYPING_PAUSE_MS);
    return () => {
      window.clearTimeout(timer);
      abort.abort();
    };
  }, [searching, name, offset, attempt]);

  const search = (text: string) => {
    setName(text);
    setOffset(0);
    // Until the new results are there, Enter must not choose somebody from the old ones.
    setState({ kind: "waiting" });
  };
  const select = (person: GraphPerson) => {
    search("");
    onSelect({ id: person.id, name: person.name });
  };

  return (
    <form
      role="search"
      onSubmit={(event) => {
        event.preventDefault();
        const first = state.kind === "ready" ? state.page.people[0] : undefined;
        if (first) select(first);
      }}
    >
      <label htmlFor={input}>{label}</label>
      <input
        id={input}
        type="search"
        autoComplete="off"
        maxLength={100}
        value={name}
        onChange={(event) => search(event.target.value)}
      />
      {searching && state.kind === "failed" && (
        <div role="alert">
          <p>The search did not work. Check that the app is still running, then try again.</p>
          <button type="button" onClick={() => setAttempt(attempt + 1)}>
            Try again
          </button>
        </div>
      )}
      {searching && state.kind === "ready" && (
        <Results page={state.page} offset={state.offset} onSelect={select} onMove={setOffset} />
      )}
    </form>
  );
}

interface ResultsProps {
  page: PeoplePage;
  offset: number;
  onSelect: (person: GraphPerson) => void;
  onMove: (offset: number) => void;
}

function Results({ page, offset, onSelect, onMove }: ResultsProps) {
  if (page.total === 0) {
    return <p role="status">Nobody found.</p>;
  }
  return (
    <>
      <p role="status">
        {number(offset + 1)} to {number(offset + page.people.length)} of {number(page.total)} people
      </p>
      <ul className="results">
        {page.people.map((person) => (
          <li key={person.id}>
            <button type="button" onClick={() => onSelect(person)}>
              <span>{person.name}</span>{" "}
              <small>
                {person.description && `${person.description}, `}
                {person.linkCount === 1 ? "1 link" : `${number(person.linkCount)} links`}
              </small>
            </button>
          </li>
        ))}
      </ul>
      {page.total > PAGE_SIZE && (
        <nav aria-label="Pages">
          <button type="button" disabled={offset === 0} onClick={() => onMove(Math.max(0, offset - PAGE_SIZE))}>
            Previous
          </button>
          <button type="button" disabled={offset + PAGE_SIZE >= page.total} onClick={() => onMove(offset + PAGE_SIZE)}>
            Next
          </button>
        </nav>
      )}
    </>
  );
}
