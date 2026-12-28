import { useId, useState } from "react";
import type { Named, PeoplePage } from "../api/client";
import { number } from "../format";
import { usePeopleSearch } from "./usePeopleSearch";

const PAGE_SIZE = 10;

interface Props {
  label: string;
  onSelect: (person: Named) => void;
}

/** Finds people by part of their name, and shows the results page by page. */
export function PersonSearch({ label, onSelect }: Props) {
  const input = useId();
  const [name, setName] = useState("");
  const [offset, setOffset] = useState(0);
  const [round, setRound] = useState(0);
  const { result, retry } = usePeopleSearch({ name, offset, limit: PAGE_SIZE, round });

  const search = (text: string) => {
    setName(text);
    setOffset(0);
    // Until the new results are there, Enter must not choose somebody from the old ones.
    setRound(round + 1);
  };
  const select = (person: Named) => {
    search("");
    onSelect({ id: person.id, name: person.name });
  };

  return (
    <form
      role="search"
      onSubmit={(event) => {
        event.preventDefault();
        const first = result?.page?.people[0];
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
      {result && !result.page && (
        <div role="alert">
          <p>The search did not work. Check that the app is still running, then try again.</p>
          <button type="button" onClick={retry}>
            Try again
          </button>
        </div>
      )}
      {result?.page && <Results page={result.page} offset={result.offset} onSelect={select} onMove={setOffset} />}
    </form>
  );
}

interface ResultsProps {
  page: PeoplePage;
  offset: number;
  onSelect: (person: Named) => void;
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
