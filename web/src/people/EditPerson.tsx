import { useEffect, useState } from "react";
import {
  changePerson,
  deleteLink,
  deletePerson,
  getPerson,
  Refused,
  saveLink,
  type GraphPerson,
  type LinkKind,
  type PersonDetails,
} from "../api/client";
import { number } from "../format";
import { PersonFields } from "./PersonFields";
import { PersonSearch } from "./PersonSearch";
import { useSaving } from "./useSaving";

const LINKS_SHOWN = 50;

interface Props {
  id: string;
  /** Called after every saved change. */
  onChanged: (person: GraphPerson) => void;
  onDeleted: () => void;
  onClose: () => void;
}

export function EditPerson({ id, onChanged, onDeleted, onClose }: Props) {
  const [person, setPerson] = useState<PersonDetails>();
  const [name, setName] = useState("");
  const [description, setDescription] = useState("");
  const [asking, setAsking] = useState(false);
  /** The name and description that were saved last. */
  const [saved, setSaved] = useState<{ name: string; description: string }>();
  const [note, setNote] = useState<string>();
  const { busy, problem, save } = useSaving();

  useEffect(() => {
    void save(async () => {
      const found = await getPerson(id);
      setPerson(found);
      setName(found.name);
      setDescription(found.description ?? "");
    });
  }, [id, save]);

  /** Saves something, and then shows what the server has now. */
  const change = (work: () => Promise<void>) =>
    save(async () => {
      setNote(undefined);
      await work();
      onChanged({ id, name });
      try {
        setPerson(await getPerson(id));
      } catch {
        throw new Refused("The change is saved, but this panel could not be updated. Close it and open it again.");
      }
    });

  if (!person) {
    return (
      <section aria-label="Edit a person">
        {problem ? <p role="alert">{problem}</p> : <p>Loading…</p>}
        <button onClick={onClose}>Close</button>
      </section>
    );
  }

  const links = person.links.length === 1 ? "1 link" : `${number(person.links.length)} links`;
  return (
    <section aria-label="Edit a person">
      <form
        onSubmit={(event) => {
          event.preventDefault();
          void change(async () => {
            await changePerson(id, { name, description });
            setSaved({ name, description });
          });
        }}
      >
        <h2>Edit {person.name}</h2>
        <PersonFields
          name={name}
          description={description}
          onName={setName}
          onDescription={setDescription}
        />
        <div className="buttons">
          <button disabled={busy || name.trim() === ""}>Save</button>
          <button type="button" onClick={onClose}>
            Close
          </button>
          {saved?.name === name && saved.description === description && !busy && <span role="status">Saved</span>}
        </div>
      </form>
      {problem && <p role="alert">{problem}</p>}

      <h2>Links</h2>
      <p className="quiet">{links}. Changes to links are saved at once.</p>
      <PersonSearch
        label="Link to someone"
        onSelect={(other) => {
          // Somebody who is already linked keeps the kind they have.
          if (person.links.some((link) => link.personId === other.id)) {
            setNote(`${other.name} is already linked.`);
          } else {
            void change(() => saveLink(id, other.id, "handshake"));
          }
        }}
      />
      {note && <p role="status">{note}</p>}
      <Links
        person={person}
        busy={busy}
        onKind={(otherId, kind) => void change(() => saveLink(id, otherId, kind))}
        onRemove={(otherId) => void change(() => deleteLink(id, otherId))}
      />

      {asking ? (
        <div role="group" aria-label="Confirm deleting">
          <p>
            Delete {person.name}?{" "}
            {person.links.length > 0 && `This also deletes ${person.links.length === 1 ? "their only link" : `their ${links}`}. `}
            You cannot undo this.
          </p>
          <div className="buttons">
            <button
              className="danger"
              disabled={busy}
              onClick={() =>
                void save(async () => {
                  await deletePerson(id);
                  onDeleted();
                })
              }
            >
              Delete
            </button>
            <button autoFocus onClick={() => setAsking(false)}>
              Keep
            </button>
          </div>
        </div>
      ) : (
        <button className="danger" onClick={() => setAsking(true)}>
          Delete this person
        </button>
      )}
    </section>
  );
}

/** Lower case and without accents. Like the search on the server, it also turns "ł" into "l". */
const plain = (text: string) => text.toLowerCase().normalize("NFD").replace(/\p{Mn}/gu, "").replaceAll("ł", "l");

interface LinksProps {
  person: PersonDetails;
  busy: boolean;
  onKind: (otherId: string, kind: LinkKind) => void;
  onRemove: (otherId: string) => void;
}

function Links({ person, busy, onKind, onRemove }: LinksProps) {
  const [filter, setFilter] = useState("");
  const wanted = plain(filter.trim());
  const found = wanted === "" ? person.links : person.links.filter((link) => plain(link.name).includes(wanted));
  const shown = found.slice(0, LINKS_SHOWN);
  return (
    <>
      {person.links.length > LINKS_SHOWN && (
        <label>
          Find in these links
          <input type="search" autoComplete="off" value={filter} onChange={(event) => setFilter(event.target.value)} />
        </label>
      )}
      <ul className="links">
        {shown.map((link) => (
          <li key={link.personId}>
            <span>{link.name}</span>
            <select
              aria-label={`Kind of link with ${link.name}`}
              disabled={busy}
              value={link.kind}
              onChange={(event) => onKind(link.personId, event.target.value as LinkKind)}
            >
              <option value="handshake">Handshake</option>
              <option value="met">Met</option>
            </select>
            <button aria-label={`Remove the link with ${link.name}`} disabled={busy} onClick={() => onRemove(link.personId)}>
              Remove
            </button>
          </li>
        ))}
      </ul>
      {shown.length < found.length && (
        <p className="quiet">
          Showing {shown.length} of {number(found.length)}. Type a name above to find the others.
        </p>
      )}
    </>
  );
}
