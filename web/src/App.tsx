import { useEffect, useState } from "react";
import { listPeople, type PeoplePage } from "./api/client";

const PAGE_SIZE = 50;
const number = new Intl.NumberFormat("en");

type State = { kind: "loading" } | { kind: "failed" } | { kind: "ready"; page: PeoplePage };

export function App() {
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

  return (
    <main>
      <h1>Handshakes</h1>
      {state.kind === "loading" && <p>Loading people…</p>}
      {state.kind === "failed" && (
        <div role="alert">
          <p>The people could not be loaded. Check that the app is still running, then try again.</p>
          <button onClick={() => setAttempt(attempt + 1)}>Try again</button>
        </div>
      )}
      {state.kind === "ready" && <People page={state.page} offset={offset} onMove={setOffset} />}
    </main>
  );
}

function People({ page, offset, onMove }: { page: PeoplePage; offset: number; onMove: (offset: number) => void }) {
  if (page.total === 0) {
    return <p>There is nobody in this graph yet.</p>;
  }

  return (
    <>
      <p>
        {number.format(offset + 1)} to {number.format(offset + page.people.length)} of {number.format(page.total)} people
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
              <td>{person.name}</td>
              <td>{person.linkCount}</td>
            </tr>
          ))}
        </tbody>
      </table>
      <nav aria-label="Pages">
        <button disabled={offset === 0} onClick={() => onMove(Math.max(0, offset - PAGE_SIZE))}>
          Previous
        </button>
        <button disabled={offset + PAGE_SIZE >= page.total} onClick={() => onMove(offset + PAGE_SIZE)}>
          Next
        </button>
      </nav>
    </>
  );
}
