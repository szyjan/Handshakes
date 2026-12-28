import { useEffect, useState } from "react";
import {
  changePerson,
  deleteLink,
  deletePerson,
  deletePhoto,
  getPerson,
  Refused,
  saveLink,
  savePhoto,
  type LinkKind,
  type Named,
  type PersonDetails,
} from "../api/client";
import { amountOf, number } from "../format";
import { PERSON_SIDE, shrink } from "../picture";
import { PersonFields } from "./PersonFields";
import { Photo } from "./Photo";
import { PersonSearch } from "./PersonSearch";
import { useSaving } from "./useSaving";

const LINKS_SHOWN = 50;

const listed = new Intl.ListFormat("en-GB");

interface Props {
  id: string;
  /** Called after every saved change. */
  onChanged: (person: Named) => void;
  onDeleted: () => void;
  /** Called with this person and another one, to show the evidence for their link. */
  onOpenLink: (one: Named, other: Named) => void;
  /** Called with this person, to merge them with another entry. */
  onMerge: (person: Named) => void;
  onClose: () => void;
}

export function EditPerson({ id, onChanged, onDeleted, onOpenLink, onMerge, onClose }: Props) {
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
  const change = (work: () => Promise<void>, nameNow = saved?.name ?? person?.name ?? name) =>
    save(async () => {
      setNote(undefined);
      await work();
      onChanged({ id, name: nameNow });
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

  const links = amountOf(person.links.length, "link");
  const evidence = person.links.reduce((sum, link) => sum + link.evidenceCount, 0);
  const losses = [
    person.photoId && "their photo",
    person.links.length > 0 && (person.links.length === 1 ? "their only link" : `their ${links}`),
    evidence > 0 && `${amountOf(evidence, "piece", "pieces")} of evidence`,
  ].filter((loss) => typeof loss === "string");
  const unsaved =
    name !== (saved?.name ?? person.name) || description !== (saved?.description ?? person.description ?? "");
  return (
    <section aria-label="Edit a person">
      <form
        onSubmit={(event) => {
          event.preventDefault();
          void change(async () => {
            await changePerson(id, { name, description });
            setSaved({ name, description });
          }, name);
        }}
      >
        <h2>Edit {person.name}</h2>
        <PersonFields name={name} description={description} onName={setName} onDescription={setDescription} />
        <div className="buttons">
          <button disabled={busy || name.trim() === ""}>Save</button>
          <button type="button" onClick={onClose}>
            Close
          </button>
          {saved?.name === name && saved.description === description && !busy && <span role="status">Saved</span>}
        </div>
      </form>
      {problem && <p role="alert">{problem}</p>}

      <h2>Photo</h2>
      <Photo person={person} />
      <label>
        {person.photoId ? "Choose another photo" : "Choose a photo (optional)"}
        <input
          type="file"
          accept="image/*"
          disabled={busy}
          onChange={(event) => {
            const file = event.target.files?.[0];
            event.target.value = "";
            if (file) void change(async () => savePhoto(id, await shrink(file, PERSON_SIDE)));
          }}
        />
      </label>
      {person.photoId && (
        <button disabled={busy} onClick={() => void change(() => deletePhoto(id))}>
          Remove photo
        </button>
      )}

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
        unsaved={unsaved}
        onOpen={(other) => onOpenLink(person, other)}
      />

      <h2>Duplicate</h2>
      <p className="quiet">Is this person in the graph twice?</p>
      <button
        disabled={busy || unsaved}
        title={unsaved ? "Save the name and description first" : undefined}
        onClick={() => onMerge({ id, name: person.name })}
      >
        Merge with another entry
      </button>

      {asking ? (
        <div role="group" aria-label="Confirm deleting">
          <p>
            Delete {person.name}? {losses.length > 0 && `This also deletes ${listed.format(losses)}. `}You cannot undo
            this.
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
const plain = (text: string) =>
  text
    .toLowerCase()
    .normalize("NFD")
    .replace(/\p{Mn}/gu, "")
    .replaceAll("ł", "l");

interface LinksProps {
  person: PersonDetails;
  busy: boolean;
  onKind: (otherId: string, kind: LinkKind) => void;
  onRemove: (otherId: string) => void;
  /** Whether the name or description was changed but not saved. It would be lost by opening something else. */
  unsaved: boolean;
  onOpen: (other: Named) => void;
}

function Links({ person, busy, onKind, onRemove, unsaved, onOpen }: LinksProps) {
  const [asking, setAsking] = useState<string>();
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
            <button
              aria-label={`Remove the link with ${link.name}`}
              disabled={busy}
              onClick={() => (link.evidenceCount > 0 ? setAsking(link.personId) : onRemove(link.personId))}
            >
              Remove
            </button>
            <button
              className="small"
              aria-label={`Evidence for the link with ${link.name}`}
              disabled={busy || unsaved}
              title={unsaved ? "Save the name and description first" : undefined}
              onClick={() => onOpen({ id: link.personId, name: link.name })}
            >
              Evidence: {number(link.evidenceCount)}
            </button>
            {asking === link.personId && (
              <div role="group" aria-label="Confirm removing the link">
                <p>
                  Remove this link? This also deletes {amountOf(link.evidenceCount, "piece", "pieces")} of evidence. You
                  cannot undo this.
                </p>
                <div className="buttons">
                  <button
                    className="danger"
                    disabled={busy}
                    onClick={() => {
                      setAsking(undefined);
                      onRemove(link.personId);
                    }}
                  >
                    Remove the link
                  </button>
                  <button autoFocus onClick={() => setAsking(undefined)}>
                    Keep
                  </button>
                </div>
              </div>
            )}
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
