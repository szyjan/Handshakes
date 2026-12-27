import type { GraphPerson, PathToTarget } from "./api/client";

/** The shortest known path in words. */
export function PathDetails({ main, path }: { main: GraphPerson; path: PathToTarget }) {
  if (path.links.length === 0) {
    return (
      <p>
        No path is known between {main.name} and {path.target.name}.
      </p>
    );
  }
  return (
    <>
      <p>Shortest known path: {path.links.length === 1 ? "1 link" : `${path.links.length} links`}</p>
      <ol className="path">
        {path.people.map((person, i) => {
          const link = path.links[i - 1];
          return (
            <li key={person.id}>
              {person.name} {link && <small className={link.kind}>{link.kind === "handshake" ? "handshake" : "met"}</small>}
            </li>
          );
        })}
      </ol>
      {path.othersExist && <p className="quiet">Other paths of the same length exist.</p>}
    </>
  );
}
