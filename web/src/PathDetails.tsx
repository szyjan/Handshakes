import type { GraphPerson, Named, PathToTarget } from "./api/client";

interface Props {
  main: GraphPerson;
  path: PathToTarget;
  /** Called with the two people of a link, to show its evidence. */
  onOpenLink: (one: Named, other: Named) => void;
}

/** The shortest known path in words. */
export function PathDetails({ main, path, onOpenLink }: Props) {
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
              {person.name}{" "}
              {link && (
                <button
                  className={`small ${link.kind}`}
                  aria-label={`Evidence for the link between ${path.people[i - 1]!.name} and ${person.name}`}
                  onClick={() => onOpenLink(path.people[i - 1]!, person)}
                >
                  {link.kind === "handshake" ? "handshake" : "met"}
                </button>
              )}
            </li>
          );
        })}
      </ol>
      {path.othersExist && <p className="quiet">Other paths of the same length exist.</p>}
    </>
  );
}
