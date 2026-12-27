import { useEffect, useState } from "react";
import { listPeople, type GraphPerson, type PeoplePage } from "../api/client";
import { number } from "../format";

const PAGE_SIZE = 50;

type State = { kind: "loading" } | { kind: "failed" } | { kind: "ready"; page: PeoplePage };

/** Everyone, page by page, so that people who are not drawn can be chosen too. */
export function PeopleList({ onSelect }: { onSelect: (person: GraphPerson) => void }) {
  const [offset, setOffset] = useState(0);
  const [attempt, setAttempt] = useState(0);
  const [state, setState] = useState<State>({ kind: "loading" });

  useEffect(() => {
    const abort = new AbortController();
    listPeople(offset, PAGE_SIZE, abort.signal).then(
      (page) => {
        if (!abort.signal.aborted) setState({ kind: "ready", page });
      },
      () => {
        if (!abort.signal.aborted) setState({ kind: "failed" });
      },
    );
    return () => abort.abort();
  }, [offset, attempt]);

  if (state.kind === "loading") {
    return <p>Loading people…</p>;
  }
  if (state.kind === "failed") {
    return (
      <div role="alert">
        <p>The people could not be loaded. Check that the app is still running, then try again.</p>
        <button onClick={() => setAttempt(attempt + 1)}>Try again</button>
      </div>
    );
  }

  const { page } = state;
  return (
    <>
      <p>
        {number(offset + 1)} to {number(offset + page.people.length)} of {number(page.total)} people
      </p>
      <table>
        <thead>
          <tr>
            <th scope="col">Name</th>
            <th scope="col">Links</th>
          </tr>
        </thead>
        <tbody>
          {page.people.map((person) => (
            <tr key={person.id}>
              <td>
                <button className="name" onClick={() => onSelect({ id: person.id, name: person.name })}>
                  {person.name}
                </button>
              </td>
              <td>{person.linkCount}</td>
            </tr>
          ))}
        </tbody>
      </table>
      <nav aria-label="Pages">
        <button disabled={offset === 0} onClick={() => setOffset(Math.max(0, offset - PAGE_SIZE))}>
          Previous
        </button>
        <button disabled={offset + PAGE_SIZE >= page.total} onClick={() => setOffset(offset + PAGE_SIZE)}>
          Next
        </button>
      </nav>
    </>
  );
}
