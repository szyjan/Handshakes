import { useEffect, useState } from "react";
import { getGraph, type GraphAround, type Named } from "./api/client";
import { Backups } from "./Backups";
import { LinkEvidence } from "./evidence/LinkEvidence";
import { number } from "./format";
import { GraphCanvas } from "./graph/GraphCanvas";
import { DISTANT, ring, UNCHARTED } from "./graph/layout";
import { useMainPersonId } from "./mainPerson";
import { PathDetails } from "./PathDetails";
import { EditPerson } from "./people/EditPerson";
import { MergePeople } from "./people/MergePeople";
import { Photo } from "./people/Photo";
import { PersonSearch } from "./people/PersonSearch";
import { QuickAdd, type Added, type Anchor } from "./people/QuickAdd";

/** What the side panel shows instead of the graph's details. */
type Panel =
  | { kind: "edit"; id: string }
  | { kind: "merge"; person: Named }
  | { kind: "backups" }
  /** With the person whose links were being edited, to go back to them. */
  | { kind: "evidence"; one: Named; other: Named; editing?: string };

/** Adding people one after another. It waits, with everything typed, while another panel is open. */
interface Adding {
  anchor: Anchor;
  added: Added[];
}

/** Set in the browser when paths should light up all at once. */
const PATH_AT_ONCE = "handshakes.pathAtOnce";

export function App() {
  const { id: mainPersonId, choose, confirm, forget } = useMainPersonId();
  const [handshakesOnly, setHandshakesOnly] = useState(false);
  const [showUncharted, setShowUncharted] = useState(false);
  /** A new number asks for the graph again. */
  const [attempt, setAttempt] = useState(0);
  const [panel, setPanel] = useState<Panel>();
  const [adding, setAdding] = useState<Adding>();
  const [graph, setGraph] = useState<GraphAround>();
  const [failed, setFailed] = useState(false);
  const [selected, setSelected] = useState<Named>();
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

  const makeMain = (person: Named) => {
    choose(person.id);
    setSelected(undefined);
  };

  const refresh = () => setAttempt((last) => last + 1);

  const startAdding = (anchor: Anchor) => setAdding({ anchor, added: [] });

  /** Keeps the names in the list of added people right after one of them was changed, merged or deleted. */
  const updateAdding = (id: string, now: Named | undefined) =>
    setAdding(
      (last) =>
        last && {
          anchor: typeof last.anchor === "object" && last.anchor.id === id ? (now ?? "gone") : last.anchor,
          added: last.added.flatMap((one) => (one.person.id !== id ? [one] : now ? [{ ...one, person: now }] : [])),
        },
    );

  // The name and photo in the graph are the newest ones.
  const shown =
    graph?.path && graph.path.target.id === selected?.id
      ? graph.path.target
      : selected && { ...selected, photoId: null };

  return (
    <div className="app">
      <aside>
        <h1>Handshakes</h1>
        {!graph && !failed && <p>Loading the graph…</p>}
        {failed && (
          <div role="alert">
            <p>The graph could not be loaded. Check that the app is still running, then try again.</p>
            <button onClick={refresh}>Try again</button>
          </div>
        )}
        {adding && (
          <QuickAdd
            hidden={panel !== undefined}
            anchor={adding.anchor}
            isMain={typeof adding.anchor === "object" && adding.anchor.id === graph?.main?.id}
            added={adding.added}
            handshakesOnly={handshakesOnly}
            onAnchor={(anchor) => {
              setAdding((last) => last && { ...last, anchor });
              refresh();
            }}
            onAdded={(one) => {
              setAdding((last) => last && { ...last, added: [one, ...last.added] });
              // Someone selected is always drawn, even on a crowded orbit or without any link.
              if (one.person.id !== graph?.main?.id) setSelected(one.person);
              refresh();
            }}
            onEdit={(person) => setPanel({ kind: "edit", id: person.id })}
            onClose={() => {
              const { anchor } = adding;
              setSelected(typeof anchor === "object" && anchor.id !== graph?.main?.id ? anchor : undefined);
              setAdding(undefined);
            }}
          />
        )}
        {panel?.kind === "edit" && (
          <EditPerson
            key={panel.id}
            id={panel.id}
            onChanged={(person) => {
              // The graph can be clicked while editing. Whoever was edited is selected again, so that they are drawn.
              if (person.id !== graph?.main?.id) setSelected(person);
              updateAdding(person.id, person);
              refresh();
            }}
            onDeleted={() => {
              updateAdding(panel.id, undefined);
              setPanel(undefined);
              refresh();
            }}
            onOpenLink={(one, other) => setPanel({ kind: "evidence", one, other, editing: one.id })}
            onMerge={(person) => setPanel({ kind: "merge", person })}
            onClose={() => setPanel(undefined)}
          />
        )}
        {panel?.kind === "merge" && (
          <MergePeople
            person={panel.person}
            onMerged={(kept, removedId) => {
              // Otherwise the server would choose another main person, because the old one does not exist any more.
              if (removedId === graph?.main?.id) makeMain(kept);
              else if (kept.id !== graph?.main?.id) setSelected(kept);
              updateAdding(removedId, kept);
              updateAdding(kept.id, kept);
              setPanel({ kind: "edit", id: kept.id });
              refresh();
            }}
            onClose={() => setPanel({ kind: "edit", id: panel.person.id })}
          />
        )}
        {panel?.kind === "evidence" && (
          <LinkEvidence
            key={`${panel.one.id} ${panel.other.id}`}
            one={panel.one}
            other={panel.other}
            onClose={() => setPanel(panel.editing ? { kind: "edit", id: panel.editing } : undefined)}
          />
        )}
        {panel?.kind === "backups" && <Backups onRestored={refresh} onClose={() => setPanel(undefined)} />}
        {!panel && !adding && graph && !graph.main && (
          <>
            <p>There is nobody in this graph yet.</p>
            <div className="buttons">
              <button onClick={() => startAdding("first")}>Add the first person</button>
              <button onClick={() => setPanel({ kind: "backups" })}>Backups</button>
            </div>
          </>
        )}
        {!panel && !adding && graph?.main && (
          <>
            <PersonSearch label="Search for a person" onSelect={setSelected} />
            <div className="buttons">
              <button onClick={() => setPanel({ kind: "backups" })}>Backups</button>
            </div>
            <section aria-label="Main person">
              <h2>Main person</h2>
              <p className="person">{graph.main.name}</p>
              <Photo person={graph.main} />
              <div className="buttons">
                <button
                  aria-label={`Add people linked to ${graph.main.name}`}
                  onClick={() => startAdding({ id: graph.main!.id, name: graph.main!.name })}
                >
                  Add people
                </button>
                <button
                  aria-label={`Edit ${graph.main.name}`}
                  onClick={() => setPanel({ kind: "edit", id: graph.main!.id })}
                >
                  Edit
                </button>
              </div>
            </section>
            {selected && shown && selected.id !== graph.main.id && (
              <section aria-label="Selected person">
                <h2>Selected person</h2>
                <p className="person">{shown.name}</p>
                <Photo person={shown} />
                {graph.path?.target.id === selected.id && (
                  <PathDetails
                    main={graph.main}
                    path={graph.path}
                    onOpenLink={(one, other) => setPanel({ kind: "evidence", one, other })}
                  />
                )}
                <div className="buttons">
                  <button
                    aria-label={`Add people linked to ${shown.name}`}
                    onClick={() => startAdding({ id: selected.id, name: shown.name })}
                  >
                    Add people
                  </button>
                  <button onClick={() => makeMain(selected)}>Make main person</button>
                  <button aria-label={`Edit ${shown.name}`} onClick={() => setPanel({ kind: "edit", id: selected.id })}>
                    Edit
                  </button>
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
