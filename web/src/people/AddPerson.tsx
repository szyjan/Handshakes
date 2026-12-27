import { useState } from "react";
import { addPerson, type GraphPerson, type LinkKind } from "../api/client";
import { PersonFields } from "./PersonFields";
import { useSaving } from "./useSaving";

interface Props {
  /** The person to link the new one to. Nobody, if the graph is still empty. */
  linkTo: GraphPerson | undefined;
  onAdded: (person: GraphPerson) => void;
  onClose: () => void;
}

export function AddPerson({ linkTo, onAdded, onClose }: Props) {
  const [name, setName] = useState("");
  const [description, setDescription] = useState("");
  const [kind, setKind] = useState<LinkKind | "none">("handshake");
  const { busy, problem, save } = useSaving();

  return (
    <form
      aria-label="Add a person"
      onSubmit={(event) => {
        event.preventDefault();
        void save(async () =>
          onAdded(
            await addPerson({
              name,
              description,
              firstLink: linkTo && kind !== "none" ? { personId: linkTo.id, kind } : null,
            }),
          ),
        );
      }}
    >
      <h2>Add a person</h2>
      <PersonFields name={name} description={description} onName={setName} onDescription={setDescription} />
      {linkTo && (
        <fieldset>
          <legend>Link to {linkTo.name}</legend>
          {(
            [
              ["handshake", "They shook hands"],
              ["met", "They met"],
              ["none", "No link yet"],
            ] as const
          ).map(([value, text]) => (
            <label key={value}>
              <input type="radio" name="kind" checked={kind === value} onChange={() => setKind(value)} />
              {text}
            </label>
          ))}
        </fieldset>
      )}
      {problem && <p role="alert">{problem}</p>}
      <div className="buttons">
        <button disabled={busy || name.trim() === ""}>Add</button>
        <button type="button" onClick={onClose}>
          Cancel
        </button>
      </div>
    </form>
  );
}
