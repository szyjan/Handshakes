import { useEffect, useState } from "react";
import { getGraph, type GraphAround, type GraphPerson } from "./api/client";
import { number } from "./format";
import { GraphCanvas } from "./graph/GraphCanvas";
import { DISTANT, ring, UNCHARTED } from "./graph/layout";
import { useMainPersonId } from "./mainPerson";
import { PathDetails } from "./PathDetails";
import { PersonSearch } from "./people/PersonSearch";

/** Set in the browser when paths should light up all at once. */
const PATH_AT_ONCE = "handshakes.pathAtOnce";

export function App() {
  const { id: mainPersonId, choose, confirm, forget } = useMainPersonId();
  const [handshakesOnly, setHandshakesOnly] = useState(false);
  const [showUncharted, setShowUncharted] = useState(false);
  const [attempt, setAttempt] = useState(0);
  const [graph, setGraph] = useState<GraphAround>();
  const [failed, setFailed] = useState(false);
  const [selected, setSelected] = useState<GraphPerson>();
  const [gradually, setGradually] = useState(() => window.localStorage.getItem(PATH_AT_ONCE) === null);
  const targetPersonId = selected?.id;

  useEffect(() => {
    const abort = new AbortController();
    getGraph({ mainPersonId, targetPersonId, handshakesOnly, showUncharted }, abort.signal).then(
      (answer) => {
        if (abort.signal.aborted) return;
        if (answer === "unknown") {
          forget();
          return;
        }
        setGraph(answer);
        // Someone who is not in the graph any more, or who is the main person, has no path to show.
        if (!answer.path || answer.path.target.id === answer.main?.id) setSelected(undefined);
        setFailed(false);
        if (answer.main) confirm(answer.main.id);
      },
      () => {
        if (!abort.signal.aborted) setFailed(true);
      },
    );
    return () => abort.abort();
  }, [mainPersonId, targetPersonId, handshakesOnly, showUncharted, attempt, confirm, forget]);

  const makeMain = (person: GraphPerson) => {
    choose(person.id);
    setSelected(undefined);
  };

  return (
    <div className="app">
      <aside>
        <h1>Handshakes</h1>
        {!graph && !failed && <p>Loading the graph…</p>}
        {failed && (
          <div role="alert">
            <p>The graph could not be loaded. Check that the app is still running, then try again.</p>
            <button onClick={() => setAttempt(attempt + 1)}>Try again</button>
          </div>
        )}
        {graph && !graph.main && <p>There is nobody in this graph yet.</p>}
        {graph?.main && (
          <>
            <PersonSearch onSelect={setSelected} />
            <section aria-label="Main person">
              <h2>Main person</h2>
              <p className="person">{graph.main.name}</p>
            </section>
            {selected && selected.id !== graph.main.id && (
              <section aria-label="Selected person">
                <h2>Selected person</h2>
                <p className="person">{selected.name}</p>
                {graph.path?.target.id === selected.id && <PathDetails main={graph.main} path={graph.path} />}
                <div className="buttons">
                  <button onClick={() => makeMain(selected)}>Make main person</button>
                  <button onClick={() => setSelected(undefined)}>Clear</button>
                </div>
              </section>
            )}
            <section>
              <label>
                <input
                  type="checkbox"
                  checked={handshakesOnly}
                  onChange={(event) => setHandshakesOnly(event.target.checked)}
                />
                Handshakes only
              </label>
              <label>
                <input
                  type="checkbox"
                  checked={showUncharted}
                  onChange={(event) => setShowUncharted(event.target.checked)}
                />
                Show uncharted people
              </label>
              <label>
                <input
                  type="checkbox"
                  checked={gradually}
                  onChange={(event) => {
                    setGradually(event.target.checked);
                    if (event.target.checked) window.localStorage.removeItem(PATH_AT_ONCE);
                    else window.localStorage.setItem(PATH_AT_ONCE, "true");
                  }}
                />
                Light up paths gradually
              </label>
              <p className="legend">
                <span className="handshake">Handshake</span>
                {!handshakesOnly && <span className="met">Met</span>}
              </p>
            </section>
            <Orbits graph={graph} />
          </>
        )}
      </aside>
      {graph?.main && <GraphCanvas graph={graph} gradually={gradually} onSelect={setSelected} />}
    </div>
  );
}

function Orbits({ graph }: { graph: GraphAround }) {
  const rows = [
    ...graph.orbits.map(({ distance, total, people }) => ({
      place: distance,
      name: distance === DISTANT ? "Distant orbit, 7+" : `Orbit ${distance}`,
      total,
      shown: people.length,
    })),
    {
      place: UNCHARTED,
      name: "Uncharted",
      total: graph.uncharted.total,
      shown: graph.uncharted.people.length,
    },
  ];
  return (
    <table>
      <thead>
        <tr>
          <th scope="col">Orbit</th>
          <th scope="col">People</th>
        </tr>
      </thead>
      <tbody>
        {rows.map(({ place, name, total, shown }) => (
          <tr key={place}>
            <th scope="row">
              <span className="dot" style={{ background: ring(place).color }} />
              {name}
            </th>
            <td>
              {shown === total
                ? number(total)
                : shown === 0
                  ? `${number(total)}, hidden`
                  : `showing ${number(shown)} of ${number(total)}`}
            </td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}
